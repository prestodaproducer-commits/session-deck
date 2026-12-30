// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Threading;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using NAudio.Wave;
using NAudio.Wave.Asio;
using NAudio.CoreAudioApi;

namespace Sonus {
 internal static partial class Audio {
  internal sealed partial class SampleMixer {
   static SampleMixer(){
    AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
     string name=new AssemblyName(e.Name).Name;
     if(name!="NAudio.Asio"&&name!="NAudio.Core"&&name!="NAudio.Wasapi"&&name!="Microsoft.Win32.Registry")return null;
     using(var f=typeof(SampleMixer).Assembly.GetManifestResourceStream(name+".dll")){
      if(f==null)return null;
      using(var m=new MemoryStream()){f.CopyTo(m);return Assembly.Load(m.ToArray());}
     }
    };
   }
   internal string Backend="Shared",Driver;
   internal int Pair;
   Take nativeTake;
   int inputRate,inputCount;
   internal long Submitted,Received,Frames;
   internal volatile string State="Idle";
   internal volatile bool Released;
   internal sealed class Capabilities {
    internal int Hz,Preferred,Min,Max;
    internal string[] Inputs,Outputs;
    public override string ToString(){return Hz+" Hz · "+Preferred+" frames (driver) · "+Inputs.Length+" in · "+Outputs.Length+" out";}
   }
   internal static Capabilities Inspect(string name){return DriverInfo(name);}
   [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
   static Capabilities DriverInfo(string name){
    if(string.IsNullOrEmpty(name)||!AsioOut.GetDriverNames().Contains(name))throw new IOException("ASIO driver unavailable. Reconnect or choose Windows default.");
    var d=AsioDriver.GetAsioDriverByName(name);
    try{
     if(!d.Init(IntPtr.Zero))throw new IOException("ASIO initialization failed. "+d.GetErrorMessage());
     int i,o,min,max,p,g;d.GetChannels(out i,out o);d.GetBufferSize(out min,out max,out p,out g);
     int rate=(int)Math.Round(d.GetSampleRate());
     if(rate<8000||rate>192000||!d.CanSampleRate(rate)||p<1||p>32768||o<2||i<0||i>256||o>256)
       throw new IOException("Unsupported ASIO clock, queue or channel count. A stereo output is required.");
     return new Capabilities{Hz=rate,Min=min,Max=max,Preferred=p,
       Inputs=Enumerable.Range(0,i).Select(n=>d.GetChannelInfo(n,true).name).ToArray(),
       Outputs=Enumerable.Range(0,o).Select(n=>d.GetChannelInfo(n,false).name).ToArray()};
    }finally{d.ReleaseComAsioDriver();}
   }
   internal Capabilities InspectForTake(){
    if(HasSignal()||State!="Idle")throw new IOException("Stop playback and wait for the driver to close before recording.");
    return Inspect(Driver);
   }
   internal void AttachNative(Take t,bool listen,int rate,int count){
    lock(sync){nativeTake=t;inputRate=rate;inputCount=count;if(listen)monitor=t;wake.Set();}
   }
   internal sealed class Feed:IWaveProvider {
    readonly SampleMixer owner;
    public WaveFormat WaveFormat {get;private set;}
    readonly float[] mix=new float[65538],converted=new float[65536];
    double position;int remain;
    internal volatile string Failure;
    internal long Last;
    internal Feed(SampleMixer m,int hz){owner=m;WaveFormat=WaveFormat.CreateIeeeFloatWaveFormat(hz,2);Last=Stopwatch.GetTimestamp();}
    public int Read(byte[] bytes,int offset,int count){
     try{
      int n=count/8,done=0;
      double step=48000d/WaveFormat.SampleRate;
      while(done<n){
       int block=Math.Min(4096,n-done);
       int consumed=(int)(position+block*step),need=consumed+2;
       if(step==1){owner.Render(converted,block);}
       else{
        int next=need-remain;
        owner.Render(converted,next);Array.Copy(converted,0,mix,remain*2,next*2);
        for(int i=0;i<block;i++){
         double x=position+i*step;int k=(int)x;float t=(float)(x-k);
         for(int c=0;c<2;c++)converted[i*2+c]=mix[k*2+c]*(1-t)+mix[k*2+c+2]*t;
        }
        position+=step*block-consumed;remain=need-consumed;Array.Copy(mix,consumed*2,mix,0,remain*2);
       }
       Buffer.BlockCopy(converted,0,bytes,offset+done*8,block*8);done+=block;
      }
      Interlocked.Increment(ref owner.Submitted);Interlocked.Add(ref owner.Frames,n);Interlocked.Exchange(ref Last,Stopwatch.GetTimestamp());
     }catch(Exception e){Array.Clear(bytes,offset,count);Failure=e.Message;}
     return count;
    }
   }
   void TraceDevice(string line){
    try{if(Directory.Exists(Core.UserData))File.AppendAllText(Path.Combine(Core.UserData,"audio.log"),DateTime.UtcNow.ToString("o")+" "+line+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}
   }
   void StreamDevice(){
    Released=false;State="Opening";
    try{
     if(Backend=="ASIO")NativeStream();
     else if(Backend=="Exclusive")Exclusive();
     else throw new IOException("Unknown driver. Choose Windows default.");
    }catch(Exception e){TraceDevice("ERROR "+e.Message);throw;}
    finally{State="Idle";TraceDevice(Backend+" released="+Released+" output calls="+Submitted+" input calls="+Received+" frames="+Frames);}
   }
   void PumpDevice(IWavePlayer device,Feed feed,Take atOpen){
    device.PlaybackStopped+=(s,e)=>{if(e.Exception!=null)feed.Failure=e.Exception.Message;};
    device.Play();var idle=Stopwatch.StartNew();
    try{
     for(;;){
      if(feed.Failure!=null)throw new IOException(feed.Failure);
      if(device.PlaybackState!=PlaybackState.Playing||Stopwatch.GetTimestamp()-Interlocked.Read(ref feed.Last)>Stopwatch.Frequency*3)
       throw new IOException("Driver stopped responding. Reconnect and retry or choose Windows default.");
      lock(sync)if(closing||nativeTake!=atOpen)break;
      if(HasSignal())idle.Restart();else if(idle.ElapsedMilliseconds>250)break;
      wake.WaitOne(10);
     }
    }finally{device.Stop();}
   }
   void NativeStream(){
    var info=Inspect(Driver);
    Take capture;lock(sync)capture=nativeTake;
    if(Pair<0||Pair>info.Outputs.Length-2)throw new IOException("Select an available output pair.");
    if(capture!=null&&(info.Hz!=inputRate||info.Inputs.Length!=inputCount))throw new IOException("Input configuration changed. Reselect input.");
    var feed=new Feed(this,info.Hz);
    using(var player=new AsioOut(Driver)){
     player.ChannelOffset=Pair;
     player.InitRecordAndPlayback(feed,capture==null?0:info.Inputs.Length,info.Hz);
     player.DriverResetRequest+=(s,e)=>feed.Failure="ASIO reset. Retry after reconnecting.";
     if(capture!=null){
      var inputBuffer=new float[checked(player.FramesPerBuffer*info.Inputs.Length)];
      player.AudioAvailable+=(s,e)=>{
       try{
        if(e.SamplesPerBuffer!=player.FramesPerBuffer||e.InputBuffers.Length!=info.Inputs.Length)throw new IOException("ASIO input format changed.");
        e.GetAsInterleavedSamples(inputBuffer);capture.Push(inputBuffer,e.SamplesPerBuffer,info.Inputs.Length);Interlocked.Increment(ref Received);
       }catch(Exception ex){feed.Failure=ex.Message;}
      };
     }
     State=Driver+" · "+info+" · first output "+(Pair+1)+" · actual buffer "+player.FramesPerBuffer;
     TraceDevice(State);PumpDevice(player,feed,capture);
    }
    Released=true;
   }
   void Exclusive(){
    using(var devices=new MMDeviceEnumerator())
    using(var endpoint=String.IsNullOrEmpty(Device)?devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia):devices.GetDevice(Device))
    using(var player=new WasapiOut(endpoint,AudioClientShareMode.Exclusive,true,QueueMs)){
     var feed=new Feed(this,48000);player.Init(feed);
     State="Exclusive · "+endpoint.FriendlyName+" · "+player.OutputWaveFormat;TraceDevice(State);
     PumpDevice(player,feed,null);
    }
    Released=true;
   }
  }
 }
}
