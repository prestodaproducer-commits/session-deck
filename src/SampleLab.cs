// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Sonus {
  internal sealed partial class Launcher {
    SampleRecipe incomingLabRecipe;
    void OpenLab(LibraryItem item){OpenLab(item,null);}
    void OpenLab(LibraryItem item,SampleRecipe recipe){
      if(item==null||item.Missing||item.Format!=".wav"){message.Text="Select an online PCM WAV first.";return;}
      labSelection=item;incomingLabRecipe=recipe?.Copy();Navigate("Sample Lab");
    }
    void SampleLabPage(){
      var item=labSelection;
      if(item==null){
        Heading("Open a sample to start");
        Line("Select a PCM WAV in Library, open an existing edit from Projects or use a new recording.");
        Actions(Do("Library",()=>Navigate("Sound Library")),Do("Record",()=>Navigate("Lab Record")),Do("Projects",()=>Navigate("Lab Projects")));return;
      }
      SourceSample asset=null;SampleHistory history=null;
      SampleDsp.Timeline auditionTimeline=null;
      var padRecipe=incomingLabRecipe;incomingLabRecipe=null;
      EditState state;
      if(!edits.TryGetValue(item.Path,out state))edits[item.Path]=state=new EditState{Path=item.Path};
      string variation=padRecipe==null?state.Variation:"Pad transfer "+Guid.NewGuid().ToString("N").Substring(0,12);
      bool original=state.Original,loop=state.Loop;
      double cursor=state.Cursor,rangeStart=state.First,rangeEnd=state.Last,minimum=state.Minimum,sensitivity=state.Sensitivity,silenceMs=state.Silence,step=state.Step,swing=state.Swing,strength=state.Strength;
      int snap=state.Snap,division=state.Division;
      int? lazyNote=null;
      Midi.Route lazyMidi=null;
      List<double> transients=new List<double>();

      var info=Line(item.Name);
      var wave=new WaveStrip{Height=Px(156),Margin=new Padding(0,0,0,6)};body.Controls.Add(wave);
      var markerMode=Picker("Waveform interaction");
      markerMode.Items.AddRange(new[]{"Seek and drag chop markers","Select range","Seek and drag warp anchors"});markerMode.SelectedIndex=0;
      markerMode.SelectedIndexChanged+=(s,e)=>{wave.SelectRange=markerMode.SelectedIndex==1;wave.WarpMode=markerMode.SelectedIndex==2;};
      if(current=="Lab Warp")markerMode.SelectedIndex=2;
      wave.Vertical=state.Vertical;wave.ZoomStart=state.ZoomA;wave.ZoomEnd=state.ZoomB;
      rememberEdit=()=>{
        if(history==null)return;
        state.Variation=variation;state.Versions[variation]=history;state.Hash=asset.Hash;
        state.Cursor=cursor;state.First=rangeStart;state.Last=rangeEnd;state.ZoomA=wave.ZoomStart;state.ZoomB=wave.ZoomEnd;state.Vertical=wave.Vertical;
        state.Original=original;state.Loop=loop;state.Minimum=minimum;state.Sensitivity=sensitivity;state.Silence=silenceMs;
        state.Step=step;state.Swing=swing;state.Strength=strength;state.Snap=snap;state.Division=division;
      };
      var timer=new Timer{Interval=45};
      Func<bool> ready=()=>{if(history!=null)return true;message.Text="Wait for the source to load.";return false;};
      Action refresh=()=>{
        var r=history.Current;
        var bounds=SampleDsp.ChopBoundaries(r);
        wave.SetMarkers(bounds.Skip(1).Take(bounds.Length-2).ToArray(),r.Anchors.Select(a=>a.Source).ToArray());
        wave.Mark(rangeStart,rangeEnd);wave.Position=cursor;
        info.Text=item.Name+" · "+asset.Wave.Seconds.ToString("0.00")+" s · "+variation+
          " · "+(bounds.Length-1)+" slices in crop · "+r.Anchors.Count+" warp anchors · "+(original?"Original A":"Recipe B");
      };
      Action save=()=>{
        rememberEdit();SaveRecovery();
        sampleIndex.Track(item.Id,"edited");refresh();
      };
      Action<Action<SampleRecipe>> edit=apply=>{
        if(!ready())return;
        var r=history.Current.Copy();apply(r);
        if(!SampleDsp.ChopBoundaries(r).SequenceEqual(SampleDsp.ChopBoundaries(history.Current)))r.Order=null;
        int old=history.Index;history.Commit(r);
        if(old!=history.Index||Core.Json.Serialize(history.Current)==Core.Json.Serialize(r))save();
      };
      Func<double,SampleRecipe,double> grid=(point,r)=>SampleDsp.Grid(point,r.SourceBpm>0?60/r.SourceBpm*step/asset.Wave.Seconds:0,swing);
      Func<double,SampleRecipe,double> snapPoint=(point,r)=>{
        if(snap==1)return SampleDsp.Zero(asset.Wave,point);
        if(snap==2){
          if(transients.Count==0)transients=SampleDsp.Detect(asset.Wave,false,sensitivity,minimum,silenceMs,CancellationToken.None,r.Start,r.End);
          if(transients.Count==0)throw new InvalidOperationException("No transient found. Change sensitivity or snapping.");
          return transients.OrderBy(x=>Math.Abs(x-point)).First();
        }
        return snap==3?grid(point,r):point;
      };
      Action<double> addChop=point=>edit(r=>{
        double x=snapPoint(point,r),gap=minimum/1000/asset.Wave.Seconds;
        if(x<=r.Start||x>=r.End||x-r.Start<gap||r.End-x<gap||r.Chops.Any(y=>Math.Abs(x-y)<gap)||r.Chops.Count>=63)
          throw new InvalidOperationException("The marker is too close to a boundary or the 64-slice limit.");
        r.Chops.Add(x);r.Chops.Sort();
      });
      Func<SampleRecipe,Tuple<double,double>> slice=r=>{
        var points=SampleDsp.ChopBoundaries(r);
        int i=0;while(i+1<points.Length-1&&points[i+1]<=cursor)i++;
        return Tuple.Create(points[i],points[i+1]);
      };
      Action<double,double,bool> audition=(first,last,region)=>{
        if(!ready())return;
        var r=original?new SampleRecipe():history.Current.Copy();
        r.Order=null;r.Start=Math.Max(r.Start,first);r.End=Math.Min(r.End,last);
        if(r.End<=r.Start){message.Text="The selection is outside the crop.";return;}
        RunSampleJob("Rendering audition…",token=>{
          SampleDsp.Timeline timeline;
          var rendered=SampleDsp.Render(asset.Wave,r,token,out timeline);
          return Tuple.Create(rendered,timeline);
        },render=>{
          double start=Math.Min(.999,render.Item2.PlaybackAt(cursor));
          if(region)start=0;
          double a=!region&&r.LoopEnd>r.LoopStart?r.LoopStart:0,b=!region&&r.LoopEnd>r.LoopStart?r.LoopEnd:1;
          SampleAudio.PlayPreview(render.Item1,start,1,loop,a,b,prefs.PreviewVolume/100f);
          auditionTimeline=render.Item2;
          sampleIndex.Track(item.Id,"auditioned");
        });
      };
      Action<double,double> play=(a,b)=>audition(a,b,true);
      wave.Seek=point=>{cursor=point;wave.Position=point;wave.Invalidate();};
      wave.Range=(first,last)=>{rangeStart=first;rangeEnd=last;cursor=first;wave.Position=first;wave.Mark(first,last);};
      wave.MoveMarker=(index,next)=>Safe(()=>edit(r=>{
        if(wave.WarpMode)r.Anchors[index].Source=next;
        else{
          double x=snapPoint(next,r),gap=minimum/1000/asset.Wave.Seconds;
          var bounds=SampleDsp.ChopBoundaries(r);
          if(x-bounds[index]<gap||bounds[index+2]-x<gap)
            throw new InvalidOperationException("Keep chop markers at least the minimum slice length apart.");
          r.Chops[r.Chops.IndexOf(bounds[index+1])]=x;
        }
      }));
      Action lazy=()=>{
        double p;bool paused;
        if(auditionTimeline==null||sampleAudio==null||!sampleAudio.PreviewState(out p,out paused)||paused){message.Text="Start playback before Lazy Chop.";return;}
        addChop(auditionTimeline.SourceAt(p));
      };
      timer.Tick+=(s,e)=>Safe(()=>{
        if(sampleAudio!=null){
          double p;bool paused;
          if(auditionTimeline!=null && sampleAudio.PreviewState(out p,out paused) && !paused){
            cursor=auditionTimeline.SourceAt(p);
            wave.Position=cursor;
            wave.Invalidate();
          }
          string failure=sampleAudio.TakeError();if(failure!=null)message.Text=failure;
        }
        if(lazyMidi!=null) try{
          lazyMidi.Drain(word=>{
            // MIDI also encodes note-off as note-on with zero velocity.
            if((word & 0xf0)==0x90 && (word >> 16 & 127)>0 &&
               (!lazyNote.HasValue || (word >> 8 & 127)==lazyNote.Value))
              lazy();
          });
        }catch(Exception ex){
          lazyMidi.Dispose();
          lazyMidi=null;
          message.Text=ex.Message;
          Core.Log(ex);
        }
      });
      timer.Start();
      Action<double,double> zoom=(first,last)=>{
        if(!ready())return;
        RunSampleJob("Drawing waveform…",token=>asset.Wave.Peaks(first,last,token),peaks=>{wave.ZoomStart=first;wave.ZoomEnd=last;wave.Set(peaks);});
      };
      Actions(Do("Library",()=>Navigate("Sound Library")),Do("Play",()=>audition(0,1,false)),Do("Play selection",()=>play(rangeStart,rangeEnd)),Do("Pause / resume",()=>{
        double p;bool pause;if(sampleAudio!=null&&sampleAudio.PreviewState(out p,out pause))sampleAudio.PausePreview(!pause);
      }),Do("Stop",()=>{if(sampleAudio!=null)sampleAudio.StopPreview();}),Do("Loop on / off",()=>{loop=!loop;message.Text=loop?"Loop on for the next audition.":"Loop off for the next audition.";}),
        Do("A/B original",()=>{if(!ready())return;original=!original;refresh();play(0,1);}),Do("Lazy Chop",lazy),
        Do("Audition slice",()=>{if(!ready())return;var bounds=slice(history.Current);play(bounds.Item1,bounds.Item2);}));
      if(current=="Lab Chop")Actions(Do("Insert chop",()=>addChop(cursor)),Do("Remove / merge chop",()=>edit(r=>{
        var inside=r.Chops.Where(x=>x>r.Start&&x<r.End).OrderBy(x=>Math.Abs(x-cursor)).ToArray();
        if(inside.Length>0)r.Chops.Remove(inside[0]);
      })),Do("Chop modes",()=>{
        if(!ready())return;
        var mode=Options(new[]{"Transient","Silence","Equal division","Beat grid","Hybrid (keep existing)"},0);
        var snapping=Options(new[]{"Off","Zero crossing","Transient","Musical grid"},snap);
        var sens=Number(1,100,(decimal)(sensitivity*100));var min=Number(1,2000,(decimal)minimum);var silence=Number(5,2000,(decimal)silenceMs);
        var count=Number(2,64,division);var gridStep=Options(new[]{"Beat","Half beat","Quarter beat","Triplet (1/3 beat)","Triplet (1/6 beat)"},Array.IndexOf(new[]{1d,.5,.25,1d/3,1d/6},step));
        FormFields("Chop modes",()=>{
          sensitivity=(double)sens.Value/100;minimum=(double)min.Value;silenceMs=(double)silence.Value;division=(int)count.Value;
          step=new[]{1d,.5,.25,1d/3,1d/6}[gridStep.SelectedIndex];snap=snapping.SelectedIndex;
          int choice=mode.SelectedIndex;var r=history.Current.Copy();double phase=step,duration=asset.Wave.Seconds;
          RunSampleJob("Finding chop markers…",token=>{
            if(choice==2)return SampleDsp.EqualCuts(r,division,duration,minimum);
            if(choice==3){
              if(r.SourceBpm<=0)throw new InvalidOperationException("Set source BPM in Warp settings first.");
              var stepSize=60/r.SourceBpm*phase/duration;
              var firstBeat=(long)Math.Floor(r.Start/stepSize);
              return Enumerable.Range(0,65).Select(i=>firstBeat+i).Select(i=>(i+((i&1)==1?swing:0))*stepSize)
                .Where(x=>x>r.Start&&x<r.End).Take(63).ToList();
            }
            return SampleDsp.Detect(asset.Wave,choice==1,choice==1?Math.Pow(10,-sensitivity*60/20):sensitivity,minimum,silenceMs,token,r.Start,r.End);
          },marks=>{
            transients=choice==0||choice==4?marks:new List<double>();
            edit(recipe=>{
              var next=recipe.Chops.Where(x=>choice==4||x<=recipe.Start||x>=recipe.End).ToList();
              double gap=minimum/1000/duration;
              foreach(double raw in marks){
                double x=choice==2?raw:snapPoint(raw,recipe);
                if(x>recipe.Start&&x<recipe.End&&x-recipe.Start+1e-12>=gap&&recipe.End-x+1e-12>=gap&&!next.Any(p=>Math.Abs(p-x)+1e-12<gap)&&next.Count<63)next.Add(x);
              }
              if(choice==2&&next.Count(p=>p>recipe.Start&&p<recipe.End)!=division-1)throw new InvalidOperationException("Not enough free markers for that division.");
              next.Sort();recipe.Chops=next;
            });
          });
        },FieldOf("Method",mode),FieldOf("Snap",snapping),FieldOf("Sensitivity %",sens),FieldOf("Minimum slice ms",min),FieldOf("Minimum silence ms",silence),FieldOf("Division count",count),FieldOf("Beat subdivision",gridStep));
      }),Do("Lazy Chop MIDI",()=>{
        var names=Midi.Inputs();var ports=Options(new[]{"Off"}.Concat(names).ToArray(),0);var note=Number(-1,127,lazyNote??-1);
        FormFields("Lazy Chop MIDI",()=>{
          if(lazyMidi!=null){lazyMidi.Dispose();lazyMidi=null;}
          lazyNote=note.Value<0?(int?)null:(int)note.Value;
          if(ports.SelectedIndex>0)lazyMidi=new Midi.Route(names[ports.SelectedIndex-1],null,0);
        },FieldOf("MIDI input",ports),FieldOf("Note (-1 for any)",note));
      }));
      Actions(Do("Zoom in",()=>{double width=Math.Max(.015,(wave.ZoomEnd-wave.ZoomStart)/2),start=Math.Max(0,Math.Min(1-width,cursor-width/2));zoom(start,start+width);}),
        Do("Full waveform",()=>zoom(0,1)),Do("Pan left",()=>MoveWave(zoom,wave,-1)),Do("Pan right",()=>MoveWave(zoom,wave,1)));
      if(current=="Lab Warp")Actions(Do("Insert warp anchor",()=>edit(r=>{
        if(cursor<=0||cursor>=1)throw new InvalidOperationException("Place the cursor inside the sample.");
        var anchors=new List<WarpAnchor>{new WarpAnchor()};anchors.AddRange(r.Anchors);anchors.Add(new WarpAnchor{Source=1,Target=1});
        r.Anchors.Add(new WarpAnchor{Source=cursor,Target=SampleDsp.Map(anchors,cursor,false)});r.Anchors.Sort((a,b)=>a.Source.CompareTo(b.Source));
      })),Do("Move warp target",()=>{
        if(!ready()||history.Current.Anchors.Count==0)return;
        var chosen=history.Current.Anchors.OrderBy(a=>Math.Abs(a.Source-cursor)).First();
        int anchor=history.Current.Anchors.IndexOf(chosen);
        var target=Number(.01m,99.99m,(decimal)(chosen.Target*100),2);
        FormFields("Warp anchor destination",()=>edit(r=>r.Anchors[anchor].Target=(double)target.Value/100),FieldOf("Destination %",target));
      }),Do("Remove warp anchor",()=>edit(r=>{if(r.Anchors.Count>0)r.Anchors.Remove(r.Anchors.OrderBy(a=>Math.Abs(a.Source-cursor)).First());})),
        Do("Warp settings",()=>{
          if(!ready())return;
          var r=history.Current;var from=Number(0,400,(decimal)r.SourceBpm,1);var to=Number(0,400,(decimal)r.TargetBpm,1);
          var pitch=Number(-24,24,(decimal)r.Pitch,2);pitch.Increment=.01m;var method=Options(new[]{"Granular (preserve pitch)","Traditional repitch"},r.Repitch?1:0);
          var quantize=Number(0,100,(decimal)(strength*100));var shuffle=Number(0,48,(decimal)(swing*100));
          FormFields("Warp settings",()=>{
            strength=(double)quantize.Value/100;swing=(double)shuffle.Value/100;
            edit(p=>{p.SourceBpm=(double)from.Value;p.TargetBpm=(double)to.Value;p.Pitch=(double)pitch.Value;p.Repitch=method.SelectedIndex==1;});
          },FieldOf("Source BPM (0 off)",from),FieldOf("Target BPM (0 off)",to),FieldOf("Pitch semitones",pitch),
            FieldOf("Algorithm",method),FieldOf("Quantization strength %",quantize),FieldOf("Swing %",shuffle));
        }),Do("Estimate source BPM",()=>{
          if(!ready())return;
          RunSampleJob("Estimating source tempo…",token=>SampleDsp.EstimateBpm(asset.Wave,token),bpm=>{
            if(bpm==0){message.Text="No reliable repeating pulse found.";return;}
            edit(r=>r.SourceBpm=bpm);message.Text=bpm+" BPM estimated. Confirm or correct it in Warp settings.";
          });
        }),Do("Half / double BPM",()=>{
          var mode=Options(new[]{"Half time","Double time"},0);
          FormFields("Correct source tempo",()=>edit(r=>r.SourceBpm*=mode.SelectedIndex==0?.5:2),FieldOf("Correction",mode));
        }),Do("Quantize warp targets",()=>edit(r=>{
          if(r.SourceBpm<=0)throw new InvalidOperationException("Set source BPM first.");
          foreach(var anchor in r.Anchors)anchor.Target+=(grid(anchor.Target,r)-anchor.Target)*strength;
        })));
      if(current=="Lab Warp")Actions(Do("Sync crop to beats",()=>{
        if(!ready())return;
        var beats=Number(1,256,4);var tempo=Number(20,400,(decimal)(history.Current.TargetBpm>0?history.Current.TargetBpm:120),2);
        FormFields("Fit crop to tempo",()=>edit(r=>{
          double seconds=SampleDsp.Render(asset.Wave,new SampleRecipe{Start=r.Start,End=r.End,Silence=r.Silence,Anchors=r.Anchors},CancellationToken.None).Seconds;
          r.SourceBpm=60*(double)beats.Value/seconds;r.TargetBpm=(double)tempo.Value;
          r.LoopStart=0;r.LoopEnd=1;r.Repitch=false;loop=true;
        }),FieldOf("Beats in crop",beats),FieldOf("Target BPM",tempo));
      }),Do("Save warp",()=>{
        if(!ready())return;
        var r=history.Current;
        var path=OutputPath("Save warp","Lab warp|*.labwarp","Timing.labwarp",prefs.ExportFolder);
        if(path!=null)SampleStore.SaveJson(path,new WarpSettings{From=r.SourceBpm,To=r.TargetBpm,Pitch=r.Pitch,Repitch=r.Repitch,Anchors=r.Anchors,Strength=strength,Swing=swing,Step=step},false);
      }),Do("Load warp",()=>{
        if(!ready())return;
        var path=ChooseFile("Load warp","Lab warp|*.labwarp");if(path==null)return;
        var warp=SampleStore.ReadJson<WarpSettings>(path);edit(warp.Apply);
        strength=warp.Strength;swing=warp.Swing;step=warp.Step;save();
      }));
      Actions(Do("Height +",()=>{wave.Vertical=Math.Min(16,wave.Vertical*2);wave.Invalidate();}),Do("Height −",()=>{wave.Vertical=Math.Max(.25,wave.Vertical/2);wave.Invalidate();}),Do("Estimate key",()=>SuggestKey(asset,item)));
      Actions(Do("Crop to selection",()=>edit(r=>{r.Start=rangeStart;r.End=rangeEnd;})),Do("Set loop from selection",()=>edit(r=>{
        if(rangeStart<r.Start||rangeEnd>r.End)throw new InvalidOperationException("Select a loop inside the crop.");
        SampleDsp.SetLoop(asset.Wave,r,rangeStart,rangeEnd);
      })),Do("Process audio",()=>{
        if(!ready())return;
        var r=history.Current;var gain=Number(-60,24,(decimal)r.Gain,1);var fi=Number(0,100,(decimal)(r.FadeIn*100));var fo=Number(0,100,(decimal)(r.FadeOut*100));
        var silence=Number(0,100,(decimal)(r.Silence*100),2);var reverse=new CheckBox{Checked=r.Reverse};var normalize=new CheckBox{Checked=r.Normalize};
        var channels=Options(new[]{"Keep source channels","Mono","Stereo"},r.Channels);
        var rates=new[]{0,22050,32000,44100,48000,88200,96000,192000};
        var rate=Options(rates.Select(x=>x==0?"Source rate":x+" Hz").ToArray(),Array.IndexOf(rates,r.OutputRate));
        var tuning=Number(-24,24,(decimal)r.Pitch,2);tuning.Increment=.01m;
        FormFields("Process audio",()=>edit(p=>{
          p.Gain=(double)gain.Value;p.FadeIn=(double)fi.Value/100;p.FadeOut=(double)fo.Value/100;p.Silence=(double)silence.Value/100;
          p.Pitch=(double)tuning.Value;p.OutputRate=rates[rate.SelectedIndex];p.Reverse=reverse.Checked;p.Normalize=normalize.Checked;p.Channels=channels.SelectedIndex;
        }),FieldOf("Gain dB",gain),FieldOf("Fade-in %",fi),FieldOf("Fade-out %",fo),FieldOf("Trim silence below %",silence),
          FieldOf("Reverse",reverse),FieldOf("Peak normalize",normalize),FieldOf("Channels",channels),FieldOf("Output rate",rate),FieldOf("Semitones",tuning));
      }),Do("Undo",()=>{if(ready()&&history.Index>0){history.Index--;save();}}),Do("Redo",()=>{if(ready()&&history.Index+1<history.Revisions.Count){history.Index++;save();}}),
        Do("Reset recipe",()=>{if(ready()&&Confirm("Reset the current recipe? Undo will retain the previous revision.")){history.Commit(new SampleRecipe());save();}}),
        Do("Variations / presets",()=>{
          if(!ready())return;
          var name=Field(variation);var action=Options(new[]{"Open variation","Save variation as","Export recipe preset","Apply recipe preset"},0);
          FormFields("Variations and presets",()=>{
            if(action.SelectedIndex<2){
              string next=SampleStore.ValidName(name.Text.Trim());rememberEdit();
              if(action.SelectedIndex==1){
                if(state.Versions.ContainsKey(next))throw new IOException("Choose a new variation name.");
                history=Core.Json.Deserialize<SampleHistory>(Core.Json.Serialize(history));
              }else if(!state.Versions.ContainsKey(next))throw new FileNotFoundException("That variation has not been saved.");
              else history=state.Versions[next];
              variation=next;save();
            }else if(action.SelectedIndex==2){
              string path=OutputPath("Export recipe preset","Session Deck edit recipe|*.sonusrecipe",variation+".sonusrecipe",prefs.ExportFolder);
              if(path!=null)SampleStore.SaveJson(path,history.Current,false);
            }else{
              string path=ChooseFile("Apply recipe preset","Session Deck edit recipe|*.sonusrecipe");
              if(path!=null){history.Commit(SampleStore.ReadJson<SampleRecipe>(path));save();}
            }
          },FieldOf("Action",action),FieldOf("Variation name",name));
        }));
      Action<bool> export=single=>{
        if(!ready())return;
        var r=history.Current.Copy();if(single){var limits=slice(r);r=SliceExport.ForRange(r,limits.Item1,limits.Item2);}
        string path=OutputPath("Save processed copy","PCM WAV|*.wav",Path.GetFileNameWithoutExtension(item.Name)+(single?"-slice":"-edit")+".wav",prefs.ExportFolder);
        if(path==null)return;
        RunSampleJob("Exporting a new WAV…",token=>{
          SampleStore.Export(path,SampleDsp.Render(asset.Wave,r,token),r,token);
          sampleIndex.Reference(path,token);sampleIndex.Track(item.Id,"exported");return path;
        },saved=>message.Text="Saved "+saved);
      };
      if(current=="Lab Chop"){
        Actions(Do("Arrange slices",()=>{
          if(!ready())return;
          var r=history.Current;
          var order=(r.Order??Enumerable.Range(0,SampleDsp.ChopBoundaries(r).Length-1).ToArray()).ToList();
          var source=Options(order.Select((n,i)=>(i+1)+" · slice "+(n+1)).ToArray(),0);
          var action=Options(new[]{"Move","Duplicate","Remove from sequence","Reset order","Audition"},0);
          var to=Number(1,64,order.Count);
          FormFields("Slice order for pads and batch WAVs",()=>{
            int i=source.SelectedIndex,number=order[i];
            if(action.SelectedIndex==4){var pair=SliceExport.Sequence(r)[i];play(pair.Item1,pair.Item2);return;}
            if(action.SelectedIndex==3){edit(p=>p.Order=null);return;}
            if(action.SelectedIndex!=1)order.RemoveAt(i);
            if(action.SelectedIndex!=2)order.Insert(Math.Min(order.Count,(int)to.Value-1),number);
            edit(p=>p.Order=order.ToArray());
          },FieldOf("Source slot",source),FieldOf("Action",action),FieldOf("Destination slot",to));
        }),Do("Queue slices",()=>{
          if(!ready())return;
          var r=history.Current.Copy();
          var dir=Path.Combine(SampleStore.Root,"Batches",Guid.NewGuid().ToString("N"));
          RunSampleJob("Preparing slice WAVs…",token=>{
            Directory.CreateDirectory(Path.GetDirectoryName(dir));SliceExport.Write(asset,r,dir,token);
            return Directory.GetFiles(dir,"*.wav").OrderBy(x=>x).ToArray();
          },paths=>{QueueTransfer(paths);Navigate("Sample Transfer");});
        }));
        Line("Arrange slices sets the order for pads and batch WAVs. Editing the boundaries restores source order.");
      }
      Actions(Do("Export all slices",()=>{
        if(!ready())return;
        var parent=ChooseFolder("Choose where to create the slice folder",prefs.ExportFolder);
        if(parent==null)return;
        var name=Ask("Batch slice export","Name for the new folder","Session Deck slices");
        if(name==null)return;
        var destination=Path.Combine(parent,SampleStore.ValidName(name));
        var source=asset;var recipe=history.Current.Copy();
        var progress=new Progress<string>(status=>{if(!IsDisposed&&InLab(current)&&activeSampleJob!=null)message.Text=status;});
        RunSampleJob("Exporting slices…",token=>SliceExport.Write(source,recipe,destination,token,
          (count,total)=>((IProgress<string>)progress).Report("Rendered "+count+" of "+total+" slices…")),
          count=>message.Text="Saved "+count+" slices to "+destination);
      }));
      Actions(Do("Save As WAV",()=>export(false)),Do("Export current slice",()=>export(true)),Do("Send processed copy",()=>{
        if(!ready())return;
        var r=history.Current.Copy();
        RunSampleJob("Caching processed WAV…",token=>SampleStore.RenderCopy(asset,r,token),path=>{QueueTransfer(new[]{path});Navigate("Sample Transfer");});
      }),Do("Assign current slice",()=>{if(ready()){var r=history.Current;var limits=slice(r);AssignLab(item,r,new[]{limits});}}),
        Do("Assign all slices",()=>{if(ready()){
          var r=history.Current;
          AssignLab(item,r,SliceExport.Sequence(r));
        }}),Do("Cancel operation",()=>{if(activeSampleJob!=null)activeSampleJob.Cancel();}));
      wave.Disposed+=(s,e)=>{timer.Dispose();if(lazyMidi!=null)lazyMidi.Dispose();};
      Actions(Do("Send slice to kit velocity layer",()=>{
        if(!ready())return;
        EnsureSampler();
        var recipe=history.Current;var limits=slice(recipe);
        var sample=KitStore.Assign(item,SliceExport.ForRange(recipe,limits.Item1,limits.Item2));
        sample.SourceHash=asset.Hash;
        var pad=Number(1,workingKit.Pads.Count,padSelected+1);
        FormFields("Send slice to Kit Generator",()=>{
          int slot=(int)pad.Value-1;
          EditVelocityLayers(slot,()=>{padSelected=slot;Navigate("Kit Generator");},sample);
        },FieldOf("Destination pad",pad));
      }),Do("Send all slices to velocity layers",()=>{
        if(!ready())return;
        EnsureSampler();
        var recipe=history.Current;
        var samples=SliceExport.Sequence(recipe).Select(pair=>{
          double first=pair.Item1,last=pair.Item2;
          var assignment=KitStore.Assign(item,SliceExport.ForRange(recipe,first,last));
          assignment.SourceHash=asset.Hash;
          return assignment;
        }).ToArray();
        int available=workingKit.Pads.Count-samples.Length+1;
        if(available<1)throw new InvalidOperationException("Choose a kit with at least "+samples.Length+" pads first.");
        var pad=Number(1,available,Math.Min(available,padSelected+1));
        var low=Number(1,127,1);var high=Number(1,127,127);
        FormFields("Add "+samples.Length+" slices to consecutive pads",()=>{
          int first=(int)pad.Value-1;
          var kit=workingKit.AddLayerRange(first,samples,(int)low.Value,(int)high.Value);
          SaveCurrentKit(kit);padSelected=first;Navigate("Kit Generator");
        },FieldOf("First destination pad",pad),FieldOf("Lowest velocity",low),FieldOf("Highest velocity",high));
      }));
      RunSampleJob("Loading source and edit history…",token=>{
        var source=SourceSample.Open(item.Path,token);string dir=Path.Combine(SampleStore.Root,"Edits",source.Hash);
        sampleIndex.Analyze(item,source,false,token);
        if(!String.IsNullOrEmpty(state.Hash)&&state.Hash!=source.Hash)throw new IOException("Source changed. Relink the original bytes in Projects.");
        SampleHistory initial;
        if(!state.Versions.TryGetValue(variation,out initial))initial=SampleHistory.Load(Path.Combine(dir,variation+".json"),source.Hash);
        if(padRecipe!=null)initial.Commit(padRecipe);
        return Tuple.Create(source,dir,initial,source.Wave.Peaks(state.ZoomA,state.ZoomB,token));
      },data=>{asset=data.Item1;item.Hash=asset.Hash;history=data.Item3;wave.Set(data.Item4);refresh();rememberEdit();});
    }
    static void MoveWave(Action<double,double> zoom,WaveStrip strip,int direction){
      double width=strip.ZoomEnd-strip.ZoomStart,start=Math.Max(0,Math.Min(1-width,strip.ZoomStart+width*direction*.8));
      zoom(start,start+width);
    }
  }
}
