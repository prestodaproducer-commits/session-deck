// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

namespace Sonus {
  internal sealed partial class Launcher {
    Audio.Take take;
    Audio.Endpoint input=new Audio.Endpoint{Label="Sample Lab mix · before master",Flow=2};
    int nativeChannel;
    int firstInput,takeChannels=2,takeRate=48000,takeBits=24;
    double trimDb;
    string takeFolder="",takeName="Take";
    bool recording {get{return take!=null&&!take.Finished;}}
    readonly Timer takeStatus=new Timer{Interval=100};
    void RecordPage(){
      var statusLine=Line("",true);
      var meter=Line("");
      var report=Line("");
      Action update=()=>{
        statusLine.Text=input.Label+"   ·   "+takeChannels+" ch from "+(firstInput+1)+"   ·   "+takeRate+" Hz / "+takeBits+" bit   ·   "+trimDb+" dB";
        if(take==null){meter.Text="Ready";return;}
        var db=20*Math.Log10(Math.Max(.0001,take.Peak));
        meter.Text=(recording?"Recording":"Stopped")+"   "+take.Seconds.ToString("0.0")+" s    "+new string('▮',Math.Max(0,Math.Min(32,(int)(32+db/2))))+
          "   "+db.ToString("0.0")+" dBFS"+(take.Clipped?"   CLIP":"")+"   ·   "+take.Gaps+" gaps";
        report.Text=take.Label+"   "+(take.Failure??"")+"   "+(take.PathName??"");
      };
      var timer=new Timer{Interval=70};timer.Tick+=(s,e)=>update();timer.Start();meter.Disposed+=(s,e)=>timer.Dispose();
      Action<bool> start=listen=>{
        if(recording)return;
        if(listen&&input.Flow!=1&&input.Flow!=3){message.Text="Monitoring requires a microphone or interface input. Loopback monitoring is disabled.";return;}
        if(listen&&!Confirm("Use headphones. Confirm the input is not a loopback or a return from this output. Start input monitoring and recording?"))return;
        if(!listen&&input.Flow!=2&&!Confirm("Record "+input.Label+"? Only record permitted audio. Output loopback includes all apps on that endpoint."))return;
        take=new Audio.Take(SampleAudio,input,firstInput,takeChannels,takeRate,takeBits,trimDb,listen);
        take.SetDestination(takeFolder,takeName);
        take.Start();takeStatus.Start();update();
      };
      Actions(Do("Source and format",()=>{
        if(recording){message.Text="Stop this take first.";return;}
        var sources=new System.Collections.Generic.List<Audio.Endpoint>{new Audio.Endpoint{Flow=2,Label="Sample Lab mix · before master"}};
        if(prefs.LabBackend=="ASIO")sources.Add(new Audio.Endpoint{Flow=3,Id=prefs.LabDriver,Label="ASIO · "+prefs.LabDriver});
        foreach(var flow in new[]{1,0})try{
          foreach(var ep in Audio.Devices(flow)){ep.Label=(flow==1?"Input · ":"All output · ")+ep.Label;sources.Add(ep);}
        }catch(Exception ex){message.Text=ex.Message;}
        int self=Process.GetCurrentProcess().Id;
        foreach(var p in Process.GetProcesses())using(p)try{
          if(p.Id!=self&&p.MainWindowHandle!=IntPtr.Zero)sources.Add(new Audio.Endpoint{Flow=0,Pid=p.Id,Label="App · "+p.ProcessName+" #"+p.Id,Started=p.StartTime.ToUniversalTime().Ticks});
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        int selectedSource=sources.FindIndex(x=>x.Flow==input.Flow&&x.Id==input.Id&&x.Pid==input.Pid&&x.Started==input.Started);
        if(selectedSource<0)message.Text="Previous input unavailable. Choose a source before recording.";
        var choice=Options(sources.Select(x=>x.Label).ToArray(),selectedSource);
        var channel=Number(1,64,selectedSource<0?1:firstInput+1);var width=Options(new[]{"Mono","Stereo pair"},takeChannels-1);
        var rate=Options(new[]{"44100","48000","96000"},Array.IndexOf(new[]{44100,48000,96000},takeRate));
        var depth=Options(new[]{"16","24","32"},(takeBits-16)/8);var gain=Number(-48,24,(decimal)trimDb,1);
        choice.SelectedIndexChanged+=(s,e)=>{
          if(choice.SelectedIndex>=0)channel.Value=sources[choice.SelectedIndex].Flow==3?nativeChannel+1:1;
        };
        FormFields("Recording source",()=>{
          var chosen=sources[choice.SelectedIndex];
          if((chosen.Flow==2||chosen.Pid!=0)&&(int)channel.Value+width.SelectedIndex>2)
            throw new IOException("The mix and application sources provide channels 1 and 2 only.");
          input=chosen;firstInput=(int)channel.Value-1;takeChannels=width.SelectedIndex+1;
          if(input.Flow==3)nativeChannel=firstInput;
          takeRate=int.Parse(rate.Text);takeBits=int.Parse(depth.Text);trimDb=(double)gain.Value;update();
        },FieldOf("Audio source",choice),FieldOf("First channel",channel),FieldOf("Channels",width),FieldOf("WAV rate",rate),FieldOf("PCM depth",depth),FieldOf("Digital gain (dB)",gain));
      }),Do("Start recording",()=>start(false)),Do("Stop and save",()=>take?.Stop()),Do("Monitor + record",()=>start(true)));
      Actions(Do("Name and folder",()=>{
        if(recording){message.Text="Finish the take first.";return;}
        var folder=Field(takeFolder);var label=Field(takeName);
        FormFields("Private recording destination",()=>{
          string sub=String.IsNullOrWhiteSpace(folder.Text)?"":SampleStore.ValidName(folder.Text.Trim());
          string prefix=SampleStore.ValidName(label.Text.Trim());
          takeName=prefix;takeFolder=sub;Navigate(current);
        },FieldOf("WAV name prefix",label),FieldOf("Subfolder in Takes",folder));
      }),Do("Cancel take",()=>{
        if(recording&&Confirm("Discard this unsaved take?"))take.Cancel();
      }),Do("Recover take",()=>{
        if(recording){message.Text="Finish the take first.";return;}
        string path=ChooseFile("Open an interrupted private recording","Recording checkpoint|*.labtake",Path.Combine(SampleStore.Root,"Takes"));
        if(path!=null)RunSampleJob("Recovering…",token=>Audio.Take.Recover(path,token),file=>{
          message.Text="Recovered "+file;ImportAudio(new[]{file});
        });
      }));
      Line("Takes"+(takeFolder==""?"":"/"+takeFolder)+"   ·   "+takeName+" + date and unique ID");
      Heading("Last take");
      Action<string> send=where=>{
        if(recording||take?.PathName==null){message.Text="Finish a take first.";return;}
        string file=take.PathName;
        RunSampleJob("Opening take…",token=>sampleIndex.VerifiedTake(file,token),item=>{
          if(where=="Play"){var w=WaveFile.Read(file);SampleAudio.PlayPreview(w,0,1,false,0,1,prefs.PreviewVolume/100f);return;}
          if(where=="Sampler"){AssignLab(item,new SampleRecipe(),new[]{Tuple.Create(0d,1d)});return;}
          labSelection=item;Navigate(where);
        });
      };
      Actions(Do("Play take",()=>send("Play")),Do("Stop playback",StopPreview),Do("Sample Editor",()=>send("Sample Lab")),Do("Chop",()=>send("Lab Chop")),Do("Assign to pad",()=>send("Sampler")));
      Line("Choose a running FM-1 emulator or another window for application capture. Output loopback records the whole device. Capture paths require device qualification.");
      Line("Internal resampling stays active across tools. Stop and save before leaving Sample Lab. Each take ends at the 32 MiB PCM file or 16 million sample memory limit.");
      update();
    }
    void ResetNativeInput(){
      if(input.Flow!=3)return;
      input=new Audio.Endpoint{Label="Sample Lab mix · before master",Flow=2};firstInput=0;
    }
    void LabSettings(){
      Heading("Audio driver and output");
      var driverState=Line("");
      Action fallback=()=>{
        if(recording){message.Text="Stop recording first.";return;}
        sampleAudio?.Dispose();sampleAudio=null;ResetNativeInput();prefs.LabBackend="Shared";prefs.LabOutput=null;
        Core.Save(prefs);Navigate(current);
      };
      Actions(Do("ASIO driver",()=>{
        if(recording){message.Text="Stop recording first.";return;}
        var names=Audio.Asio();
        if(names.Length==0){message.Text="No ASIO driver found. Use Windows default.";return;}
        var drivers=Options(names,Math.Max(0,Array.IndexOf(names,prefs.LabDriver)));
        FormFields("Native ASIO · inspect driver",()=>{
          sampleAudio?.Dispose();sampleAudio=null;
          string selected=names[drivers.SelectedIndex];
          var caps=Audio.SampleMixer.Inspect(selected);
          var outputs=Options(Enumerable.Range(0,caps.Outputs.Length-1).Select(i=>(i+1)+" / "+(i+2)+" · "+caps.Outputs[i]+" + "+caps.Outputs[i+1]).ToArray(),selected==prefs.LabDriver?Math.Max(0,Math.Min(caps.Outputs.Length-2,prefs.LabPair)):0);
          var inputs=Options(caps.Inputs.Length==0?new[]{"No inputs"}:caps.Inputs.Select((n,i)=>(i+1)+" · "+n).ToArray(),selected==prefs.LabDriver?nativeChannel:0);
          FormFields(caps.ToString(),()=>{
            prefs.LabBackend="ASIO";prefs.LabDriver=selected;prefs.LabPair=outputs.SelectedIndex;
            nativeChannel=Math.Max(0,inputs.SelectedIndex);
            if(input.Flow==3&&caps.Inputs.Length==0)ResetNativeInput();
            if(input.Flow==3){
              input=new Audio.Endpoint{Flow=3,Id=selected,Label="ASIO · "+selected};
              firstInput=inputs.SelectedIndex;
              if(firstInput+takeChannels>caps.Inputs.Length)takeChannels=1;
            }
            Core.Save(prefs);Navigate(current);
          },FieldOf("Stereo output",outputs),FieldOf("First input for Record",inputs));
        },FieldOf("Installed names · verify on open",drivers));
      }),Do("Windows default",fallback));
      Line("ASIO uses the current driver rate and preferred buffer. Choose ASIO again in Record to capture. Exclusive access may be unavailable.");
      Line("48 kHz stereo mixer   ·   "+prefs.LabBuffer+" ms queue   ·   "+(prefs.NativeAudioMuted?"Muted":prefs.NativeAudioVolume+"%"));
      Actions(Do("Output and level",()=>{
        if(recording){message.Text="Stop recording before switching devices.";return;}
        var list=Audio.Devices(0);list.Insert(0,new Audio.Endpoint{Label="Follow Windows default"});
        var devices=Options(list.Select(x=>x.Label).ToArray(),list.FindIndex(x=>x.Id==prefs.LabOutput));
        var mode=Options(new[]{"WASAPI shared","WASAPI exclusive · if supported"},prefs.LabBackend=="Exclusive"?1:0);
        var buffer=Number(10,40,Math.Max(10,Math.Min(40,prefs.LabBuffer)));var volume=Number(0,100,prefs.NativeAudioVolume);
        FormFields("Lab output",()=>{
          ResetNativeInput();prefs.LabBackend=mode.SelectedIndex==1?"Exclusive":"Shared";prefs.LabOutput=list[devices.SelectedIndex].Id;prefs.LabBuffer=(int)buffer.Value;prefs.NativeAudioVolume=(int)volume.Value;
          sampleAudio?.Dispose();sampleAudio=null;Core.Save(prefs);Navigate(current);
        },FieldOf("Windows mode",mode),FieldOf("Output",devices),FieldOf("Queue (ms)",buffer),FieldOf("Master %",volume));
      }),Do(prefs.NativeAudioMuted?"Unmute":"Mute",()=>{
        prefs.NativeAudioMuted=!prefs.NativeAudioMuted;SampleAudio.SetMaster(prefs.NativeAudioVolume,prefs.NativeAudioMuted);Core.Save(prefs);Navigate(current);
      }),Do("Test tone",()=>SampleAudio.PlayTestTone()),Do("Preview settings",PreviewSettings),Do("Library locations",LibraryLocations));
      var timer=new Timer{Interval=250};timer.Tick+=(s,e)=>{driverState.Text="Selected · "+(prefs.LabBackend=="ASIO"?prefs.LabDriver:prefs.LabBackend+" WASAPI")+"   |   "+(sampleAudio?.State??"Idle");var error=sampleAudio?.TakeError();if(error!=null)message.Text=error;};
      timer.Start();Line("Use Record for input selection and take format.").Disposed+=(s,e)=>timer.Dispose();
    }
  }
}
