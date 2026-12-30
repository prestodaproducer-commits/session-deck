// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Sonus {
  internal sealed partial class Launcher {
    readonly PreviewWaveCache libraryPreviewCache=new PreviewWaveCache();
    const string AudioFilter="Audio files|*.wav;*.aif;*.aiff;*.flac;*.mp3;*.ogg;*.m4a|All files|*.*";
    readonly LibraryIndex sampleIndex=LibraryIndex.Default();
    readonly HashSet<string> markedSamples=new HashSet<string>();
    LibraryItem librarySelection,labSelection;
    LibraryQuery kitQuery;
    List<string> pendingLocations=new List<string>();
    DateTime lastIndex=DateTime.MinValue;
    int libraryTop,libraryPageY;
    void LibraryPage(){
      Action refreshIndex=()=>{};
      Actions(Do("Library locations",LibraryLocations),Do("Import files",()=>ImportAudio()),Do("Refresh index",()=>refreshIndex()),
        Do(showFolders?"Hide folders":"Browse folders",()=>{showFolders=!showFolders;Navigate(current);if(showFolders)body.ScrollBy(Px(255)+body.AutoScrollPosition.Y);}),Do("Sample Editor",()=>OpenLab(librarySelection)),Do("Kit Generator",()=>{
          kitQuery=prefs.LibraryView.Copy();Navigate("Kit Generator");
        }),Do("Sampler",()=>Navigate("Sampler")),Do("Transfer",()=>Navigate("Sample Transfer")));
      var query=Search("Search indexed samples");
      var scope=Picker("Locations, collections and shortcuts");
      var sort=Picker("Sample sort");sort.Items.AddRange(SortLabels);sort.SelectedIndex=Math.Max(0,Math.Min(SortLabels.Length-1,prefs.LibraryView.Sort));
      var result=new SampleResults(sampleIndex,markedSamples,Px(48),Px(52));
      SampleResults folders=null;
      if(showFolders){
        folders=new SampleResults(null,new HashSet<string>(),Px(48),Px(52)){AccessibleName="Indexed folders"};
        body.Controls.Add(folders);
      }
      body.Controls.Add(result);
      var count=Line("");
      // A changing AutoSize label reflows the entire page twice on every scroll.
      // Use the results column width. Keep wrapping available on narrow pages.
      count.AutoSize=false;
      Action sizeRange=()=>{
        if(count.IsDisposed||result.IsDisposed||result.Width<=0)return;
        int width=result.Width;
        var extent=TextRenderer.MeasureText(count.Text,count.Font,new Size(width,int.MaxValue),
          TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl);
        var size=new Size(width,Math.Max(count.Font.Height,extent.Height));
        if(count.Size!=size)count.Size=size;
      };
      result.SizeChanged+=(s,e)=>sizeRange();
      count.FontChanged+=(s,e)=>sizeRange();
      sizeRange();
      var wave=new WaveStrip{Height=Px(74),Margin=new Padding(0,0,0,5)};body.Controls.Add(wave);
      var info=Line("");
      var timer=new Timer{Interval=220};
      var playback=new Timer{Interval=65};
      var incremental=new Timer{Interval=1500};
      var updates=new LibraryUpdates();
      var choices=new List<LibraryQuery>();
      int revision=0;
      bool reset=false;
      result.Error=text=>message.Text=text;
      result.Changed=()=>{
        libraryTop=result.TopRow;
        string range=(result.Total==0?"0 samples":String.Format("{0}–{1} of {2} samples",libraryTop+1,result.LastRow,result.Total))+
          (markedSamples.Count>0?" · "+markedSamples.Count+" marked":"");
        if(count.Text!=range){count.Text=range;sizeRange();}
      };
      CancellationTokenSource searchJob=null,selectionJob=null;
      SourceSample loaded=null;
      double position=0;
      bool playing=false;
      bool configuring=true;
      Action reloadResults=null;
      Action clearSelection=()=>{
        var previous=selectionJob;selectionJob=null;
        if(previous!=null)previous.Cancel();
        if(sampleAudio!=null)sampleAudio.StopPreview();
        librarySelection=null;loaded=null;position=0;playing=false;
        wave.Position=0;wave.ZoomStart=0;wave.ZoomEnd=1;wave.Set(null);info.Text="";
      };
      Action<LibraryItem> play=item=>{
        if(item==null||loaded==null||loaded.Path!=item.Path){message.Text="Wait for a readable PCM WAV to load.";return;}
        SampleAudio.PlayPreview(loaded.Wave,position>=0.999?0:position,1,prefs.PreviewLoop,0,1,prefs.PreviewVolume/100f);
        playing=true;
        sampleIndex.Track(item.Id,"auditioned");
      };
      Action schedule=()=>{
        if(configuring)return;
        reset=true;libraryTop=0;revision++;
        if(searchJob!=null)searchJob.Cancel();
        timer.Stop();timer.Start();
      };
      var folderLabel=Line("");
      Action updateFolder=()=>folderLabel.Text=String.IsNullOrEmpty(prefs.LibraryView.Folder)?"":"Folder · "+prefs.LibraryView.Folder;
      updateFolder();
      if(folders!=null){
        folders.Error=result.Error;folders.Changed=()=>folderTop=folders.TopRow;
        folders.Chosen=f=>{prefs.LibraryView.Folder=f.Path;updateFolder();schedule();};
      }
      Action showScopes=()=>{
        configuring=true;
        choices.Clear();scope.Items.Clear();
        Action<string,LibraryQuery> add=(label,value)=>{scope.Items.Add(label);choices.Add(value);};
        add("All locations",new LibraryQuery());
        add("Favorites",new LibraryQuery{Favorites=true});add("Pinned folders",new LibraryQuery{Pinned=true});
        add("Missing files",new LibraryQuery{Missing=true});add("Known duplicates",new LibraryQuery{Duplicates=true});
        add("Recently added",new LibraryQuery{AddedDays=14,Sort=2});add("Recently used",new LibraryQuery{UsedDays=14,Sort=3});
        foreach(var location in sampleIndex.Locations().Where(x=>x.Enabled))add((location.Pinned?"★ ":"")+location.Path,new LibraryQuery{Location=location.Id});
        foreach(var name in sampleIndex.Collections())add("Collection · "+name,new LibraryQuery{Collection=name});
        foreach(var saved in sampleIndex.Smart())add("Smart collection · "+saved.Key,saved.Value);
        var view=prefs.LibraryView;
        if(view.Locations?.Length>0)add("Session folders",new LibraryQuery{Locations=view.Locations});
        if(!String.IsNullOrEmpty(view.ContentHash))add("Known copies of selection",new LibraryQuery{ContentHash=view.ContentHash});
        int idx=choices.FindIndex(choice=>
          choice.Location==view.Location && choice.ContentHash==view.ContentHash &&
          (choice.Locations??new string[0]).SequenceEqual(view.Locations??new string[0]) &&
          choice.Favorites==view.Favorites && choice.Missing==view.Missing &&
          choice.Duplicates==view.Duplicates && choice.Pinned==view.Pinned &&
          choice.AddedDays==view.AddedDays && choice.UsedDays==view.UsedDays &&
          choice.Collection==view.Collection && choice.Text==view.Text);
        scope.SelectedIndex=Math.Max(0,idx);
        query.Text=view.Text??"";sort.SelectedIndex=Math.Max(0,Math.Min(sort.Items.Count-1,view.Sort));
        configuring=false;
      };
      Action<LibraryItem,bool> select=async (item,audition)=>{
        if(result.IsDisposed)return;
        clearSelection();
        librarySelection=item;
        info.Text=item==null?"":item.Detail+" · "+item.Size.ToString("N0")+" bytes";
        if(item==null||item.Missing||item.Format!=".wav"||pageJobs==null)return;
        var job=CancellationTokenSource.CreateLinkedTokenSource(pageJobs.Token);selectionJob=job;
        try{
          var pair=await SampleJobs.Process(token=>{
            var preview=libraryPreviewCache.Read(item.Path,token);
            if(item.Duration<=0||!String.Equals(item.Hash,preview.Item1.Hash,StringComparison.Ordinal))
              sampleIndex.Analyze(item,preview.Item1,false,token);
            return preview;
          },job.Token);
          if(result.IsDisposed||selectionJob!=job||job.IsCancellationRequested)return;
          loaded=pair.Item1;item.Duration=loaded.Wave.Seconds;item.Rate=loaded.Wave.Rate;item.Bits=loaded.Wave.Bits;item.Channels=loaded.Wave.Channels;item.Hash=loaded.Hash;
          info.Text=item.Detail+" · "+loaded.Size.ToString("N0")+" bytes";wave.Set(pair.Item2);
          if(audition&&prefs.AutoPreview)play(item);
        }catch(OperationCanceledException){}
        catch(Exception error){if(!result.IsDisposed&&selectionJob==job)info.Text=error.Message;}
        finally{if(selectionJob==job)selectionJob=null;job.Dispose();}
      };
      result.Chosen=item=>select(item,true);
      reloadResults=async ()=>{
        if(result.IsDisposed||pageJobs==null)return;
        int run=++revision;
        if(searchJob!=null)searchJob.Cancel();
        var job=CancellationTokenSource.CreateLinkedTokenSource(pageJobs.Token);
        searchJob=job;var search=prefs.LibraryView.Copy();
        try{
          var paths=folders==null?null:await System.Threading.Tasks.Task.Run(()=>sampleIndex.Folders(),job.Token);
          var ids=await System.Threading.Tasks.Task.Run(()=>sampleIndex.MatchIds(search),job.Token);
          if(result.IsDisposed||run!=revision||job.IsCancellationRequested)return;
          if(folders!=null)folders.Bind(paths,folderTop,prefs.LibraryView.Folder);
          string keep=librarySelection==null?null:librarySelection.Id;
          if(keep!=null&&Array.IndexOf(ids,keep)<0){clearSelection();keep=null;}
          result.Bind(ids,reset?0:libraryTop,keep);reset=false;
          if(keep!=null&&loaded==null&&selectionJob==null)select(librarySelection,false);
        }catch(OperationCanceledException){}
        catch(Exception error){Core.Log(error);if(!result.IsDisposed&&run==revision)message.Text=error.Message;}
        finally{if(searchJob==job)searchJob=null;job.Dispose();}
      };
      scope.SelectedIndexChanged+=(s,e)=>Safe(()=>{
        if(configuring||scope.SelectedIndex<0)return;
        prefs.LibraryView=choices[scope.SelectedIndex].Copy();updateFolder();
        configuring=true;query.Text=prefs.LibraryView.Text??"";sort.SelectedIndex=Math.Max(0,Math.Min(sort.Items.Count-1,prefs.LibraryView.Sort));configuring=false;schedule();
      });
      sort.SelectedIndexChanged+=(s,e)=>{if(!configuring){prefs.LibraryView.Sort=sort.SelectedIndex;schedule();}};
      query.TextChanged+=(s,e)=>{if(!configuring){prefs.LibraryView.Text=query.Text;schedule();}};
      timer.Tick+=(s,e)=>Safe(()=>{timer.Stop();Core.Save(prefs);reloadResults();});
      var menu=new SessionMenu{BackColor=Surface,ForeColor=Ink,Font=Theme.Body};
      Action<string,Action> itemMenu=(label,action)=>menu.Items.Add(label,null,(s,e)=>Safe(action));
      itemMenu("Open in Sample Editor",()=>OpenLab(librarySelection));
      itemMenu("Toggle favorite",()=>{
        var item=librarySelection;if(item==null)return;item.Favorite=!item.Favorite;sampleIndex.Annotate(item);reloadResults();
      });
      Action mark=()=>{var item=librarySelection;if(item==null)return;if(!markedSamples.Add(item.Id))markedSamples.Remove(item.Id);reloadResults();};
      itemMenu("Mark / unmark sample",mark);
      itemMenu("Edit metadata",()=>EditMetadata(librarySelection,reloadResults));
      itemMenu("Reveal in Explorer",()=>RevealSample(librarySelection));
      itemMenu("Copy path",()=>{if(librarySelection!=null)Clipboard.SetText(librarySelection.Path);});
      itemMenu("Open with Windows",()=>{if(librarySelection!=null&&!librarySelection.Missing)Core.Open(librarySelection.Path);});
      itemMenu("Rename / move / relink",()=>ManageSamplePath(librarySelection,reloadResults));
      itemMenu("Send selected samples",()=>SendSelection(librarySelection));
      menu.Opening+=(s,e)=>e.Cancel=librarySelection==null;
      result.ContextMenuStrip=menu;
      wave.Seek=next=>{
        position=next;wave.Position=next;wave.Invalidate();double ignored;bool paused;
        if(sampleAudio!=null&&sampleAudio.PreviewState(out ignored,out paused)&&!paused)play(librarySelection);
      };
      playback.Tick+=(s,e)=>{
        if(sampleAudio==null)return;
        double next;bool paused;
        if(sampleAudio.PreviewState(out next,out paused)){position=next;wave.Position=next;wave.Invalidate();}
        else if(playing){playing=false;position=0;wave.Position=0;wave.Invalidate();}
        string error=sampleAudio.TakeError();if(error!=null)message.Text=error;
      };
      playback.Start();
      Actions(Do("Play",()=>play(librarySelection)),Do("Pause / resume",()=>{
        double ignored;bool paused;if(sampleAudio!=null&&sampleAudio.PreviewState(out ignored,out paused))sampleAudio.PausePreview(!paused);
      }),Do("Stop",()=>{
        if(sampleAudio!=null)sampleAudio.StopPreview();playing=false;position=0;wave.Position=0;wave.Invalidate();
      }),Do("Preview settings",()=>PreviewSettings()),Do("Zoom waveform",()=>{
        if(loaded==null)return;
        bool full=wave.ZoomEnd-wave.ZoomStart>0.9;
        wave.ZoomStart=full?Math.Max(0,Math.Min(.75,position-.125)):0;
        wave.ZoomEnd=full?wave.ZoomStart+.25:1;
        var source=loaded;double first=wave.ZoomStart,last=wave.ZoomEnd;
        RunSampleJob("Rendering waveform…",token=>source.Wave.Peaks(first,last,token),peaks=>{if(loaded==source)wave.Set(peaks);});
      }));
      Actions(Do("Clear folder",()=>{prefs.LibraryView.Folder=null;updateFolder();schedule();}),Do("Filters",()=>EditLibraryFilter(schedule)),Do("Save smart collection",()=>{
          var name=Field("");FormFields("Save smart collection",()=>{sampleIndex.SaveSmart(name.Text,prefs.LibraryView.Copy());showScopes();},FieldOf("Name",name));
        }),Do("Mark / unmark",mark),Do("Clear marked",()=>{markedSamples.Clear();reloadResults();}),
        Do("Send To",()=>SendSelection(librarySelection)),Do("Assign to pads",()=>AssignLibrarySelection(librarySelection)),Do("Cancel operation",()=>{if(activeSampleJob!=null)activeSampleJob.Cancel();}));
      Actions(Do("Identify duplicates",()=>IdentifyDuplicates(prefs.LibraryView.Copy(),reloadResults)),
        Do("Estimate key",()=>SuggestKey(loaded,librarySelection)),Do("Estimate BPM",()=>{
          var asset=loaded;var item=librarySelection;if(asset==null||item==null)return;
          RunSampleJob("Estimating BPM…",token=>{sampleIndex.Analyze(item,asset,true,token);return true;},done=>reloadResults());
        }),Do("Copy marked to folder",()=>{
          var items=SelectedLibraryItems(librarySelection);if(items.Length==0)return;
          var folder=ChooseFolder("Copy original samples to",prefs.ExportFolder);if(folder==null)return;
          RunSampleJob("Copying originals…",token=>CopyBatch(items.Select(i=>i.Path),folder,token),total=>message.Text=total+" copied.");
        }),Do("Presets and sessions",OpenPresetLibrary));
      ShowContentStorage();
      Actions(Do("Storage preferences",ContentStoragePreferences),Do("Copy or resume library",CopyIndexedLibrary),Do("Same audio",()=>{
        if(loaded==null)return;
        prefs.LibraryView=new LibraryQuery{ContentHash=loaded.Hash,Sort=sort.SelectedIndex};Core.Save(prefs);showScopes();updateFolder();schedule();
      }));
      result.Disposed+=(s,e)=>{if(timer.Enabled)Safe(()=>Core.Save(prefs));timer.Dispose();playback.Dispose();incremental.Dispose();updates.Dispose();menu.Dispose();if(searchJob!=null)searchJob.Cancel();if(selectionJob!=null)selectionJob.Cancel();};
      refreshIndex=()=>StartIndex(true,()=>{showScopes();reloadResults();});
      updates.Watch(sampleIndex.Locations());
      incremental.Tick+=(s,e)=>{
        if(activeSampleJob!=null)return;
        if(updates.Ready||(DateTime.UtcNow-lastIndex).TotalMinutes>=2)
          StartIndex(false,()=>{updates.Watch(sampleIndex.Locations());reloadResults();},updates);
      };incremental.Start();
      try{showScopes();reloadResults();StartIndex(false,()=>{showScopes();reloadResults();});}
      catch(Exception error){Core.Log(error);message.Text=error.Message;}
    }
    LibraryItem[] SelectedLibraryItems(LibraryItem currentItem){
      return markedSamples.Count==0?(currentItem==null?new LibraryItem[0]:new[]{currentItem}):
        markedSamples.Select(sampleIndex.Find).Where(i=>i!=null).ToArray();
    }
    void StartIndex(bool manual,Action complete=null,LibraryUpdates updates=null){
      if(activeSampleJob!=null){if(manual)message.Text="Another sample operation is active.";return;}
      bool partialRefresh=!manual&&(DateTime.UtcNow-lastIndex).TotalMinutes<2;
      if(partialRefresh&&(updates==null||!updates.Ready))return;
      var moves=new Tuple<string,string,string>[0];
      var changed=updates==null?new string[0]:updates.Drain(out moves);
      var known=sampleIndex.Locations();
      var legacy=prefs.LibraryMigrated?new string[0]:prefs.Libraries.ToArray();
      var favorite=prefs.LibraryMigrated?new string[0]:prefs.Favorites.Where(f=>f.StartsWith("sample|")).Select(f=>f.Substring(7)).ToArray();
      var suggested=legacy;
      var report=new Progress<string>(text=>{if(current=="Sound Library"&&!IsDisposed&&activeSampleJob!=null)message.Text=text;});
      RunSampleJob("Refreshing the sample index…",token=>{
        var locations=known.ToList();
        foreach(string path in suggested.Distinct(StringComparer.OrdinalIgnoreCase)){
          token.ThrowIfCancellationRequested();
          if(!Directory.Exists(path)||locations.Any(x=>String.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase)))continue;
          var location=LibraryLocation.From(path);sampleIndex.Put(location);locations.Add(location);
        }
        foreach(string path in favorite.Where(File.Exists)){
          token.ThrowIfCancellationRequested();
          var sample=sampleIndex.Reference(path,token);sample.Favorite=true;sampleIndex.Annotate(sample);
        }
        int total=0,offline=0;var problems=new List<string>();
        foreach(var item in locations.Where(x=>x.Enabled&&(!partialRefresh||changed.Contains(x.Id)))){
          token.ThrowIfCancellationRequested();
          try{
            foreach(var move in moves.Where(m=>m.Item1==item.Id))sampleIndex.ObserveRename(item,move.Item2,move.Item3,token);
            if(item.Resolve()==null)offline++;
            total+=sampleIndex.Scan(item,token,n=>((IProgress<string>)report).Report("Indexing "+Path.GetFileName(item.Path)+" · "+n+" scanned"));
          }catch(IOException error){problems.Add(item.Path+": "+error.Message);}
          catch(UnauthorizedAccessException error){problems.Add(item.Path+": "+error.Message);}
        }
        return Tuple.Create(total,offline,problems);
      },result=>{
        if(!partialRefresh)lastIndex=DateTime.UtcNow;if(!prefs.LibraryMigrated){prefs.LibraryMigrated=true;Core.Save(prefs);}
        if(complete!=null)complete();
        if(manual||result.Item3.Count>0)message.Text=result.Item1+" indexed · "+result.Item2+" locations offline"+
          (result.Item3.Count>0?" · "+result.Item3[0]:"");
      },true);
    }
    void PreviewSettings(){
      var automatic=new CheckBox{Checked=prefs.AutoPreview};
      var loop=new CheckBox{Checked=prefs.PreviewLoop};
      var level=Number(0,100,prefs.PreviewVolume);
      FormFields("Preview settings",()=>{
        prefs.AutoPreview=automatic.Checked;prefs.PreviewLoop=loop.Checked;prefs.PreviewVolume=(int)level.Value;Core.Save(prefs);
        if(sampleAudio!=null){
          sampleAudio.PreviewGain(prefs.PreviewVolume/100f);
          if(current=="Sound Library")sampleAudio.PreviewLoop(prefs.PreviewLoop);
        }
      },FieldOf("Auto-preview",automatic),FieldOf("Loop preview",loop),FieldOf("Volume %",level));
    }
    void EditLibraryFilter(Action refresh){
      var q=prefs.LibraryView;
      var format=Options(new[]{"All formats"}.Concat(LibraryIndex.Formats).ToArray(),Array.IndexOf(LibraryIndex.Formats,q.Format)+1);
      var category=Field(q.Category);var tag=Field(q.Tag);var key=Field(q.Key);var collection=Field(q.Collection);
      var bpm=Number(0,400,(decimal)q.MinimumBpm);var maxBpm=Number(0,400,(decimal)q.MaximumBpm);
      var length=Number(0,86400,(decimal)q.MinimumLength,1);var maxLength=Number(0,86400,(decimal)q.MaximumLength,1);var rating=Number(0,5,q.Rating);
      FormFields("Sample filters",()=>{
        q.Format=format.SelectedIndex==0?null:(string)format.SelectedItem;q.Category=category.Text.Trim();q.Tag=tag.Text.Trim();q.Key=key.Text.Trim();
        q.Collection=collection.Text.Trim();q.MinimumBpm=(double)bpm.Value;q.MaximumBpm=(double)maxBpm.Value;
        q.MinimumLength=(double)length.Value;q.MaximumLength=(double)maxLength.Value;q.Rating=(int)rating.Value;refresh();
      },FieldOf("Format",format),FieldOf("Category / subcategory",category),FieldOf("Tag",tag),FieldOf("Musical key",key),FieldOf("Collection",collection),
        FieldOf("Minimum BPM",bpm),FieldOf("Maximum BPM",maxBpm),FieldOf("Minimum seconds",length),FieldOf("Maximum seconds",maxLength),FieldOf("Minimum stars",rating));
    }
    void EditMetadata(LibraryItem item,Action refresh){
      if(item==null)return;
      var tags=Field(item.Tags);var collection=Field(item.Collection);var color=Options(new[]{"","Cyan","Violet","Red","Green","Amber"},0);color.SelectedItem=item.Color;
      var category=Field(item.Category);var key=Field(item.Key);var bpm=Number(0,400,(decimal)item.Bpm,1);var rating=Number(0,5,item.Rating);
      FormFields("Sample metadata",()=>{
        item.Tags=tags.Text.Trim();item.Collection=String.Join(";",collection.Text.Split(';').Select(n=>n.Trim()).Where(n=>n!=""));
        item.Color=(string)color.SelectedItem??"";item.Category=category.Text.Trim();item.Key=key.Text.Trim();item.Bpm=(double)bpm.Value;item.Rating=(int)rating.Value;
        sampleIndex.Annotate(item);refresh();
      },FieldOf("Tags",tags),FieldOf("Collections (semicolon separated)",collection),FieldOf("Color",color),FieldOf("Category / subcategory",category),
        FieldOf("Verified key",key),FieldOf("Verified BPM",bpm),FieldOf("Stars",rating));
    }
    void ManageSamplePath(LibraryItem item,Action refresh){
      if(item==null)return;
      var mode=Options(new[]{"Rename in place","Move within location","Relink missing file"},item.Missing?2:0);
      var name=Field(item.Name);
      FormFields("Sample file management",()=>{
        bool move=mode.SelectedIndex<2;string path;
        if(mode.SelectedIndex==0)path=Path.Combine(Path.GetDirectoryName(item.Path),SampleStore.ValidName(name.Text.Trim()));
        else if(mode.SelectedIndex==1){
          var folder=ChooseFolder("Move selected source to");if(folder==null)return;path=Path.Combine(folder,item.Name);
        }else path=ChooseFile("Relink the selected sample",AudioFilter);
        if(path==null||String.Equals(path,item.Path,StringComparison.OrdinalIgnoreCase))return;
        if(move&&!Confirm("Move the original file to "+path+"? External projects may still reference its current path."))return;
        RunSampleJob("Updating source location…",token=>{token.ThrowIfCancellationRequested();sampleIndex.Relink(item,path,move);return true;},done=>refresh());
      },FieldOf("Operation",mode),FieldOf("New filename",name));
    }
    static void RevealSample(LibraryItem item){
      if(item==null||!File.Exists(item.Path))throw new FileNotFoundException("Relink the missing sample first.");
      System.Diagnostics.Process.Start("explorer.exe","/select,"+Firmware.Quote(item.Path));
    }
    void IdentifyDuplicates(LibraryQuery query,Action done){
      RunSampleJob("Hashing audio for duplicate detection…",token=>{
        int total=0,offset=0,count;
        query.Duplicates=false;query.Missing=false;
        do{
          var items=sampleIndex.Search(query,offset,128,out count);
          foreach(var item in items.Where(x=>!x.Missing&&x.Hash=="")){
            token.ThrowIfCancellationRequested();try{sampleIndex.Identify(item,token);total++;}catch(IOException){}catch(UnauthorizedAccessException){}
          }
          offset+=items.Length;if(items.Length==0)break;
        }while(offset<count);
        return total;
      },total=>{message.Text=total+" samples hashed. Choose Known duplicates to filter.";done();},true);
    }
    void ImportAudio(string[] paths=null){
      if(paths==null){
        using(var picker=new OpenFileDialog{Filter=AudioFilter,Multiselect=true,CheckFileExists=true}){
          if(Directory.Exists(prefs.ImportFolder))picker.InitialDirectory=prefs.ImportFolder;
          if(picker.ShowDialog(this)!=DialogResult.OK)return;paths=picker.FileNames;
        }
      }
      var files=paths;
      RunSampleJob("Referencing selected files…",token=>{
        int added=0;
        foreach(var path in files){token.ThrowIfCancellationRequested();sampleIndex.Reference(path,token);added++;}
        return added;
      },added=>{Navigate("Sound Library");message.Text=added+" files referenced.";});
    }
    void LibraryLocations(){
      var locations=sampleIndex.Locations();
      var selected=Options(locations.Select(l=>(l.Pinned?"★ ":"")+l.Path+(l.Enabled?"":" (disabled)")).ToArray(),0);
      var action=Options(new[]{"Add folder(s)","Edit selected folder","Relink selected folder","Set import and export folders","Backup library database","Restore library database","Prune render cache","Export portable annotations","Import portable annotations"},0);
      FormFields("Library locations",()=>{
        var location=selected.SelectedIndex<0?null:locations[selected.SelectedIndex];
        switch(action.SelectedIndex){
          case 0:AddLibraryFolders();break;
          case 1:if(location!=null)EditLocation(location);break;
          case 2:if(location!=null)RelinkLocation(location);break;
          case 3:SetSampleFolders();break;
          case 4:
            var target=OutputPath("Back up Session Deck library","Session Deck library database|*.sqlite","sonus-library.sqlite",prefs.ExportFolder);
            if(target!=null)RunSampleJob("Creating a database snapshot…",token=>{token.ThrowIfCancellationRequested();sampleIndex.Snapshot(target);return target;},path=>message.Text="Backup saved to "+path,true);
            break;
          case 5:
            var snapshot=ChooseFile("Restore Session Deck library","Session Deck library database|*.sqlite");
            if(snapshot!=null&&Confirm("Restore library metadata and locations from this snapshot? A recovery copy will be saved first."))
              RunSampleJob("Restoring library database…",token=>{
                var backup=Path.Combine(SampleStore.Root,"library-before-"+Guid.NewGuid().ToString("N")+".sqlite");
                token.ThrowIfCancellationRequested();sampleIndex.Snapshot(backup);sampleIndex.Restore(snapshot);return backup;
              },path=>{Navigate("Sound Library");message.Text="Database restored. Recovery snapshot at "+path;},true);
            break;
          case 6:libraryPreviewCache.Clear();RunSampleJob("Pruning cached renders…",token=>{token.ThrowIfCancellationRequested();return SampleStore.PruneCache();},count=>message.Text=count+" cached renders removed and waveform cache cleared.");break;
          case 7:
            if(location==null)break;
            var export=OutputPath("Export portable library annotations","Session Deck library annotations|*.sonuslibrary","library.sonuslibrary",prefs.ExportFolder);
            if(export!=null)RunSampleJob("Verifying sample identities…",token=>sampleIndex.ExportMetadata(location,export,token),
              count=>message.Text=count+" checksum-identified annotations exported.");
            break;
          case 8:
            if(location==null)break;
            var import=ChooseFile("Import portable library annotations","Session Deck library annotations|*.sonuslibrary");
            if(import!=null&&Confirm("Apply annotations to byte-identical files under the selected indexed location? Existing annotations on matched files will be replaced."))
              RunSampleJob("Matching library annotations…",token=>sampleIndex.ImportMetadata(location,import,token),
                result=>{Navigate("Sound Library");message.Text=result.Item1+" annotations imported · "+result.Item2+" unmatched.";});
            break;
        }
      },FieldOf("Location",selected),FieldOf("Action",action));
    }
    void AddLibraryFolders(){
      var path=Field("");var browse=MakeButton("Browse and add path",()=>{
        var folder=ChooseFolder("Choose a library folder",prefs.ImportFolder);
        if(folder!=null)path.Text=(path.Text.Length==0?"":path.Text+";")+folder;
      });
      FormFields("Add library folders",()=>{
        var existing=sampleIndex.Locations().ToList();
        foreach(string raw in path.Text.Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries)){
          string folder=raw.Trim();if(!Directory.Exists(folder))throw new DirectoryNotFoundException(folder);
          var position=LibraryLocation.From(folder);
          if(!Core.FolderAllowed(folder))throw new IOException("Select a regular sample subfolder.");
          if(existing.Any(x=>LibraryIndex.Overlaps(x,position)))continue;
          sampleIndex.Put(position);existing.Add(position);
        }
        lastIndex=DateTime.MinValue;Navigate("Sound Library");
      },FieldOf("Folder paths (; separated)",path),FieldOf("Folder picker",browse));
    }
    void EditLocation(LibraryLocation location){
      var enabled=new CheckBox{Checked=location.Enabled};var recursive=new CheckBox{Checked=location.Recursive};
      var readOnly=new CheckBox{Checked=location.ReadOnly};var favorite=new CheckBox{Checked=location.Pinned};
      var exclusions=Field(location.Exclusions);var resolved=location.Resolve();var status=Field(resolved??"Offline");status.ReadOnly=true;
      if(resolved!=null&&!resolved.StartsWith(@"\\")){
        try{var drive=new DriveInfo(Path.GetPathRoot(resolved));status.Text=resolved+" · "+(drive.AvailableFreeSpace/1073741824L)+" GiB free";}catch(IOException){}
      }
      FormFields("Library location",()=>{
        location.Enabled=enabled.Checked;location.Recursive=recursive.Checked;location.ReadOnly=readOnly.Checked;location.Pinned=favorite.Checked;
        location.Exclusions=exclusions.Text;sampleIndex.Put(location);lastIndex=DateTime.MinValue;Navigate("Sound Library");
      },FieldOf("Status",status),FieldOf("Enabled",enabled),FieldOf("Scan subfolders",recursive),FieldOf("Protect originals",readOnly),
        FieldOf("Pin folder",favorite),FieldOf("Exclude folders (; separated)",exclusions));
    }
    void RelinkLocation(LibraryLocation location){
      var folder=ChooseFolder("Relink location");if(folder==null)return;
      var next=LibraryLocation.From(folder);
      if(!Core.FolderAllowed(folder)||sampleIndex.Locations().Any(x=>x.Id!=location.Id&&LibraryIndex.Overlaps(x,next)))throw new IOException("Choose a separate sample folder.");
      if(!Confirm("Use this folder for the selected location? Confirm the same audio is present."))return;
      location.Path=next.Path;location.Volume=next.Volume;location.Relative=next.Relative;
      sampleIndex.Put(location);lastIndex=DateTime.MinValue;Navigate("Sound Library");
    }
    void SetSampleFolders(){
      var from=Field(prefs.ImportFolder);var to=Field(prefs.ExportFolder);var via=Field(prefs.TransferFolder);
      FormFields("Default sample folders",()=>{
        prefs.ImportFolder=NormalizeFolder(from.Text);prefs.ExportFolder=NormalizeFolder(to.Text);prefs.TransferFolder=NormalizeFolder(via.Text);Core.Save(prefs);
      },FieldOf("Import folder",from),FieldOf("Export folder",to),FieldOf("Transfer folder",via));
    }
    static string NormalizeFolder(string value){return String.IsNullOrWhiteSpace(value)?null:Path.GetFullPath(value.Trim());}
  }
}
