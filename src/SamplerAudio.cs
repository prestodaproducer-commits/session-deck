// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Sonus {
  internal static partial class Audio {
    internal sealed partial class SampleMixer : IDisposable {
      const int Rate=48000;
      const int DeviceInvalidated=unchecked((int)0x88890004), MissingEndpoint=unchecked((int)0x80070490);
      internal sealed class Voice {
        internal WaveFile Wave;
        internal double Cursor,Rate=1;
        internal int First,Last,LoopFirst,LoopLast,Attack,Release,Choke,Age;
        internal float Left=1,Right=1;
        internal bool Loop,Paused,Ended;
        internal int ReleaseAge=-1;
      }
      readonly List<Voice> voices=new List<Voice>();
      readonly object sync=new object();
      readonly AutoResetEvent wake=new AutoResetEvent(false);
      readonly Thread worker;
      Voice audition;
      internal int QueueMs=20;
      internal string Device;
      Take tap,monitor;
      internal void Attach(Take t,bool listen){lock(sync){if(listen)monitor=t;else tap=t;wake.Set();}}
      internal void Detach(Take t){lock(sync){if(tap==t)tap=null;if(monitor==t)monitor=null;if(nativeTake==t)nativeTake=null;}}
      string error;
      bool closing;
      float masterGain;
      internal SampleMixer(int volume,bool muted){
        SetMaster(volume,muted);
        worker=new Thread(Work){IsBackground=true,Name="Session Deck WASAPI preview"};worker.SetApartmentState(ApartmentState.STA);worker.Start();
      }
      internal static float MasterGain(int volume,bool muted){
        return muted?0:Math.Max(0,Math.Min(100,volume))/100f;
      }
      internal void SetMaster(int volume,bool muted){lock(sync)masterGain=MasterGain(volume,muted);}
      internal void PlayTestTone(bool loop=false){
        var samples=new float[loop?Rate:Rate/2];
        for(int i=0;i<samples.Length;i++){
          double fade=loop?1:Math.Min(1,Math.Min(i,samples.Length-1-i)/(Rate/100d));
          samples[i]=(float)(0.063*fade*Math.Sin(2*Math.PI*440*i/Rate));
        }
        PlayPreview(new WaveFile(samples,Rate,1),0,1,loop,0,1,1);
      }
      internal string TakeError(){lock(sync){string result=error;error=null;return result;}}
      internal void PlayPreview(WaveFile wave,double seek,double end,bool loop,double loopStart,double loopEnd,float gain){
        var voice=Create(wave,seek,end,loop,loopStart,loopEnd,gain,0,0,0,0,0);
        lock(sync){
          if(audition!=null)voices.Remove(audition);
          audition=voice;Add(voice);
        }
      }
      static Voice Create(WaveFile wave,double seek,double end,bool loop,double loopStart,double loopEnd,float gain,double pan,double semitones,int attack,int release,int choke){
        int first=Math.Max(0,Math.Min(wave.Frames-1,(int)(wave.Frames*seek)));
        int last=Math.Min(wave.Frames,Math.Max(first+1,(int)(wave.Frames*end)));
        int loopFirst=Math.Max(0,Math.Min(last-1,(int)(wave.Frames*loopStart)));
        int loopLast=Math.Min(last,Math.Max(loopFirst+1,(int)(wave.Frames*loopEnd)));
        return new Voice{Wave=wave,Cursor=first,First=first,Last=last,Loop=loop,LoopFirst=loopFirst,LoopLast=loopLast,
          Rate=wave.Rate/(double)Rate*Math.Pow(2,semitones/12),Left=(float)(gain*Math.Min(1,1-pan)),
          Right=(float)(gain*Math.Min(1,1+pan)),Attack=attack*48,Release=release*48,Choke=choke};
      }
      internal Voice PlayPad(WaveFile wave,bool loop,double loopStart,double loopEnd,float gain,double pan,double pitch,int attack,int release,int choke){
        var voice=Create(wave,0,1,loop,loopStart,loopEnd,gain,pan,pitch,attack,release,choke);
        lock(sync){
          if(choke>0)foreach(var previous in voices.Where(v=>v.Choke==choke))previous.Ended=true;
          Add(voice);
        }
        return voice;
      }
      void Add(Voice voice){
        if(closing)return;
        voices.RemoveAll(v=>v.Ended);
        if(voices.Count>=12){
          var prior=voices.FirstOrDefault(v=>v!=audition)??voices[0];prior.Ended=true;voices.Remove(prior);
        }
        voices.Add(voice);wake.Set();
      }
      internal bool PreviewState(out double position,out bool paused){
        lock(sync){
          paused=audition!=null&&audition.Paused;
          position=audition==null?0:Math.Min(1,audition.Cursor/audition.Wave.Frames);
          return audition!=null&&!audition.Ended;
        }
      }
      internal void PausePreview(bool pause){lock(sync){if(audition!=null){audition.Paused=pause;if(!pause)wake.Set();}}}
      internal void PreviewLoop(bool loop){lock(sync){if(audition!=null)audition.Loop=loop;}}
      internal void PreviewGain(float gain){lock(sync){if(audition!=null)audition.Left=audition.Right=gain;}}
      internal void StopPreview(){lock(sync){if(audition!=null){voices.Remove(audition);audition=null;}}}
      internal void Release(Voice voice){
        if(voice==null)return;
        lock(sync){if(voice.Release==0)voice.Ended=true;else if(voice.ReleaseAge<0)voice.ReleaseAge=0;}
      }
      internal void StopAll(){lock(sync){voices.Clear();audition=null;}}
      bool HasSignal(){lock(sync)return !closing&&(nativeTake!=null||tap!=null||monitor!=null||voices.Any(v=>!v.Paused&&!v.Ended));}
      void Work(){
        var retry=System.Diagnostics.Stopwatch.StartNew();
        while(true){
          lock(sync)if(closing)return;
          if(!HasSignal()){wake.WaitOne();continue;}
          retry.Restart();
          try{
            while(HasSignal()){
              try{if(Backend=="Shared")Output(retry);else StreamDevice();}
              catch(COMException failure) when(EndpointChanged(failure)&&retry.ElapsedMilliseconds<2000){wake.WaitOne(100);}
            }
          }
          catch(Exception failure){
            lock(sync){error="Preview audio unavailable. "+failure.Message;nativeTake?.Fail(error);nativeTake=null;tap?.Fail(error);monitor?.Fail(error);tap=monitor=null;voices.Clear();audition=null;}
          }
        }
      }
      static bool EndpointChanged(COMException error){return error.HResult==DeviceInvalidated||error.HResult==MissingEndpoint;}
      static bool DefaultEndpointChanged(IDevices devices,string current){
        IDevice probe=null;
        try{devices.GetDefaultAudioEndpoint(0,1,out probe);return !String.Equals(current,EndpointId(probe),StringComparison.Ordinal);}
        finally{if(probe!=null)Marshal.ReleaseComObject(probe);}
      }
      void Output(System.Diagnostics.Stopwatch retry){
        IDevices devices=null;IDevice endpoint=null;object client=null,service=null;
        IntPtr format=IntPtr.Zero;
        try{
          devices=Enumerator();if(String.IsNullOrEmpty(Device))devices.GetDefaultAudioEndpoint(0,1,out endpoint);else devices.GetDevice(Device,out endpoint);
          string endpointId=EndpointId(endpoint);
          var iid=typeof(IClient).GUID;endpoint.Activate(ref iid,23,IntPtr.Zero,out client);
          var audio=(IClient)client;
          format=Marshal.AllocCoTaskMem(18);
          Marshal.WriteInt16(format,0,3);Marshal.WriteInt16(format,2,2);Marshal.WriteInt32(format,4,Rate);
          Marshal.WriteInt32(format,8,Rate*8);Marshal.WriteInt16(format,12,8);Marshal.WriteInt16(format,14,32);Marshal.WriteInt16(format,16,0);
          // Wake on audio engine consumption. A short timed wait can round up
          // beyond the requested queue on a coarse Windows scheduler tick.
          const uint eventCallback=0x40000;
          audio.Initialize(0,0x88000000|eventCallback,400000,0,format,IntPtr.Zero);
          audio.SetEventHandle(wake.SafeWaitHandle.DangerousGetHandle());
          var renderer=typeof(IRender).GUID;audio.GetService(ref renderer,out service);
          var target=(IRender)service;
          uint capacity;audio.GetBufferSize(out capacity);
          if(capacity>24000)throw new IOException("The endpoint requested an oversized audio buffer.");
          var mix=new float[capacity*2];
          // Prime only the cold endpoint. Never advance a voice or a recording
          // tap in the first device period while the stream synchronizes.
          long standard,minimum;audio.GetDevicePeriod(out standard,out minimum);
          uint prime=(uint)Math.Min(capacity,Math.Max(1L,(standard*Rate+9999999)/10000000));
          IntPtr silent;target.GetBuffer(prime,out silent);target.ReleaseBuffer(prime,2);
          double lastSignal=0;
          var clock=System.Diagnostics.Stopwatch.StartNew();
          long nextEndpointCheck=500;
          try{
            audio.Start();State="Streaming · WASAPI shared";
            while(true){
              lock(sync)if(closing)break;
              if(clock.ElapsedMilliseconds>=nextEndpointCheck){
                if(String.IsNullOrEmpty(Device)&&DefaultEndpointChanged(devices,endpointId))break;
                nextEndpointCheck=clock.ElapsedMilliseconds+500;
              }
              uint padding;audio.GetCurrentPadding(out padding);
              bool hasSignal=HasSignal();
              if(hasSignal)lastSignal=clock.Elapsed.TotalMilliseconds;
              if(!hasSignal&&clock.Elapsed.TotalMilliseconds-lastSignal>350)break;
              uint goal=(uint)(48*QueueMs);
              uint frames=Math.Min(capacity-padding,padding<goal?goal-padding:0);
              if(frames>0&&hasSignal){
                IntPtr data;target.GetBuffer(frames,out data);
                Render(mix,(int)frames);
                Marshal.Copy(mix,0,data,(int)frames*2);target.ReleaseBuffer(frames,0);
                retry.Restart();
              }
              wake.WaitOne(100); // Bounded wait also checks loss and idle shutdown.
            }
          }finally{try{audio.Stop();}catch(COMException failure) when(EndpointChanged(failure)){} }
        }finally{
          if(format!=IntPtr.Zero)Marshal.FreeCoTaskMem(format);
          if(service!=null)Marshal.ReleaseComObject(service);
          State="Idle";if(client!=null)Marshal.ReleaseComObject(client);
          if(endpoint!=null)Marshal.ReleaseComObject(endpoint);
          if(devices!=null)Marshal.ReleaseComObject(devices);
        }
      }
      void Render(float[] buffer,int frames){
        Array.Clear(buffer,0,frames*2);
        lock(sync){
          foreach(var voice in voices){
            if(voice.Paused||voice.Ended)continue;
            var wave=voice.Wave;
            for(int i=0;i<frames;i++){
              int limit=voice.Loop?voice.LoopLast:voice.Last;
              if(voice.Cursor>=limit){
                if(!voice.Loop){voice.Ended=true;break;}
                voice.Cursor=voice.LoopFirst+(voice.Cursor-limit)%(voice.LoopLast-voice.LoopFirst);
              }
              float envelope=voice.Attack==0?1:Math.Min(1,voice.Age/(float)voice.Attack);
              voice.Age++;
              if(voice.ReleaseAge>=0){
                if(voice.ReleaseAge>=voice.Release){voice.Ended=true;break;}
                envelope*=1-voice.ReleaseAge++/(float)voice.Release;
              }
              int first=(int)voice.Cursor,second=Math.Min(limit-1,first+1);
              float blend=(float)(voice.Cursor-first);
              first*=wave.Channels;second*=wave.Channels;
              int right=wave.Channels-1;
              buffer[i*2]+=(wave.Samples[first]*(1-blend)+wave.Samples[second]*blend)*voice.Left*envelope;
              buffer[i*2+1]+=(wave.Samples[first+right]*(1-blend)+wave.Samples[second+right]*blend)*voice.Right*envelope;
              voice.Cursor+=voice.Rate;
            }
          }
          foreach(var voice in voices)if(!voice.Loop&&voice.Cursor>=voice.Last)voice.Ended=true;
          voices.RemoveAll(v=>v.Ended);
          tap?.Push(buffer,frames,2);
          monitor?.Mix(buffer,frames);
          ApplyMaster(buffer,frames*2,masterGain);
        }
      }
      internal static void ApplyMaster(float[] buffer,int count,float gain){
        if(gain==0){Array.Clear(buffer,0,count);return;}
        for(int i=0;i<count;i++)buffer[i]=Math.Max(-1,Math.Min(1,buffer[i]*gain));
      }
      public void Dispose(){
        lock(sync){closing=true;voices.Clear();audition=null;wake.Set();}
        if(worker.Join(2000))wake.Dispose();
      }
    }
  }
}
