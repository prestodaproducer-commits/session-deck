// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Sonus {
    internal sealed class GpuUsage : IDisposable {
        const uint FormatDouble = 0x00000200;
        const uint MoreData = 0x800007D2;
        IntPtr query, counter;
        [StructLayout(LayoutKind.Sequential)]
        struct Item { internal IntPtr Name; internal uint Status; internal double Percentage; }
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string source, UIntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query, string path, UIntPtr data, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);

        internal GpuUsage() {
            if (PdhOpenQuery(null, UIntPtr.Zero, out query) != 0) return;
            if (PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", UIntPtr.Zero, out counter) != 0) Dispose();
            if (query != IntPtr.Zero) PdhCollectQueryData(query);
        }
        internal string Sample() {
            if (query == IntPtr.Zero || PdhCollectQueryData(query) != 0) return "Unavailable";
            uint size = 0, count;
            if (PdhGetFormattedCounterArray(counter, FormatDouble, ref size, out count, IntPtr.Zero) != MoreData || size > 4194304)
                return "Unavailable";
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try {
                if (PdhGetFormattedCounterArray(counter, FormatDouble, ref size, out count, buffer) != 0) return "Sampling…";
                var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                int stride = Marshal.SizeOf(typeof(Item));
                for (int index = 0; index < count; index++) {
                    var reading = (Item)Marshal.PtrToStructure(IntPtr.Add(buffer, index * stride), typeof(Item));
                    if ((reading.Status != 0 && reading.Status != 1) || reading.Name == IntPtr.Zero || Double.IsNaN(reading.Percentage)) continue;
                    string engine = Regex.Replace(Marshal.PtrToStringUni(reading.Name), @"^pid_[0-9]+_", "");
                    double total;
                    engines.TryGetValue(engine, out total);
                    engines[engine] = total + reading.Percentage;
                }
                return engines.Count == 0 ? "Sampling…" : String.Format("{0:F1}% busiest engine", Math.Min(100, engines.Values.Max()));
            } finally { Marshal.FreeHGlobal(buffer); }
        }
        public void Dispose() {
            if (query != IntPtr.Zero) { PdhCloseQuery(query); query = IntPtr.Zero; counter = IntPtr.Zero; }
        }
    }
}
