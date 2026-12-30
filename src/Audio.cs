// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Sonus {
    internal static partial class Audio {
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices {
            void EnumAudioEndpoints(int flow, uint state, out ICollection devices);
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out IDevice device);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICollection { void GetCount(out uint count); void Item(uint index, out IDevice device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice {
            void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
            void OpenPropertyStore(int mode, out IProperties properties);
            void GetId(out IntPtr id);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey { internal Guid Format; internal uint Id; }
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct Variant { [FieldOffset(0)] internal ushort Type; [FieldOffset(8)] internal IntPtr Value; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProperties {
            void GetCount(out uint count);
            void GetAt(uint index, out PropertyKey key);
            void GetValue(ref PropertyKey key, out Variant value);
        }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient {
            void Initialize(int share, uint flags, long duration, long period, IntPtr format, IntPtr session);
            void GetBufferSize(out uint size);
            void GetStreamLatency(out long latency);
            void GetCurrentPadding(out uint padding);
            void IsFormatSupported(int mode, IntPtr format, IntPtr closest);
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod(out long standard, out long minimum);
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle(IntPtr handle);
            void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);

        static IDevices Enumerator() {
            return (IDevices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        }
        static string EndpointId(IDevice device) {
            IntPtr id;
            device.GetId(out id);
            try {return Marshal.PtrToStringUni(id);}
            finally {Marshal.FreeCoTaskMem(id);}
        }
        static string Name(IDevice device) {
            IProperties properties;
            device.OpenPropertyStore(0, out properties);
            try {
                var key = new PropertyKey { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
                Variant value;
                properties.GetValue(ref key, out value);
                try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Value) : "Unnamed endpoint"; }
                finally { PropVariantClear(ref value); }
            } finally { Marshal.ReleaseComObject(properties); }
        }
        internal static string Default(bool format) {
            IDevices devices = null;
            IDevice device = null;
            try {
                devices = Enumerator();
                devices.GetDefaultAudioEndpoint(0, 1, out device);
                string name = Name(device);
                if (!format) return name;
                object client;
                Guid iid = typeof(IClient).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out client);
                try {
                    IntPtr wave;
                    ((IClient)client).GetMixFormat(out wave);
                    try { return name + " · " + Marshal.ReadInt32(wave, 4) + " Hz · " + Marshal.ReadInt16(wave, 2) + " channels"; }
                    finally { Marshal.FreeCoTaskMem(wave); }
                } finally { Marshal.ReleaseComObject(client); }
            } catch (COMException error) { return "Unavailable (0x" + error.ErrorCode.ToString("X8") + ")"; }
            finally {
                if (device != null) Marshal.ReleaseComObject(device);
                if (devices != null) Marshal.ReleaseComObject(devices);
            }
        }
        internal static string[] Endpoints(int flow) {
            try{return Devices(flow).Select(d=>d.Label).ToArray();}
            catch(COMException){return new[]{"Endpoint enumeration unavailable"};}
        }
        internal static string[] Asio() {
            return new[] { RegistryView.Registry64, RegistryView.Registry32 }.SelectMany(view => {
                using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var key = hive.OpenSubKey(@"SOFTWARE\ASIO")) return key == null ? new string[0] : key.GetSubKeyNames();
            }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IRender {
            void GetBuffer(uint frames, out IntPtr data);
            void ReleaseBuffer(uint frames, uint flags);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpointVolume {
            void Register(IntPtr callback); void Unregister(IntPtr callback); void Channels(out uint count);
            void SetMasterLevel(float db, IntPtr context);
            void SetMasterScalar(float volume, IntPtr context);
            void GetMasterLevel(out float db); void GetMasterScalar(out float volume);
        }
        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpointMeter { void GetPeakValue(out float value); }
        internal static string DefaultInput() {
            IDevices devices=null; IDevice device=null;
            try { devices=Enumerator(); devices.GetDefaultAudioEndpoint(1,1,out device); return Name(device); }
            catch(COMException) { return "Unavailable"; }
            finally {
                if(device!=null)Marshal.ReleaseComObject(device);
                if(devices!=null)Marshal.ReleaseComObject(devices);
            }
        }
        internal static string EnginePeriods() {
            IDevices devices=null; IDevice device=null; object client=null;
            try {
                devices=Enumerator(); devices.GetDefaultAudioEndpoint(0,1,out device);
                var id=typeof(IClient).GUID; device.Activate(ref id,23,IntPtr.Zero,out client);
                long normal,minimum; ((IClient)client).GetDevicePeriod(out normal,out minimum);
                return String.Format("WASAPI period {0:g} ms  ·  minimum {1:g} ms",normal/10000d,minimum/10000d);
            } catch(COMException) { return "WASAPI period unavailable"; }
            finally {
                if(client!=null)Marshal.ReleaseComObject(client);
                if(device!=null)Marshal.ReleaseComObject(device);
                if(devices!=null)Marshal.ReleaseComObject(devices);
            }
        }
        internal static float? EndpointVolume(float? update=null) {
            return ReadEndpoint(0,typeof(IEndpointVolume).GUID,control=>{
                var volume=(IEndpointVolume)control;
                if(update.HasValue)volume.SetMasterScalar(Math.Min(1,Math.Max(0,update.Value)),IntPtr.Zero);
                float value; volume.GetMasterScalar(out value); return value;
            });
        }
        internal static float? EndpointPeak(int flow) {
            return ReadEndpoint(flow,typeof(IEndpointMeter).GUID,control=>{
                float value; ((IEndpointMeter)control).GetPeakValue(out value); return value;
            });
        }
        static float? ReadEndpoint(int flow,Guid id,Func<object,float> read) {
            IDevices devices=null; IDevice device=null; object control=null;
            try {
                devices=Enumerator(); devices.GetDefaultAudioEndpoint(flow,1,out device);
                device.Activate(ref id,23,IntPtr.Zero,out control);
                return read(control);
            } catch(COMException) { return null; }
            finally {
                if(control!=null)Marshal.ReleaseComObject(control);
                if(device!=null)Marshal.ReleaseComObject(device);
                if(devices!=null)Marshal.ReleaseComObject(devices);
            }
        }
        internal static string StreamTest(int seconds) {
            IDevices devices = Enumerator();
            IDevice device = null;
            object client = null, renderer = null;
            IntPtr format = IntPtr.Zero;
            try {
                devices.GetDefaultAudioEndpoint(0, 1, out device);
                Guid iid = typeof(IClient).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out client);
                var audio = (IClient)client;
                audio.GetMixFormat(out format);
                int rate = Marshal.ReadInt32(format, 4);
                long standard, minimum, latency;
                audio.GetDevicePeriod(out standard, out minimum);
                audio.Initialize(0, 0, 1000000, 0, format, IntPtr.Zero);
                audio.GetStreamLatency(out latency);
                uint capacity;
                audio.GetBufferSize(out capacity);
                Guid renderId = typeof(IRender).GUID;
                audio.GetService(ref renderId, out renderer);
                var render = (IRender)renderer;
                IntPtr data;
                render.GetBuffer(capacity, out data);
                render.ReleaseBuffer(capacity, 2);
                int fills = 0, empty = 0;
                double maxGap = 0, previous = 0;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                audio.Start();
                try {
                    while (clock.Elapsed.TotalSeconds < seconds) {
                        System.Threading.Thread.Sleep(4);
                        double now = clock.Elapsed.TotalMilliseconds;
                        maxGap = Math.Max(maxGap, now - previous);
                        previous = now;
                        uint padding;
                        audio.GetCurrentPadding(out padding);
                        if (padding == 0) empty++;
                        if (padding >= capacity) continue;
                        uint available = capacity - padding;
                        render.GetBuffer(available, out data);
                        render.ReleaseBuffer(available, 2);
                        fills++;
                    }
                } finally { audio.Stop(); }
                return Core.Json.Serialize(new {
                    Endpoint = Name(device), RateHz = rate, DurationSeconds = Math.Round(clock.Elapsed.TotalSeconds, 3),
                    SharedEnginePeriodMs = standard / 10000.0, DeviceMinimumPeriodMs = minimum / 10000.0,
                    StreamLatencyEstimateMs = latency / 10000.0, BufferCapacityFrames = capacity,
                    Refills = fills, EmptyPaddingSamples = empty, MaxPollingGapMs = Math.Round(maxGap, 3)
                });
            } finally {
                if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
                if (renderer != null) Marshal.ReleaseComObject(renderer);
                if (client != null) Marshal.ReleaseComObject(client);
                if (device != null) Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(devices);
            }
        }
        internal static void Tone(int rate) {
            const int amplitude = 2200;
            int samples = rate / 2;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream)) {
                writer.Write(0x46464952); writer.Write(36 + samples * 4); writer.Write(0x45564157);
                writer.Write(0x20746D66); writer.Write(16); writer.Write((short)1); writer.Write((short)2);
                writer.Write(rate); writer.Write(rate * 4); writer.Write((short)4); writer.Write((short)16);
                writer.Write(0x61746164); writer.Write(samples * 4);
                for (int i = 0; i < samples; i++) {
                    double envelope = Math.Min(1.0, Math.Min(i, samples - 1 - i) / (rate / 100.0));
                    short value = (short)(amplitude * envelope * Math.Sin(2 * Math.PI * 440 * i / rate));
                    writer.Write(value); writer.Write(value);
                }
                writer.Flush();
                stream.Position = 0;
                using (var player = new SoundPlayer(stream)) player.PlaySync();
            }
        }
    }
}
