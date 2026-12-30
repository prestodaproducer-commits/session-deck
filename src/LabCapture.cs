// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Sonus {
  [ComImport,Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface IActivation {void GetActivateResult(out int hr,[MarshalAs(UnmanagedType.IUnknown)] out object value);}
  [ComVisible(true),Guid("41D949AB-9862-444A-80F6-C261334DA5EB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface ICompleted {void ActivateCompleted(IActivation action);}
  // The completion callback is signaled from the Windows MTA and touches only a thread-safe event.
  [ComVisible(true),Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface IAgileObject {}
  [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
  public sealed class Activation : ICompleted, IAgileObject {
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct Blob {[FieldOffset(0)] public ushort Type;[FieldOffset(8)] public int Size;[FieldOffset(16)] public IntPtr Address;}
    [DllImport("Mmdevapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int ActivateAudioInterfaceAsync(string path,ref Guid iid,ref Blob parameters,ICompleted callback,out IActivation operation);
    readonly ManualResetEvent ready=new ManualResetEvent(false);
    public void ActivateCompleted(IActivation action){ready.Set();}
    internal object Open(int pid,Guid iid){
      IntPtr data=Marshal.AllocCoTaskMem(12);
      IActivation op=null;
      try{
        Marshal.Copy(new[]{1,pid,0},0,data,3);
        var param=new Blob{Type=65,Size=12,Address=data};
        Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref iid,ref param,this,out op));
        if(!ready.WaitOne(8000))throw new TimeoutException("Application audio did not activate.");
        int hr;object value;op.GetActivateResult(out hr,out value);Marshal.ThrowExceptionForHR(hr);
        return value;
      }finally{Marshal.FreeCoTaskMem(data);if(op!=null)Marshal.ReleaseComObject(op);}
    }
  }
  internal static partial class Audio {
    [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICapture {
      void GetBuffer(out IntPtr data,out uint frames,out uint flags,out ulong position,out ulong time);
      void ReleaseBuffer(uint frames);
      void GetNextPacketSize(out uint frames);
    }
    internal sealed class Endpoint {
      internal string Id,Label;
      internal int Flow,Pid;
      internal long Started;
      public override string ToString(){return Label;}
    }
    internal static List<Endpoint> Devices(int flow){
      var list=new List<Endpoint>();
      IDevices devices=null;ICollection all=null;
      try{
        devices=Enumerator();devices.EnumAudioEndpoints(flow,1,out all);uint count;all.GetCount(out count);
        for(uint i=0;i<count;i++){
          IDevice device=null;
          try{all.Item(i,out device);list.Add(new Endpoint{Flow=flow,Label=Name(device),Id=EndpointId(device)});}
          catch(COMException){}finally{Drop(device);}
        }
      }finally{Drop(all);Drop(devices);}
      return list;
    }
    static void Drop(object value){if(value!=null)Marshal.ReleaseComObject(value);}
    internal sealed partial class Take {
      readonly SampleMixer mixer;
      readonly Endpoint source;
      readonly int channel,channels,rate,bits;
      readonly float gain;
      readonly bool monitor;
      readonly object gate=new object();
      readonly float[] ring=new float[9600];
      float[] samples;
      int written,read,write,hz=48000;
      double phase;
      volatile bool stop;
      internal volatile bool Finished,Clipped;
      internal volatile string Failure,PathName;
      internal volatile float Peak;
      internal int Gaps;
      internal double Seconds {get{return Volatile.Read(ref written)/(double)(hz*channels);}}
      internal string Label{get{return source.Label;}}
      internal Take(SampleMixer mixer,Endpoint source,int channel,int channels,int rate,int bits,double db,bool monitor){
        if(channels<1||channels>2||channel<0||channel>63||rate<8000||rate>192000||
           (bits!=16&&bits!=24&&bits!=32)||!(db>=-48&&db<=24))
          throw new ArgumentException("Select a valid recording channel, rate, depth and gain.");
        if(monitor&&source.Flow!=1&&source.Flow!=3)throw new InvalidOperationException("Only hardware inputs can be monitored.");
        this.source=source;this.mixer=mixer;this.channel=channel;this.channels=channels;this.rate=rate;
        this.bits=bits;this.monitor=monitor;gain=(float)Math.Pow(10,db/20);
      }
      internal void Start(){new Thread(Work){Name="Lab take writer",IsBackground=true}.Start();}
      internal void Stop(){lock(gate)stop=true;}
      internal void Fail(string reason){Failure=reason;Stop();}
      void Prepare(int inputRate,int inputs){
        if(inputRate<8000||inputRate>192000||channel<0||channel+channels>inputs)
          throw new IOException("Select channels available on the selected device.");
        hz=inputRate;
        long frames=Math.Min(16000000L/channels,(WaveFile.MaxBytes-256L)/(channels*(bits/8))*hz/rate);
        samples=new float[frames*channels];
      }
      internal void Push(float[] input,int frames,int stride){
        lock(gate){
          if(stop)return;
          float peak=0;
          for(int i=0;i<frames;i++){
            if(written+channels>samples.Length){Fail("Take length limit reached. Saved available frames.");break;}
            int start=written;
            for(int c=0;c<channels;c++){
              float v=input[i*stride+channel+c]*gain;
              if(float.IsNaN(v)||float.IsInfinity(v))v=0;
              peak=Math.Max(peak,Math.Abs(v));samples[written++]=Math.Max(-1,Math.Min(1,v));
            }
            if(monitor){
              phase+=48000d/hz;
              while(phase>=1){
                phase--;
                if(write-read>=ring.Length){read+=2;Gaps++;}
                ring[write++%ring.Length]=samples[start];ring[write++%ring.Length]=samples[start+channels-1];
              }
            }
          }
          Peak=Math.Max(peak,Peak*.93f);if(peak>=1)Clipped=true;
        }
      }
      internal void Mix(float[] output,int frames){
        lock(gate)for(int i=0;i<frames*2&&read<write;i++)output[i]+=ring[read++%ring.Length];
      }
      void Work(){
        try{
          BeginJournal();
          if(source.Flow==3){
            if(mixer.Backend!="ASIO"||mixer.Driver!=source.Id)throw new IOException("Select this ASIO driver in Settings first.");
            var info=mixer.InspectForTake();
            Prepare(info.Hz,info.Inputs.Length);mixer.AttachNative(this,monitor,hz,info.Inputs.Length);
            while(!stop)Thread.Sleep(10);
          }else if(source.Flow==2){
            Prepare(48000,2);mixer.Attach(this,false);
            while(!stop)Thread.Sleep(10);
          }else Capture();
        }catch(Exception ex){Fail(ex.Message);}
        finally{
          mixer.Detach(this);
          try{
            lock(gate){stop=true;}
            EndJournal();
            if(cancelled){Failure="Take canceled.";}
            else if(written>0){
              Array.Resize(ref samples,written);
              var wave=RateConvert.Apply(new WaveFile(samples,hz,channels),rate,CancellationToken.None,bits);
              string path=destination;
              SampleStore.Atomic(path,s=>wave.WriteDepth(s,bits),false,CancellationToken.None);
              PathName=path;
            }else if(Failure==null)Failure="No audio packets received.";
          }catch(Exception ex){Failure="Could not finalize take. "+ex.Message;}
          if(journalOwned&&(cancelled||PathName!=null||written==0))try{File.Delete(journal);}catch(Exception ex){Failure="Recovery copy retained. "+ex.Message;}
          samples=null;Finished=true;
        }
      }
      void Capture(){
        IDevices devices=null;IDevice device=null;object instance=null,service=null;IntPtr fmt=IntPtr.Zero;
        Process app=null;
        try{
          var iid=typeof(IClient).GUID;
          if(source.Pid!=0){
            app=Process.GetProcessById(source.Pid);
            if(app.StartTime.ToUniversalTime().Ticks!=source.Started)throw new IOException("Select the application again.");
            instance=new Activation().Open(source.Pid,iid);
            fmt=Marshal.AllocCoTaskMem(18);
            Marshal.WriteInt16(fmt,0,1);Marshal.WriteInt16(fmt,2,2);Marshal.WriteInt32(fmt,4,48000);
            Marshal.WriteInt32(fmt,8,192000);Marshal.WriteInt16(fmt,12,4);Marshal.WriteInt16(fmt,14,16);Marshal.WriteInt16(fmt,16,0);
          }else{
            devices=Enumerator();devices.GetDevice(source.Id,out device);
            device.Activate(ref iid,23,IntPtr.Zero,out instance);
            ((IClient)instance).GetMixFormat(out fmt);
          }
          var client=(IClient)instance;
          int format=(ushort)Marshal.ReadInt16(fmt),inputs=Marshal.ReadInt16(fmt,2),width=Marshal.ReadInt16(fmt,14)/8;
          if(format==65534&&Marshal.ReadInt16(fmt,16)>=22)format=Marshal.ReadInt32(fmt,24);
          if(inputs<1||inputs>64||Marshal.ReadInt16(fmt,12)!=inputs*width||!(format==3&&width==4||format==1&&width>=2&&width<=4))
            throw new IOException("Select a PCM or float shared endpoint.");
          Prepare(Marshal.ReadInt32(fmt,4),inputs);
          client.Initialize(0,source.Flow==0?0x20000u:0u,400000,0,fmt,IntPtr.Zero);
          var id=typeof(ICapture).GUID;client.GetService(ref id,out service);
          var capture=(ICapture)service;
          var raw=new byte[0];var data=new float[0];
          client.Start();
          try{
            if(monitor)mixer.Attach(this,true);
            ulong end=0;
            while(!stop){
              if(app!=null&&app.HasExited){Fail("Application closed.");break;}
              uint n;capture.GetNextPacketSize(out n);
              if(n==0){Thread.Sleep(3);continue;}
              IntPtr pointer;uint flags;ulong pos,time;
              capture.GetBuffer(out pointer,out n,out flags,out pos,out time);
              try{
                int size=checked((int)n*inputs);
                if(size>data.Length){data=new float[size];raw=new byte[size*width];}
                bool missing=end>0&&pos>end&&(flags&4)==0;
                if(written>0&&((flags&1)!=0||missing))Gaps++;
                if(missing&&pos-end<(ulong)hz*600){
                  var gap=pos-end;Array.Clear(data,0,size);
                  while(gap>0&&!stop){int m=(int)Math.Min(gap,n);Push(data,m,inputs);gap-=(ulong)m;}
                }
                end=(flags&4)==0?pos+n:0;
                if((flags&2)!=0)Array.Clear(data,0,size);
                else if(format==3)Marshal.Copy(pointer,data,0,size);
                else{
                  Marshal.Copy(pointer,raw,0,size*width);
                  for(int i=0,j=0;i<size;i++,j+=width)data[i]=width==2?BitConverter.ToInt16(raw,j)/32768f:
                    width==3?((raw[j]|raw[j+1]<<8|raw[j+2]<<16)<<8>>8)/8388608f:BitConverter.ToInt32(raw,j)/2147483648f;
                }
                Push(data,(int)n,inputs);
              }finally{capture.ReleaseBuffer(n);}
            }
          }finally{client.Stop();}
        }finally{if(app!=null)app.Dispose();if(fmt!=IntPtr.Zero)Marshal.FreeCoTaskMem(fmt);Drop(service);Drop(instance);Drop(device);Drop(devices);}
      }
    }
  }
}
