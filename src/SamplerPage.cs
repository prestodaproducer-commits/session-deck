// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Sonus {
  internal sealed partial class Launcher {
    SonusKit workingKit;
    ControllerProfile padProfile;
    int padBank,padSelected;
    string ActiveKitPath {get{return Path.Combine(KitStore.Root,"Current.json");}}
    string ActiveProfilePath {get{return Path.Combine(KitStore.Root,"Controller.json");}}
    void EnsureSampler(){
      if(padProfile==null){
        padProfile=File.Exists(ActiveProfilePath)?SampleStore.ReadJson<ControllerProfile>(ActiveProfilePath):new ControllerProfile();
        padProfile.Validate();
      }
      if(workingKit==null){
        workingKit=File.Exists(ActiveKitPath)?SampleStore.ReadJson<SonusKit>(ActiveKitPath):SonusKit.Empty(16);
        workingKit.Validate();
      }
      padSelected=Math.Min(workingKit.Pads.Count-1,padSelected);
      padBank=padSelected/padProfile.BankSize;
    }
    void SaveCurrentKit(SonusKit kit){
      kit.RefreshSchema();kit.Validate();SampleStore.SaveJson(ActiveKitPath,kit);workingKit=kit;
    }
    void SaveController(ControllerProfile profile){
      profile.Validate();SampleStore.SaveJson(ActiveProfilePath,profile);padProfile=profile;
    }
    bool SelectAssignment(int count,out int start){
      var position=Number(1,workingKit.Pads.Count,padSelected+1);int value=-1;
      FormFields("Assign samples to pads",()=>{
        value=(int)position.Value-1;
        if(value+count>64){value=-1;throw new InvalidOperationException("Choose up to 64 pads that fit from the starting position.");}
        int last=Math.Min(64,value+count);
        var replace=workingKit.Pads.Skip(value).Take(last-value).Any(p=>!p.Locked&&p.Samples().Any(sample=>sample.HasSample));
        if(replace&&!Confirm("Replace unlocked sample assignments from pad "+(value+1)+" to pad "+last+"?"))value=-1;
      },FieldOf("First pad",position));
      start=value;return value>=0;
    }
    void AssignLibrarySelection(LibraryItem item){
      var samples=SelectedLibraryItems(item).Where(x=>!x.Missing&&x.Format==".wav").ToArray();
      if(samples.Length==0){message.Text="Select or mark online PCM WAV files.";return;}
      EnsureSampler();int start;
      if(!SelectAssignment(samples.Length,out start))return;
      RunSampleJob("Preparing pad assignments…",token=>{
        var kit=workingKit.Copy();ExpandKit(kit,start+samples.Length);
        int slot=start;
        foreach(var sample in samples){
          if(slot>=kit.Pads.Count)break;
          if(!kit.Pads[slot].Locked){
            var source=SourceSample.Open(sample.Path,token);sample.Hash=source.Hash;kit.Pads[slot]=KitStore.Assign(sample);
          }
          slot++;
        }
        return kit;
      },kit=>{SaveCurrentKit(kit);padSelected=start;Navigate("Sampler");});
    }
    void AssignLab(LibraryItem item,SampleRecipe recipe,Tuple<double,double>[] slices){
      var ranges=slices.Where(r=>Math.Max(recipe.Start,r.Item1)<Math.Min(recipe.End,r.Item2)).ToArray();
      if(ranges.Length==0){message.Text="There are no slices inside the crop.";return;}
      EnsureSampler();int start;
      if(!SelectAssignment(ranges.Length,out start))return;
      var kit=workingKit.Copy();ExpandKit(kit,start+ranges.Length);
      for(int i=0;i<ranges.Length&&start+i<kit.Pads.Count;i++){
        if(kit.Pads[start+i].Locked)continue;
        var range=ranges[i];
        var assignment=KitStore.Assign(item,SliceExport.ForRange(recipe,range.Item1,range.Item2));
        assignment.Label+=" / "+(i+1);kit.Pads[start+i]=assignment;
      }
      SaveCurrentKit(kit);padSelected=start;Navigate("Sampler");
    }
    static void ExpandKit(SonusKit kit,int count){
      int size=new[]{4,8,16,32,64}.First(n=>n>=Math.Min(64,count));
      while(kit.Pads.Count<size)kit.Pads.Add(new PadAssignment());
    }
    internal static float PadGain(ControllerProfile profile,PadAssignment pad,int velocity){
      return profile.Velocity(velocity)*(float)Math.Pow(10,pad.Gain/20);
    }
    void SamplerPage(bool generator){
      EnsureSampler();
      var note=Line("");
      var grid=Cards(120,90);
      var preload=new Dictionary<PadAssignment,WaveFile>();
      var sounding=new Dictionary<int,Audio.SampleMixer.Voice>();
      Midi.Route route=null;
      int learn=-1;
      CancellationTokenSource preloading=null;
      var timer=new Timer{Interval=6};
      Action clear=()=>{
        if(sampleAudio!=null)sampleAudio.StopAll();
        sounding.Clear();preload.Clear();learn=-1;
      };
      long dropped=0;var devicePoll=System.Diagnostics.Stopwatch.StartNew();
      Action closeMidi=()=>{
        if(route!=null){route.Dispose();route=null;}
        foreach(var entry in sounding.Where(k=>k.Key>=128).ToArray()){sampleAudio?.Release(entry.Value);sounding.Remove(entry.Key);}
        dropped=0;learn=-1;
      };
      Action show=null;
      Func<int,int,int,Audio.SampleMixer.Voice> play=(slot,velocity,offset)=>{
        WaveFile wave;
        var pad=workingKit.Pads[slot];
        var sample=pad.AtVelocity(velocity);
        if(!preload.TryGetValue(sample,out wave)){message.Text="Pad "+(slot+1)+" has no loaded audio at velocity "+velocity+".";return null;}
        var r=sample.Recipe;bool region=r.LoopEnd>r.LoopStart;
        bool loop=pad.Mode=="Loop"||pad.Mode=="Gated"&&region;
        return SampleAudio.PlayPad(wave,loop,region?r.LoopStart:0,region?r.LoopEnd:1,
          PadGain(padProfile,pad,velocity),pad.Pan,pad.Pitch+offset,pad.Attack,pad.Release,pad.Choke);
      };
      Action<int> editLayers=slot=>EditVelocityLayers(slot,show,null);
      Action<int> audition=slot=>{
        var velocity=Number(1,127,108);
        FormFields("Audition pad "+(slot+1),()=>{
          WaveFile wave;
          if(!preload.TryGetValue(workingKit.Pads[slot].AtVelocity((int)velocity.Value),out wave))
            throw new InvalidOperationException("No audio is loaded for that velocity.");
          var pad=workingKit.Pads[slot];
          SampleAudio.PlayPad(wave,false,0,1,PadGain(padProfile,pad,(int)velocity.Value),pad.Pan,pad.Pitch,pad.Attack,pad.Release,pad.Choke);
        },FieldOf("MIDI velocity",velocity));
      };
      Action<int> choose=slot=>{
        padSelected=slot;
        foreach(var child in grid.Controls.OfType<ConsoleButton>()){child.Selected=(int)child.Tag==slot;child.Invalidate();}
        var mapping=padProfile.Pads[slot];note.Text=workingKit.Name+" · Pad "+(slot+1)+" · MIDI "+mapping.Note+" / CH "+mapping.Channel+
          " · "+padProfile.Name+" · Bank "+(padBank+1);
      };
      Action<int> configure=slot=>{
        var kit=workingKit.Copy();var pad=kit.Pads[slot];
        var label=Field(pad.Label);
        var modes=new[]{"One-shot","Gated","Loop","Chromatic"};var mode=Options(modes,Array.IndexOf(modes,pad.Mode));
        var gain=Number(-60,24,(decimal)pad.Gain,1);var pan=Number(-100,100,(decimal)(pad.Pan*100));var pitch=Number(-24,24,(decimal)pad.Pitch,1);
        var attack=Number(0,2000,pad.Attack);var release=Number(0,2000,pad.Release);var choke=Number(0,16,pad.Choke);
        var locked=new CheckBox{Checked=pad.Locked};var reverse=new CheckBox{Checked=pad.Recipe.Reverse};
        FormFields("Pad "+(slot+1)+" settings",()=>{
          pad.Label=label.Text;pad.Mode=(string)mode.SelectedItem;pad.Gain=(double)gain.Value;pad.Pan=(double)pan.Value/100;
          pad.Pitch=(double)pitch.Value;pad.Attack=(int)attack.Value;pad.Release=(int)release.Value;pad.Choke=(int)choke.Value;pad.Locked=locked.Checked;if(reverse.Checked!=pad.Recipe.Reverse)foreach(var sound in pad.Samples())sound.Recipe.Reverse=reverse.Checked;
          SaveCurrentKit(kit);show();
        },FieldOf("Label",label),FieldOf("Playback",mode),FieldOf("Gain dB",gain),FieldOf("Pan %",pan),FieldOf("Pitch semitones",pitch),
           FieldOf("Attack ms",attack),FieldOf("Release ms",release),FieldOf("Choke group (0 off)",choke),FieldOf("Lock assignment",locked),FieldOf("Reverse all layers",reverse));
      };
      Action<int> map=slot=>{
        var item=padProfile.Pads[slot];
        var n=Number(0,127,item.Note);var ch=Number(1,16,item.Channel);
        FormFields("MIDI map pad "+(slot+1),()=>{
          var profile=Core.Json.Deserialize<ControllerProfile>(Core.Json.Serialize(padProfile));
          profile.Set(slot,(int)n.Value,(int)ch.Value);SaveController(profile);choose(slot);
        },FieldOf("MIDI note",n),FieldOf("MIDI channel",ch));
      };
      show=async ()=>{
        clear();
        if(preloading!=null)preloading.Cancel();
        if(pageJobs==null||grid.IsDisposed)return;
        var job=CancellationTokenSource.CreateLinkedTokenSource(pageJobs.Token);preloading=job;
        int first=padBank*padProfile.BankSize,last=Math.Min(workingKit.Pads.Count,first+padProfile.BankSize);
        var snapshot=workingKit;
        while(grid.Controls.Count>0)grid.Controls[0].Dispose();
        for(int i=first;i<last;i++){
          int slot=i;
          var pad=workingKit.Pads[slot];
          var tile=Tile(grid,String.IsNullOrEmpty(pad.Label)?"Pad "+(i+1):pad.Label,
            (pad.Locked?"Locked · ":"")+pad.Mode+(pad.Layers?.Count>0?" · "+pad.Layers.Count+" layers":""),""+(i+1),()=>{
              choose(slot);
              Audio.SampleMixer.Voice prior;
              bool loop=workingKit.Pads[slot].Mode=="Loop";
              if(loop&&sounding.TryGetValue(slot,out prior)){SampleAudio.Release(prior);sounding.Remove(slot);return;}
              if(workingKit.Pads[slot].Mode=="Gated")return;
              var voice=play(slot,108,0);if(voice!=null&&loop)sounding[slot]=voice;
            });
          if(pad.Mode=="Gated"){
            Audio.SampleMixer.Voice heldVoice=null;
            tile.ContactDown=()=>{choose(slot);heldVoice=play(slot,108,0);};
            tile.ContactUp=()=>{if(heldVoice!=null)SampleAudio.Release(heldVoice);heldVoice=null;};
          }
          var contacts=new Dictionary<int,Audio.SampleMixer.Voice>();
          tile.PadContact=(finger,down)=>Safe(()=>{
            if(down){
              if(pad.Mode!="Gated"){tile.PerformClick();return;}
              choose(slot);contacts[finger]=play(slot,108,0);
            }else{
              Audio.SampleMixer.Voice voice;
              if(contacts.TryGetValue(finger,out voice)){sampleAudio?.Release(voice);contacts.Remove(finger);}
            }
          });
          tile.Tag=slot;tile.AccessibleName="Pad "+(slot+1)+" "+tile.Text;
          var menu=new ContextMenuStrip{BackColor=Surface,ForeColor=Ink,Font=Theme.Body};
          menu.Items.Add("Pad settings",null,(s,e)=>Safe(()=>{choose(slot);configure(slot);}));
          menu.Items.Add("Velocity layers",null,(s,e)=>Safe(()=>{choose(slot);editLayers(slot);}));
          menu.Items.Add("Audition velocity",null,(s,e)=>Safe(()=>{choose(slot);audition(slot);}));
          menu.Items.Add("MIDI note and channel",null,(s,e)=>Safe(()=>{choose(slot);map(slot);}));
          menu.Items.Add("MIDI Learn",null,(s,e)=>{if(route==null){message.Text="Connect a MIDI input first.";return;}choose(slot);learn=slot;message.Text="Play a MIDI note for pad "+(slot+1)+".";});
          tile.ContextMenuStrip=menu;tile.Disposed+=(s,e)=>menu.Dispose();
        }
        FitRows();choose(Math.Max(first,Math.Min(last-1,padSelected)));
        try{
          var bank=await SampleJobs.Process(token=>{
            long memory=0;var clips=new Dictionary<PadAssignment,WaveFile>();var errors=new List<string>();
            var assignments=snapshot.Pads.Skip(first).Take(last-first)
              .SelectMany((pad,i)=>pad.Samples().Where(sample=>sample.HasSample).Select(sample=>new {Slot=first+i,Sample=sample}));
            foreach(var row in assignments){
              token.ThrowIfCancellationRequested();var sample=row.Sample;
              try{
                var source=KitStore.Source(sample,sampleIndex,token);
                var render=SampleDsp.Render(source.Wave,sample.Recipe,token);
                memory+=render.Samples.LongLength*4;
                if(memory>96L*1024*1024){errors.Add("Bank exceeds 96 MiB. Reduce bank size or sample length.");break;}
                clips[sample]=render;
              }catch(InvalidDataException error){errors.Add("Pad "+(row.Slot+1)+": "+error.Message);}
              catch(IOException error){errors.Add("Pad "+(row.Slot+1)+": "+error.Message);}
              catch(UnauthorizedAccessException error){errors.Add("Pad "+(row.Slot+1)+": "+error.Message);}
            }
            return Tuple.Create(clips,errors);
          },job.Token);
          if(!grid.IsDisposed&&preloading==job&&!job.IsCancellationRequested){
            preload=bank.Item1;
            if(bank.Item2.Count>0)message.Text=bank.Item2[0];
            else if(preload.Count>0)message.Text=preload.Count+" pad samples ready.";
          }
        }catch(OperationCanceledException){}
        catch(Exception error){Core.Log(error);if(!grid.IsDisposed&&preloading==job)message.Text=error.Message;}
        finally{if(preloading==job)preloading=null;job.Dispose();}
      };
      Action<int> bankChange=offset=>{
        int next=Math.Max(0,Math.Min((workingKit.Pads.Count-1)/padProfile.BankSize,padBank+offset));
        if(next!=padBank){padBank=next;padSelected=next*padProfile.BankSize;show();}
      };
      Action midiDevice=()=>{
        var names=Midi.Inputs();var ports=Options(new[]{"Disconnect"}.Concat(names).ToArray(),Array.IndexOf(names,padProfile.Device)+1);
        FormFields("Sampler MIDI device",()=>{
          closeMidi();clear();
          if(ports.SelectedIndex>0){
            string device=names[ports.SelectedIndex-1];
            route=new Midi.Route(device,null,0);
            var profile=Core.Json.Deserialize<ControllerProfile>(Core.Json.Serialize(padProfile));
            profile.Device=device;SaveController(profile);
          }
          show();
        },FieldOf("Input port",ports));
      };
      timer.Tick+=(s,e)=>Safe(()=>{
        if(sampleAudio!=null){string failure=sampleAudio.TakeError();if(failure!=null)message.Text=failure;}
        if(route==null)return;
        if(route.Dropped!=dropped||devicePoll.ElapsedMilliseconds>=1000){
          devicePoll.Restart();
          bool available=false;
          try{available=route.Dropped==dropped&&Midi.Inputs().Contains(padProfile.Device);}catch(Exception ex){Core.Log(ex);}
          if(!available){
            sampleAudio?.StopAll();sounding.Clear();closeMidi();learn=-1;
            message.Text="MIDI input lost or overloaded. Voices stopped. Select MIDI device to reconnect.";return;
          }
        }
        try{route.Drain(word=>{
          int status=(int)(word&0xf0),channel=(int)(word&15)+1,n=(int)(word>>8&127),velocity=(int)(word>>16&127);
          if(status==0xb0&&(n==120||n==123)){sampleAudio?.StopAll();sounding.Clear();return;}
          if(status!=0x90&&status!=0x80)return;
          int key=(channel-1)*128+n;
          message.Text="MIDI   "+channel+"   ·   Note "+n+"   ·   Velocity "+velocity;
          if(status==0x80||velocity==0){
            Audio.SampleMixer.Voice voice;if(sounding.TryGetValue(128+key,out voice)){SampleAudio.Release(voice);sounding.Remove(128+key);}
            return;
          }
          if(learn>=0){
            var profile=Core.Json.Deserialize<ControllerProfile>(Core.Json.Serialize(padProfile));
            profile.Set(learn,n,channel);SaveController(profile);choose(learn);learn=-1;message.Text="MIDI assignment saved.";return;
          }
          int first=padBank*padProfile.BankSize,last=Math.Min(workingKit.Pads.Count,first+padProfile.BankSize);
          int slot=-1;
          for(int i=first;i<last;i++)if(padProfile.Pads[i].Note==n&&padProfile.Pads[i].Channel==channel){slot=i;break;}
          int offset=0;
          if((slot<0||!workingKit.Pads[slot].AtVelocity(velocity).HasSample)&&workingKit.Pads[padSelected].Mode=="Chromatic"&&padProfile.Pads[padSelected].Channel==channel){
            slot=padSelected;offset=n-padProfile.Pads[slot].Note;
          }
          if(slot<0)return;
          Audio.SampleMixer.Voice prior;
          string mode=workingKit.Pads[slot].Mode;
          if(mode=="Loop"&&sounding.TryGetValue(slot,out prior)){SampleAudio.Release(prior);sounding.Remove(slot);return;}
          if(sounding.TryGetValue(128+key,out prior)){SampleAudio.Release(prior);sounding.Remove(128+key);}
          var current=play(slot,velocity,offset);
          if(current!=null&&mode=="Gated")sounding[128+key]=current;
          else if(current!=null&&mode=="Loop")sounding[slot]=current;
        });}catch(Exception ex){sampleAudio?.StopAll();sounding.Clear();closeMidi();message.Text=ex.Message;Core.Log(ex);}
      });
      timer.Start();
      grid.Disposed+=(s,e)=>{timer.Dispose();foreach(var voice in sounding.Values)sampleAudio?.Release(voice);sounding.Clear();closeMidi();if(preloading!=null)preloading.Cancel();};
      Actions(Do("Library",()=>Navigate("Sound Library")),Do(generator?"Sampler":"Kit Generator",()=>Navigate(generator?"Sampler":"Kit Generator")),
        Do("Previous bank",()=>bankChange(-1)),Do("Next bank",()=>bankChange(1)),Do("Select pad",()=>{
          var value=Number(1,workingKit.Pads.Count,padSelected+1);
          FormFields("Select pad",()=>{padSelected=(int)value.Value-1;padBank=padSelected/padProfile.BankSize;show();},FieldOf("Pad number",value));
        }),Do("Pad settings",()=>configure(padSelected)),Do("Stop all pads",()=>{if(sampleAudio!=null)sampleAudio.StopAll();sounding.Clear();}));
      Actions(Do("MIDI device",midiDevice),Do("MIDI note / channel",()=>map(padSelected)),Do("Learn selected pad",()=>{
        if(route==null){message.Text="Connect a MIDI input first.";return;}
        learn=padSelected;message.Text="Play a MIDI note for pad "+(learn+1)+".";
      }),Do("Controller profiles",()=>ControllerProfiles(()=>{closeMidi();padBank=padSelected/padProfile.BankSize;show();})),
        Do("Duplicate / move pad",()=>{
          var slot=Number(1,workingKit.Pads.Count,padSelected+1);var operation=Options(new[]{"Duplicate assignment","Swap assignments","Clear selected"},0);
          FormFields("Rearrange pad assignments",()=>{
            var kit=workingKit.Copy();int dest=(int)slot.Value-1;
            if(kit.Pads[dest].Locked||kit.Pads[padSelected].Locked)throw new InvalidOperationException("Unlock the relevant pads first.");
            var source=kit.Pads[padSelected];
            if(operation.SelectedIndex==2)kit.Pads[padSelected]=new PadAssignment();
            else if(operation.SelectedIndex==1){kit.Pads[padSelected]=kit.Pads[dest];kit.Pads[dest]=source;}
            else kit.Pads[dest]=source.Copy();
            SaveCurrentKit(kit);show();
          },FieldOf("Operation",operation),FieldOf("Destination pad",slot));
        }));
      Actions(Do("Generate kit",()=>GenerateKit(false,show)),Do("Randomize selected pad",()=>GenerateKit(true,show)),
        Do("Kit files / templates",()=>KitFiles(show)),Do("Favorite kits",()=>FavoriteKits(show)),Do("Export kit for a host",()=>ExportKit()),
        Do("Cancel operation",()=>{if(activeSampleJob!=null)activeSampleJob.Cancel();if(preloading!=null)preloading.Cancel();}));
      Actions(Do("Velocity layers",()=>editLayers(padSelected)),Do("Audition velocity",()=>audition(padSelected)),
        Do("Open pad sample in Sample Lab",()=>OpenPadInLab(padSelected)),Do("Relink pad sample",()=>RelinkPad(padSelected,show)));
      if(generator)Actions(Do("Batch pad settings",()=>EditPadSettingsRange(show)),Do("Open generator preset",()=>{
        var path=ChooseFile("Open kit generator preset","Session Deck kit preset|*.sonuskitrecipe");
        if(path!=null)GenerateKit(false,show,KitGeneratorPreset.Parse(PortableSettings.Read(path,KitGeneratorPreset.Limit)));
      }));
      show();
    }
    void EditPadSettingsRange(Action refresh){
      var first=Number(1,workingKit.Pads.Count,padSelected+1);
      var last=Number(1,workingKit.Pads.Count,padSelected+1);
      var parameter=Options(new[]{"Gain dB","Pan %","Pitch semitones","Attack ms","Release ms","Choke group"},0);
      var value=Number(-60,24,0,1);
      var minimum=new[]{-60,-100,-24,0,0,0};
      var maximum=new[]{24,100,24,2000,2000,16};
      parameter.SelectedIndexChanged+=(s,e)=>{
        int choice=parameter.SelectedIndex;
        value.Value=0;value.Minimum=minimum[choice];value.Maximum=maximum[choice];
        value.DecimalPlaces=choice==0||choice==2?1:0;
      };
      FormFields("Batch pad settings",()=>{
        var kit=workingKit.EditPadRange((int)first.Value-1,(int)(last.Value-first.Value)+1,(pad,i)=>{
          switch(parameter.SelectedIndex){
            case 0:pad.Gain=(double)value.Value;break;
            case 1:pad.Pan=(double)value.Value/100;break;
            case 2:pad.Pitch=(double)value.Value;break;
            case 3:pad.Attack=(int)value.Value;break;
            case 4:pad.Release=(int)value.Value;break;
            case 5:pad.Choke=(int)value.Value;break;
          }
        });
        SaveCurrentKit(kit);refresh();
      },FieldOf("First pad",first),FieldOf("Last pad",last),FieldOf("Parameter to set",parameter),FieldOf("Value",value));
    }
    void OpenPadInLab(int slot){
      var velocity=Number(1,127,108);
      FormFields("Choose pad sample",()=>{
        var sample=workingKit.Pads[slot].AtVelocity((int)velocity.Value).Copy();
        if(!sample.HasSample)throw new InvalidOperationException("No sample is assigned at that velocity.");
        RunSampleJob("Checking the pad source…",token=>{
          var source=KitStore.Source(sample,sampleIndex,token);
          return sampleIndex.Reference(source.Path,token);
        },item=>OpenLab(item,sample.Recipe));
      },FieldOf("MIDI velocity",velocity));
    }
    void RelinkPad(int slot,Action refresh){
      var velocity=Number(1,127,108);
      FormFields("Relink the original sample",()=>{
        var prior=workingKit;
        var edit=prior.Copy();
        var sample=edit.Pads[slot].AtVelocity((int)velocity.Value);
        if(String.IsNullOrEmpty(sample.SourceHash))
          throw new InvalidOperationException("The selected pad sample has no saved checksum. Reassign it from Library.");
        string path=ChooseFile("Locate an identical copy of the missing WAV","PCM WAV|*.wav");
        if(path==null)return;
        RunSampleJob("Verifying replacement location…",token=>{
          var source=SourceSample.Open(path,token);
          if(!String.Equals(sample.SourceHash,source.Hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The selected WAV differs from the original pad sample.");
          KitStore.Relink(sample,source,sampleIndex.Reference(path,token));return edit;
        },updated=>{
          if(prior!=workingKit)throw new InvalidOperationException("The kit changed during relinking. Retry the operation.");
          SaveCurrentKit(updated);refresh();
        });
      },FieldOf("MIDI velocity",velocity));
    }
    void EditVelocityLayers(int slot,Action refresh,PadAssignment prepared){
      var priorKit=workingKit;
      var kit=priorKit.Copy();var pad=kit.Pads[slot];
      if(pad.Locked)throw new InvalidOperationException("Unlock this pad before editing its layers.");
      var layers=pad.Layers??(pad.Layers=new List<PadVelocityLayer>());
      var choices=layers.Select(l=>l.Low+"–"+l.High+" · "+l.Sample.Label).Concat(new[]{"New layer"}).ToArray();
      var layer=Options(choices,prepared==null?0:layers.Count);
      var operation=Options(prepared==null?new[]{"Keep sample","Choose WAV","Remove layer"}:new[]{"Use Sample Lab slice"},0);
      var low=Number(1,127,1);var high=Number(1,127,127);
      Action select=()=>{
        var prior=layer.SelectedIndex<layers.Count?layers[layer.SelectedIndex]:null;
        low.Value=prior?.Low??1;high.Value=prior?.High??127;
        if(prepared==null)operation.SelectedIndex=prior==null?1:0;
      };
      layer.SelectedIndexChanged+=(s,e)=>select();select();
      FormFields("Pad "+(slot+1)+" velocity layers",()=>{
        int position=layer.SelectedIndex;
        var previous=position<layers.Count?layers[position]:null;
        if(prepared==null&&operation.SelectedIndex==2){
          if(previous==null)return;
          layers.RemoveAt(position);SaveCurrentKit(kit);refresh();return;
        }
        if(previous==null&&layers.Count>=PadAssignment.MaximumLayers)
          throw new InvalidOperationException("Remove a layer before adding another.");
        if(low.Value>high.Value||layers.Where((item,i)=>i!=position).Any(item=>low.Value<=item.High&&high.Value>=item.Low))
          throw new InvalidOperationException("Choose a velocity range that does not overlap another layer.");
        int first=(int)low.Value,last=(int)high.Value;
        Action<PadAssignment> save=sample=>{
          if(workingKit!=priorKit)throw new InvalidOperationException("The kit changed while reading the sample. Try the layer edit again.");
          var next=new PadVelocityLayer{Low=first,High=last,Sample=sample};
          if(previous==null)layers.Add(next);else layers[position]=next;
          SaveCurrentKit(kit);refresh();
        };
        if(prepared!=null){save(prepared);return;}
        if(operation.SelectedIndex==0&&previous!=null){save(previous.Sample);return;}
        string path=ChooseFile("Choose a layer sample","PCM WAV|*.wav");
        if(path==null)return;
        RunSampleJob("Reading layer sample…",token=>{
          var source=SourceSample.Open(path,token);var item=sampleIndex.Reference(path,token);
          item.Hash=source.Hash;return KitStore.Assign(item);
        },save);
      },FieldOf("Layer",layer),FieldOf("Action",operation),FieldOf("Lowest velocity",low),FieldOf("Highest velocity",high));
    }
    void ControllerProfiles(Action refresh){
      var mode=Options(new[]{"Save named profile","Recall named profile","Import profile","Export profile"},0);
      var name=Field(padProfile.Name);var curve=Options(new[]{"Linear","Soft","Hard","Fixed"},Array.IndexOf(new[]{"Linear","Soft","Hard","Fixed"},padProfile.Curve));
      var sizes=new[]{4,8,16,32,64};var size=Options(sizes.Select(n=>n.ToString()).ToArray(),Array.IndexOf(sizes,padProfile.BankSize));
      FormFields("Controller profiles",()=>{
        ControllerProfile profile;
        if(mode.SelectedIndex==2){
          var input=ChooseFile("Import controller profile","Session Deck controller|*.sonuscontroller");if(input==null)return;
          profile=SampleStore.ReadJson<ControllerProfile>(input);if(profile==null)throw new InvalidDataException("Missing controller profile.");
        }else{
          profile=Core.Json.Deserialize<ControllerProfile>(Core.Json.Serialize(padProfile));
          profile.Name=SampleStore.ValidName(name.Text.Trim());profile.BankSize=sizes[size.SelectedIndex];profile.Curve=(string)curve.SelectedItem;
          string library=Path.Combine(KitStore.Root,"Controllers",profile.Name+".json");
          if(mode.SelectedIndex==1)profile=SampleStore.ReadJson<ControllerProfile>(library);
          else if(mode.SelectedIndex==3){
            var target=OutputPath("Export controller profile","Session Deck controller|*.sonuscontroller",profile.Name+".sonuscontroller",prefs.ExportFolder);
            if(target==null)return;profile.Validate();SampleStore.SaveJson(target,profile,false);
          }else{
            profile.Validate();
            if(File.Exists(library)&&!Confirm("Replace saved controller profile "+profile.Name+"?"))return;
            SampleStore.SaveJson(library,profile);
          }
        }
        SaveController(profile);refresh();
      },FieldOf("Action",mode),FieldOf("Profile name",name),FieldOf("Velocity curve",curve),FieldOf("Pads per bank",size));
    }
    void GenerateKit(bool single,Action refresh,KitGeneratorPreset preset=null){
      var locations=sampleIndex.Locations().Where(l=>l.Enabled).ToArray();
      var smart=sampleIndex.Smart().Select(item=>new KeyValuePair<string,LibraryQuery>("Smart collection · "+item.Key,item.Value))
        .Concat(sampleIndex.Collections().Select(item=>new KeyValuePair<string,LibraryQuery>("Collection · "+item,new LibraryQuery{Collection=item}))).ToArray();
      var sources=new[]{"Current Library search","All indexed locations","Favorite samples","Pinned folders","Selected folder(s)"}
        .Concat(smart.Select(s=>s.Key)).ToArray();
      int sourceIndex=preset==null?(kitQuery!=null?0:1):preset.Source=="favorites"?2:preset.Source=="pinned"?3:1;
      var source=Options(sources,sourceIndex);
      var sizes=KitGeneratorPreset.PadCounts;
      var size=Options(sizes.Select(n=>n.ToString()).ToArray(),Array.IndexOf(sizes,preset?.PadCount??workingKit.Pads.Count));
      var seed=Number(0,Int32.MaxValue,preset?.Seed??new Random().Next());
      var batch=Number(1,16,1);var constraint=new CheckBox{Checked=preset?.PreferDrums??true};
      var normal=new CheckBox{Checked=preset?.PeakMatch??false};var trim=new CheckBox{Checked=preset?.TrimEdges??false};
      var match=new CheckBox();
      var pattern=Field("");
      var category=Options(new[]{"Use source categories"}.Concat(LibraryIndex.Categories).ToArray(),0);
      var folderFilter=Field("");var folders=MakeButton("Pick folder",()=>{
        var folder=ChooseFolder("Add a source folder");if(folder==null)return;
        folderFilter.Text+=(folderFilter.Text==""?"":";")+folder;
      });
      var recursive=new CheckBox{Checked=true};
      FormFields(single?"Randomize selected pad":preset==null?"Generate kit":"Generate kit · "+preset.Name,()=>{
        var q=source.SelectedIndex==0?(kitQuery??prefs.LibraryView).Copy():source.SelectedIndex>=5?smart[source.SelectedIndex-5].Value.Copy():
          new LibraryQuery{Favorites=source.SelectedIndex==2,Pinned=source.SelectedIndex==3};
        if(category.SelectedIndex>0)q.Category=(string)category.SelectedItem;
        int chosen=(int)seed.Value,count=single?1:(int)batch.Value,pad=single?padSelected:-1;
        bool rms=match.Checked;
        var layout=pattern.Text.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(x=>LibraryIndex.Categories.FirstOrDefault(y=>String.Equals(y,x.Trim(),StringComparison.OrdinalIgnoreCase))).ToArray();
        if(layout.Any(x=>x==null))throw new ArgumentException("Use comma-separated category names from the category picker.");
        bool constrained=constraint.Checked||layout.Length>0,normalize=normal.Checked,remove=trim.Checked,subfolders=recursive.Checked;
        string[] selected=source.SelectedIndex==4?folderFilter.Text.Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries).Select(p=>p.Trim()).ToArray():new string[0];
        if(source.SelectedIndex==4&&selected.Length==0)throw new ArgumentException("Select at least one folder.");
        var prior=workingKit;
        var original=prior.Copy();
        int target=sizes[size.SelectedIndex];
        if(!single){
          if(original.Pads.Skip(target).Any(p=>p.Locked))throw new InvalidOperationException("Unlock pads outside the selected size first.");
          if(target<original.Pads.Count)original.Pads.RemoveRange(target,original.Pads.Count-target);
          ExpandKit(original,target);
          if(target!=prior.Pads.Count){original.ExportNotes=null;original.ExportChannels=null;}
        }
        RunSampleJob("Generating kit…",token=>{
          var candidates=new List<LibraryItem>();
          foreach(var path in selected){
            var location=locations.FirstOrDefault(l=>String.Equals(l.Path,path,StringComparison.OrdinalIgnoreCase));
            if(location==null){location=LibraryLocation.From(path);location.Recursive=subfolders;sampleIndex.Put(location);}
            sampleIndex.Scan(location,token,null);
            candidates.AddRange(KitStore.Candidates(sampleIndex,new LibraryQuery{Location=location.Id,Category=q.Category},token,chosen));
          }
          if(selected.Length==0)candidates.AddRange(KitStore.Candidates(sampleIndex,q,token,chosen));
          var unique=candidates.GroupBy(a=>a.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToArray();
          if(unique.Length==0)throw new InvalidOperationException("No online PCM WAV candidates match the selection.");
          var first=KitStore.Generate(original,unique,chosen,constrained,pad,normalize,remove,token,rms,layout.Length>0?layout:null);
          for(int i=1;i<count;i++){
            int nextSeed=(chosen+i)&Int32.MaxValue;
            var generated=KitStore.Generate(original,unique,nextSeed,constrained,pad,normalize,remove,token,rms,layout.Length>0?layout:null);
            generated.Name="Generated "+nextSeed;
            var output=Path.Combine(KitStore.Root,"Generated",generated.Name+"-"+Guid.NewGuid().ToString("N")+".json");
            SampleStore.SaveJson(output,generated,false);
          }
          return first;
        },kit=>{
          if(workingKit!=prior)throw new InvalidOperationException("The active kit changed during generation. Run the generator again to apply its result.");
          SaveCurrentKit(kit);padSelected=Math.Min(padSelected,kit.Pads.Count-1);padBank=padSelected/padProfile.BankSize;
          refresh();message.Text="Seed "+kit.Seed+" · "+count+" generated · "+kit.Pads.Count(p=>!String.IsNullOrEmpty(p.SourcePath))+" assigned pads in the current kit.";
        });
      },FieldOf("Candidates",source),FieldOf("Folder paths (; separated)",folderFilter),FieldOf("Folder picker",folders),FieldOf("Scan subfolders",recursive),
         FieldOf("Pad count",size),FieldOf("Random seed",seed),FieldOf("Batch count",batch),FieldOf("Limit to category",category),FieldOf("Prefer drum categories",constraint),
         FieldOf("Custom pattern (Kick,Hat…)",pattern),FieldOf("Match RMS instead",match),FieldOf("Peak-match samples",normal),FieldOf("Trim quiet edges",trim));
    }
    internal const string KitFavoritePrefix="kit|";
    void OpenSavedKit(string path,Action refresh){
      if(!File.Exists(path))throw new FileNotFoundException("The kit is missing or its volume is disconnected.",path);
      Action<SonusKit> loaded=kit=>{
        if(kit==null)throw new InvalidDataException("The file does not contain a Session Deck kit.");
        SaveCurrentKit(kit);padSelected=padBank=0;refresh();
      };
      if(String.Equals(Path.GetExtension(path),".sonuskit",StringComparison.OrdinalIgnoreCase))
        RunSampleJob("Verifying portable kit…",token=>KitStore.ReadPackage(path,token),loaded);
      else loaded(SampleStore.ReadJson<SonusKit>(path));
    }
    void FavoriteKits(Action refresh){
      var paths=prefs.Favorites.Where(key=>key.StartsWith(KitFavoritePrefix,StringComparison.OrdinalIgnoreCase))
        .Select(key=>key.Substring(KitFavoritePrefix.Length)).Where(path=>path.Length>0)
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path=>Path.GetFileName(path)).ToArray();
      var choices=Options(new[]{"Select saved kit…"}.Concat(paths.Select(path=>Path.GetFileName(path)+" · "+Path.GetDirectoryName(path))).ToArray(),0);
      var actions=Options(new[]{"Open favorite","Add a saved kit","Remove favorite"},paths.Length>0?0:1);
      FormFields("Favorite kits",()=>{
        if(actions.SelectedIndex==1){
          var path=ChooseFile("Choose a saved kit","Session Deck kit files|*.sonuskit;*.json",KitStore.Root);
          if(path==null)return;
          string extension=Path.GetExtension(path);
          if(!new[]{".sonuskit",".json"}.Contains(extension,StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a portable kit or a local kit template.");
          string key=KitFavoritePrefix+path;
          if(!Favorite(key))ToggleFavorite(key);
          message.Text="Favorite kit saved.";
          return;
        }
        if(choices.SelectedIndex<=0)throw new InvalidOperationException("Select a favorite kit.");
        string selected=paths[choices.SelectedIndex-1];
        if(actions.SelectedIndex==0)OpenSavedKit(selected,refresh);
        else {ToggleFavorite(KitFavoritePrefix+selected);message.Text="Favorite removed.";}
      },FieldOf("Action",actions),FieldOf("Saved kit",choices));
    }
    void KitFiles(Action refresh){
      var operation=Options(new[]{"Save portable kit","Open portable kit","Save local copy / template","Open local copy / template","Rename current kit","Clear unlocked pads"},0);
      var name=Field(workingKit.Name);
      FormFields("Kit files and templates",()=>{
        int action=operation.SelectedIndex;
        var kit=workingKit.Copy();
        if(action==0||action==2||action==4)kit.Name=SampleStore.ValidName(name.Text.Trim());
        if(action==0){
          var target=OutputPath("Save portable kit","Session Deck kit|*.sonuskit",kit.Name+".sonuskit",prefs.ExportFolder);
          if(target!=null){
            var profile=padProfile;
            RunSampleJob("Packaging original assets and recipes…",token=>{KitStore.WritePackage(kit,profile,sampleIndex,target,token);return target;},saved=>message.Text="Saved "+saved);
          }
        }else if(action==1){
          var path=ChooseFile("Open portable kit","Session Deck kit|*.sonuskit");
          if(path!=null)OpenSavedKit(path,refresh);
        }else if(action==2){
          string path=OutputPath("Save local kit template","Session Deck local kit|*.json",kit.Name+".json",Directory.Exists(KitStore.Root)?KitStore.Root:prefs.ExportFolder);
          if(path!=null)SampleStore.SaveJson(path,kit,false);
        }else if(action==3){
          var path=ChooseFile("Open local kit template","Session Deck local kit|*.json");if(path==null)return;
          OpenSavedKit(path,refresh);
        }else{
          if(action==5){
            if(!Confirm("Clear the current kit's unlocked sample assignments?"))return;
            for(int i=0;i<kit.Pads.Count;i++)if(!kit.Pads[i].Locked)kit.Pads[i]=new PadAssignment();
          }
          SaveCurrentKit(kit);refresh();
        }
      },FieldOf("Action",operation),FieldOf("Kit name",name));
    }
    void ExportKit(){
      var name=Field(workingKit.Name);var sfz=new CheckBox{Checked=true};var midi=new CheckBox{Checked=true};
      var workflow=Options(KitInterchange.Destinations,0);
      FormFields("Export kit for a host",()=>{
        var parent=ChooseFolder("Choose parent folder for a new kit export",prefs.ExportFolder);if(parent==null)return;
        string destination=Path.Combine(parent,SampleStore.ValidName(name.Text.Trim()));
        var kit=workingKit;var mapping=padProfile;bool writeSfz=sfz.Checked,writeMidi=midi.Checked;string host=workflow.Text;
        RunSampleJob("Rendering kit exports…",token=>{
          KitStore.Universal(kit,mapping,sampleIndex,destination,writeSfz,writeMidi,token,host);return destination;
        },saved=>message.Text="Exported "+saved);
      },FieldOf("New kit folder",name),FieldOf("Destination workflow",workflow),FieldOf("Include SFZ mapping",sfz),FieldOf("Include MIDI pattern",midi));
    }
  }
}
