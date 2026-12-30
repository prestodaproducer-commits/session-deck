// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Sonus {
  internal static class SampleValidation {
    static readonly CancellationToken None=CancellationToken.None;
    static void Check(bool condition,string test){if(!condition)throw new InvalidOperationException(test);}
    static void CheckScanResume(string root,List<string> evidence){
      string source=Path.Combine(root,"resumable");
      string first=Directory.CreateDirectory(Path.Combine(source,"A")).FullName;
      string second=Directory.CreateDirectory(Path.Combine(source,"B")).FullName;
      string removed=Path.Combine(first,"removed.wav");
      File.WriteAllBytes(removed,new byte[]{1});
      File.WriteAllBytes(Path.Combine(first,"keep.wav"),new byte[]{2});
      File.WriteAllBytes(Path.Combine(second,"second.wav"),new byte[]{3});
      string database=Path.Combine(root,"resume.sqlite");
      var index=new LibraryIndex(database);
      var location=LibraryLocation.From(source);index.Put(location);
      Check(index.Scan(location,None,null)==3,"initial resume fixture");
      int count;
      var keep=index.Search(new LibraryQuery{Text="keep"},0,1,out count).Single();
      keep.Tags="favorite kit";keep.Favorite=true;index.Annotate(keep);
      var old=index.Search(new LibraryQuery{Text="removed"},0,1,out count).Single();
      File.Delete(removed);
      using(var cancel=new CancellationTokenSource())
        MustFail<OperationCanceledException>(()=>index.Scan(location,cancel.Token,n=>{if(n==1)cancel.Cancel();}),"pause after committed folder");
      Check(!index.Find(old.Id).Missing,"interrupted scan marked a previous sample missing");
      index.Reference(Path.Combine(first,"keep.wav"),None);
      index.MarkOffline(location);
      var restarted=new LibraryIndex(database);
      var updates=new List<int>();
      Check(restarted.Scan(location,None,updates.Add)==2&&updates.SequenceEqual(new[]{1,2}),"completed folders were not resumed");
      Check(restarted.Find(old.Id).Missing&&!restarted.Find(keep.Id).Missing&&restarted.Find(keep.Id).Favorite&&restarted.Find(keep.Id).Tags=="favorite kit",
        "resume did not finalize missing samples or preserve metadata");
      using(var cancel=new CancellationTokenSource())
        MustFail<OperationCanceledException>(()=>index.Scan(location,cancel.Token,n=>{if(n==1)cancel.Cancel();}),"pause before checking directory change");
      File.WriteAllBytes(Path.Combine(first,"new.wav"),new byte[]{4});
      Directory.SetLastWriteTimeUtc(first,DateTime.UtcNow.AddMinutes(-1));
      updates.Clear();
      Check(restarted.Scan(location,None,updates.Add)==3&&updates.SequenceEqual(new[]{0,2,3}),"changed folder did not invalidate saved traversal");
      string disconnected=source+"-offline";
      MustFail<IOException>(()=>restarted.Scan(location,None,n=>{
        if(n==2)Directory.Move(source,disconnected);
      }),"root vanished after checkpoint");
      Check(restarted.Find(keep.Id).Missing,"disconnect did not mark indexed assets offline");
      Directory.Move(disconnected,source);
      updates.Clear();
      Check(new LibraryIndex(database).Scan(location,None,updates.Add)==3&&updates.SequenceEqual(new[]{2,3})&&
        !restarted.Find(keep.Id).Missing&&restarted.Find(keep.Id).Tags=="favorite kit","reconnect lost the completed folder or its metadata");
      evidence.Add("PASS durable library resume, canceled-scan metadata retention, directory-change invalidation, removal after a committed folder, reconnect and missing-item reconciliation.");
    }
    internal static void Run(string report){
      var evidence=new List<string>();
      var initialized=Core.Json.Deserialize<Preferences>("{}");
      var mix=new[]{2f,-2f,.5f,-.5f};
      Audio.SampleMixer.ApplyMaster(mix,mix.Length,Audio.SampleMixer.MasterGain(initialized.NativeAudioVolume,false));
      Check(initialized.NativeAudioVolume==25&&mix.SequenceEqual(new[]{.5f,-.5f,.125f,-.125f}),"safe native master before clipping");
      Audio.SampleMixer.ApplyMaster(mix,mix.Length,Audio.SampleMixer.MasterGain(initialized.NativeAudioVolume,true));
      Check(mix.All(value=>value==0),"native mute clears both channels");
      initialized.NativeAudioVolume=18;initialized.NativeAudioMuted=true;
      var restoredMaster=Core.Json.Deserialize<Preferences>(Core.Json.Serialize(initialized));
      Check(restoredMaster.NativeAudioVolume==18&&restoredMaster.NativeAudioMuted,"native master preference recall");
      evidence.Add("PASS native master startup level, mix attenuation before clipping, stereo mute and preference recall.");
      string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"sample-validation-"+Guid.NewGuid().ToString("N"));
      string sources=Path.Combine(root,"sources");Directory.CreateDirectory(sources);
      string path=Path.Combine(sources,"Kick 01.wav");
      int rate=16000,frames=96000;
      var input=new float[frames];
      for(int i=0;i<input.Length;i++)if(i%8000<1000)input[i]=(float)(Math.Sin(i*Math.PI*440*2/rate)*.6);
      var wave=new WaveFile(input,rate,1);
      SampleStore.Export(path,wave,new SampleRecipe(),None);
      var source=SourceSample.Open(path,None);string hash=source.Hash;
      Check(source.Wave.Rate==rate&&source.Wave.Channels==1&&source.Wave.Frames==frames,"PCM metadata");
      Check(Math.Abs(SampleDsp.EstimateBpm(source.Wave,None)-120)<1,"120 BPM estimate");
      var detected=SampleDsp.Detect(source.Wave,false,.85,45,60,None);
      var silence=SampleDsp.Detect(source.Wave,true,.01,45,60,None);
      Check(detected.Count==11&&silence.Count==11&&Math.Abs(silence[0]-1d/12)<0.001,"transient / silence chop boundaries ("+detected.Count+", "+silence.Count+")");
      var recipe=new SampleRecipe{Start=.25,End=.75,SourceBpm=120,TargetBpm=90,FadeIn=.1,FadeOut=.1,Channels=2,
        Normalize=true,Reverse=true,Chops=detected,LoopStart=.25,LoopEnd=.75,
        Anchors=new List<WarpAnchor>{new WarpAnchor{Source=.5,Target=.6}}};
      var boundaries=SampleDsp.ChopBoundaries(recipe);
      Check(boundaries.First()==.25&&boundaries.Last()==.75&&boundaries.Length==7&&recipe.Chops.Count==11,"crop clips slice bounds without dropping stored markers");
      var cropHits=SampleDsp.Detect(source.Wave,false,.85,45,60,None,.25,.75);
      Check(cropHits.Count==5&&cropHits.All(point=>point>.25&&point<.75),"cropped detection in source coordinates");
      SampleDsp.Timeline timeline;
      var rendered=SampleDsp.Render(source.Wave,recipe,None,out timeline);
      Check(timeline.SourceAt(0)>.7499&&timeline.SourceAt(1)==.25&&
        Math.Abs(timeline.SourceAt(timeline.PlaybackAt(.37))-.37)<1e-9,
        "reversed warped playhead and Lazy Chop timeline");
      Check(rendered.Frames==64000&&rendered.Channels==2&&rendered.Samples[0]==0&&rendered.Samples.Last()==0,"warp length / endpoints / fade / stereo");
      Check(Math.Abs(SampleDsp.Map(new[]{new WarpAnchor(),recipe.Anchors[0],new WarpAnchor{Source=1,Target=1}},.6,true)-.5)<1e-9,"warp anchor mapping");
      var reverse=SampleDsp.Render(source.Wave,new SampleRecipe{Reverse=true,Start=.125,End=.375},None);
      Check(Math.Abs(reverse.Samples[0]-source.Wave.Samples[(int)(frames*.375)-1])<1e-6,"reversed crop sample endpoint");
      var sine=new WaveFile(Enumerable.Range(0,32000).Select(i=>(float)Math.Sin(i*440*Math.PI*2/rate)).ToArray(),rate,1);
      var stretch=SampleDsp.Render(sine,new SampleRecipe{SourceBpm=120,TargetBpm=60},None);
      var repitch=SampleDsp.Render(sine,new SampleRecipe{SourceBpm=120,TargetBpm=60,Repitch=true},None);
      var octave=SampleDsp.Render(sine,new SampleRecipe{Repitch=true,Pitch=12},None);
      Check(octave.Frames==16000&&Math.Abs(Crossings(octave,rate/2,rate)-440)<3,"octave repitch changes speed without clamped tail");
      Check(stretch.Frames==64000&&Crossings(stretch,rate,rate*2)>390&&Crossings(stretch,rate,rate*2)<490&&
        Math.Abs(Crossings(repitch,rate,rate*2)-220)<=2,"pitch-preserving stretch and traditional repitch");
      string output=Path.Combine(root,"processed.wav");
      SampleStore.Export(output,rendered,recipe,None);
      Check(WaveFile.Read(output).Frames==rendered.Frames,"export round trip");
      MustFail<IOException>(()=>SampleStore.Export(path,rendered,recipe,None),"original overwrite refused");
      string slices=Path.Combine(root,"batch-slices");
      using(var cancel=new CancellationTokenSource()){
        MustFail<OperationCanceledException>(()=>SliceExport.Write(source,recipe,slices,cancel.Token,(count,total)=>cancel.Cancel()),"batch slice cancellation");
        Check(!Directory.Exists(slices)&&!Directory.EnumerateDirectories(root,".sonus-slices-*").Any(),"Canceled batch published or left staging files");
      }
      Check(SliceExport.Write(source,recipe,slices,None)==6&&Directory.GetFiles(slices,"*.wav").Length==6,"Batch slice count and crop");
      var sliceManifest=File.ReadAllText(Path.Combine(slices,"slices.json"));
      Check(sliceManifest.Contains(hash)&&sliceManifest.Contains("\"SourceStart\":0.25")&&sliceManifest.Contains("\"SourceEnd\":0.75")&&
        sliceManifest.Contains(SampleStore.HashFile(Path.Combine(slices,"slice-01.wav"),None))&&
        WaveFile.Read(Path.Combine(slices,"slice-01.wav")).Channels==2&&SampleStore.HashFile(path,None)==hash,"Batch manifest, source and PCM integrity");
      MustFail<IOException>(()=>SliceExport.Write(source,recipe,slices,None),"batch destination overwrite refused");
      var kitRange=SonusKit.Empty(8);
      kitRange.Pads[0].SourcePath=path;
      var clippedSlices=boundaries.Zip(boundaries.Skip(1),(first,last)=>new PadAssignment{
        SourcePath=path,SourceHash=hash,Recipe=SliceExport.ForRange(recipe,first,last)
      }).ToArray();
      var withLayers=kitRange.AddLayerRange(0,clippedSlices,40,80);
      var editedRange=withLayers.EditPadRange(1,2,(pad,i)=>pad.Choke=2);
      Check(editedRange.Schema==2&&editedRange.Pads[0].AtVelocity(39).SourcePath==path&&
        editedRange.Pads[5].AtVelocity(80).Recipe.End==recipe.End&&editedRange.Pads[5].AtVelocity(80).SourceHash==hash&&
        editedRange.Pads[1].Choke==2&&editedRange.Pads[2].Choke==2&&editedRange.Pads[3].Choke==0&&
        kitRange.Pads[0].Layers==null&&withLayers.Pads[1].Choke==0,"batch layers and pad settings changed data outside the target range");
      MustFail<InvalidOperationException>(()=>withLayers.AddLayerRange(0,clippedSlices,80,100),"overlapping batch layer accepted");
      MustFail<ArgumentOutOfRangeException>(()=>withLayers.AddLayerRange(3,clippedSlices,1,30),"oversized batch range accepted");
      kitRange.Pads[2].Locked=true;
      MustFail<InvalidOperationException>(()=>kitRange.AddLayerRange(0,clippedSlices,40,80),"locked batch layer accepted");
      Check(kitRange.Pads[0].Layers==null,"failed batch partially edited earlier pads");
      evidence.Add("PASS range pad settings and consecutive velocity layers preserve outside pads and reject overlap, overflow and locks without partial changes.");
      string preset=Core.Json.Serialize(new {schemaVersion=1,name="Compact drums",padCount=8,seed=42,source="favorites",
        preferDrums=true,peakMatch=false,trimEdges=false});
      var parsedPreset=KitGeneratorPreset.Parse(preset);
      Check(parsedPreset.PadCount==8&&parsedPreset.Seed==42&&parsedPreset.Source=="favorites"&&parsedPreset.PreferDrums&&!parsedPreset.TrimEdges,
        "valid generator preset options");
      MustFail<InvalidDataException>(()=>KitGeneratorPreset.Parse(preset.Replace("favorites","C:/samples")),"external generator preset path accepted");
      MustFail<InvalidDataException>(()=>KitGeneratorPreset.Parse(preset.Replace("\"seed\":42","\"seed\":1,\"seed\":42")),"duplicate generator seed accepted");
      MustFail<InvalidDataException>(()=>KitGeneratorPreset.Parse(preset.Replace("\"schemaVersion\":1","\"schemaVersion\":2")),"unknown generator version accepted");
      evidence.Add("PASS kit generator preset contract, local scope, duplicate rejection and version rejection.");
      using(var cancel=new CancellationTokenSource()){
        cancel.Cancel();
        MustFail<OperationCanceledException>(()=>SampleDsp.Render(source.Wave,recipe,cancel.Token),"DSP cancellation");
        string canceled=Path.Combine(root,"cancelled.wav");
        MustFail<OperationCanceledException>(()=>SampleStore.Export(canceled,rendered,recipe,cancel.Token),"output cancellation");
        Check(!File.Exists(canceled),"canceled output was published");
      }
      var history=new SampleHistory{SourceHash=hash};history.Commit(recipe);history.Commit(new SampleRecipe{Gain=6});
      history.Index--;string historyPath=Path.Combine(root,"edits.json");SampleStore.SaveJson(historyPath,history);
      var recalled=SampleHistory.Load(historyPath,hash);
      Check(recalled.Index==1&&recalled.Current.Reverse&&recalled.Revisions[2].Gain==6,"persistent undo/redo");
      evidence.Add("PASS PCM metadata, 120 BPM, transient and silence boundaries, crop/reverse, warp length, pitch, fades, channel conversion, WAV round trip, preserved history and cancellation.");
      evidence.Add("PASS batch crop-bounded WAV slices, source manifest, no overwrite and mid-export cancellation without publishing partial results.");

      string firstRun=Path.Combine(root,"preferences.json");
      var defaults=Core.Load(firstRun);
      Check(defaults.KeyboardShortcut=="LeftStick" && defaults.Favorites.Count==0,"clean preferences");
      defaults.ReduceMotion=!defaults.ReduceMotion;
      Core.Save(defaults,firstRun);
      Check(Core.Load(firstRun).ReduceMotion==defaults.ReduceMotion,"first preference save");
      var index=new LibraryIndex(Path.Combine(root,"library.sqlite"));
      Check(index.Locations().Length==0 && index.Collections().Length==0,"empty library");
      int initialCount;
      Check(index.Search(new LibraryQuery(),0,1,out initialCount).Length==0 && initialCount==0,"empty search");
      evidence.Add("PASS new preferences, setting persistence and empty Sample Lab database.");
      var location=LibraryLocation.From(sources);location.Exclusions="Skip";location.Pinned=true;index.Put(location);
      var excluded=Directory.CreateDirectory(Path.Combine(sources,"Skip"));
      File.Copy(path,Path.Combine(excluded.FullName,"excluded.wav"));
      string duplicate=Path.Combine(sources,"Kick duplicate.wav");File.Copy(path,duplicate);
      const int librarySize=12502;
      for(int i=0;i<librarySize-2;i++)File.WriteAllBytes(Path.Combine(sources,"sample-"+i.ToString("00000")+".wav"),new byte[]{1});
      var clock=Stopwatch.StartNew();
      Check(index.Scan(location,None,null)==librarySize,"recursive scan / exclusions");
      long scan=clock.ElapsedMilliseconds;
      int count;
      var global=new LibraryQuery();Check(index.Search(global,librarySize-7,4,out count).Length==4&&count==librarySize,"paged index");
      Check(index.Search(new LibraryQuery{Locations=new[]{location.Id,"unavailable-root"}},0,4,out count).Length==4&&
        count==librarySize,"multi-root scope retains results from available roots");
      var first=index.Search(new LibraryQuery{Text="Kick 01"},0,4,out count).Single();first.Favorite=true;first.Rating=4;first.Tags="punchy";first.Collection="Favorites for beats";index.Annotate(first);
      index.Identify(first,None);
      index.Identify(index.Search(new LibraryQuery{Text="duplicate"},0,4,out count).Single(),None);
      Check(index.Search(new LibraryQuery{Duplicates=true},0,4,out count).Length==2,"duplicate content hashes");
      var copiedScope=new LibraryQuery{ContentHash=hash.ToLowerInvariant()}.Copy();
      Check(index.Search(copiedScope,0,4,out count).Length==2&&count==2,"exact content family survives query serialization");
      index.SaveSmart("Drums",new LibraryQuery{Favorites=true,Tag="punchy",Rating=4});
      Check(index.Search(index.Smart()["Drums"],0,4,out count).Single().Id==first.Id,"persisted smart collection");
      string portableIndex=Path.Combine(root,"portable.sonuslibrary");
      Check(index.ExportMetadata(location,portableIndex,None)==1&&!File.ReadAllText(portableIndex).Contains("library.sqlite"),
        "Portable metadata unexpectedly included storage configuration");
      var movedMetadataRoot=Directory.CreateDirectory(Path.Combine(root,"portable-target")).FullName;
      string secondLocationFile=Path.Combine(movedMetadataRoot,Path.GetFileName(path));
      File.Copy(path,secondLocationFile);
      var importedLocation=LibraryLocation.From(movedMetadataRoot);
      var portableTarget=new LibraryIndex(Path.Combine(root,"portable-target.sqlite"));
      portableTarget.Put(importedLocation);portableTarget.Scan(importedLocation,None,null);
      var applied=portableTarget.ImportMetadata(importedLocation,portableIndex,None);
      var transferred=portableTarget.Search(new LibraryQuery{Favorites=true},0,1,out count).Single();
      Check(applied.Item1==1&&transferred.Path==secondLocationFile&&transferred.Tags=="punchy"&&transferred.Rating==4,
        "Portable metadata did not match content in a new root");
      File.Copy(output,secondLocationFile,true);
      portableTarget.Scan(importedLocation,None,null);
      Check(portableTarget.ImportMetadata(importedLocation,portableIndex,None).Item2==1,"Same-name different audio received annotations");
      string renamed=Path.Combine(movedMetadataRoot,"renamed.wav");
      File.Copy(path,renamed);
      var relocated=portableTarget.Reference(renamed,None);
      portableTarget.Identify(relocated,None);
      Check(portableTarget.ImportMetadata(importedLocation,portableIndex,None).Item1==1&&portableTarget.Find(relocated.Id).Rating==4,
        "Portable metadata could not find a unique already-identified renamed sample");
      var corrupted=Path.Combine(root,"malformed.sonuslibrary");
      File.WriteAllText(corrupted,File.ReadAllText(portableIndex).Replace("Kick 01.wav",".."));
      MustFail<InvalidDataException>(()=>portableTarget.ImportMetadata(importedLocation,corrupted,None),"Untrusted portable annotation path accepted");
      evidence.Add("PASS checksum-verified metadata migration between roots, same-name collision rejection and invalid path handling.");
      clock.Restart();index.Scan(location,None,null);long incremental=clock.ElapsedMilliseconds;
      Check(index.Find(first.Id).Favorite&&index.Find(first.Id).Hash==hash,"rescan preserves favorite/hash");
      var snapshot=Path.Combine(root,"backup.sqlite");index.Snapshot(snapshot);
      string moved=Path.Combine(root,"relinked");
      Directory.Move(sources,moved);
      index.Scan(location,None,null);Check(index.Find(first.Id).Missing,"offline metadata retention");
      var relink=LibraryLocation.From(moved);location.Path=relink.Path;location.Volume=relink.Volume;location.Relative=relink.Relative;index.Put(location);
      index.Scan(location,None,null);
      Check(index.Find(first.Id).Path==Path.Combine(moved,"Kick 01.wav")&&index.Find(first.Id).Favorite&&!index.Find(first.Id).Missing,"location/path relink");
      index.Restore(snapshot);Check(index.Find(first.Id).Path==path&&index.Find(first.Id).Favorite,"database recovery");
      index.Put(location);index.Scan(location,None,null);
      evidence.Add("PASS "+librarySize+" files with folder exclusion, stable IDs, duplicate grouping, smart collection, offline metadata, relink and SQLite backup/recovery.");
      evidence.Add("Index first pass "+scan+" ms, signature refresh "+incremental+" ms on this test runner.");
      CheckScanResume(root,evidence);

      var profile=new ControllerProfile {Name="Fixture controller",BankSize=8,Curve="Hard"};
      profile.Set(0,100,5);profile.Set(8,100,5);profile.Validate();
      MustFail<InvalidOperationException>(()=>profile.Set(1,100,5),"same-bank mapping conflict");
      var profilePath=Path.Combine(root,"profile.sonuscontroller");SampleStore.SaveJson(profilePath,profile,false);
      var recalledProfile=SampleStore.ReadJson<ControllerProfile>(profilePath);recalledProfile.Validate();
      Check(recalledProfile.Pads[8].Channel==5&&recalledProfile.Velocity(65)<.3,"MIDI profile recall");
      var q=new LibraryQuery{Text="kick"};var candidates=KitStore.Candidates(index,q,None,42);
      var categoryInFolder=KitStore.Candidates(index,new LibraryQuery{Location=location.Id,Category="Kick"},None,42);
      Check(categoryInFolder.Length==2&&categoryInFolder.All(item=>item.Category=="Kick"),"category-filtered kit candidates in a selected location");
      var empty=SonusKit.Empty(8);var kit=KitStore.Generate(empty,candidates,42,true,-1,true,false,None);
      foreach(var candidate in candidates)candidate.Hash="";
      var repeated=KitStore.Generate(empty,candidates,42,true,-1,true,false,None);
      Check(kit.Pads.Count(p=>!String.IsNullOrEmpty(p.SourcePath))==1&&kit.Pads[0].SourceHash==hash&&
        Core.Json.Serialize(kit)==Core.Json.Serialize(repeated)&&candidates.All(c=>c.Hash=="")&&profile.Pads[0].Note==100,"seeded kit remains stable with uncached hashes and leaves candidates unchanged");
      kit.Pads[0].Locked=true;
      Check(KitStore.Generate(kit,new LibraryItem[0],7,false,0,false,false,None).Pads[0].SourceHash==hash,"kit lock");
      string pack=Path.Combine(root,"kit.sonuskit");KitStore.WritePackage(kit,profile,index,pack,None);
      string secondPack=Path.Combine(root,"kit-repeat.sonuskit");KitStore.WritePackage(kit,profile,index,secondPack,None);
      Check(SampleStore.HashFile(pack,None)==SampleStore.HashFile(secondPack,None),"portable kit archives differ by timestamp or content");
      var opened=KitStore.ReadPackage(pack,None,Path.Combine(root,"imported"));
      Check(opened.ExportNotes[0]==100&&opened.ExportChannels[0]==5&&opened.Pads[0].Recipe.Normalize&&File.Exists(opened.Pads[0].SourcePath),"portable kit recall");
      string export=Path.Combine(root,"universal");KitStore.Universal(opened,profile,index,export,true,true,None);
      Check(File.ReadAllText(Path.Combine(export,"kit.sfz")).Contains("key=100 lochan=5 hichan=5")&&File.ReadAllBytes(Path.Combine(export,"audition.mid"))[0]==77,"SFZ/MIDI file structure");
      var layered=opened.Copy();
      var soft=layered.Pads[0].Copy();soft.Label="Soft";soft.Recipe.Start=.5;
      var loud=layered.Pads[0].Copy();loud.Label="Loud";loud.Recipe.End=.5;
      var pad=layered.Pads[0];
      pad.Layers=new List<PadVelocityLayer>{
        new PadVelocityLayer{Low=1,High=40,Sample=soft},new PadVelocityLayer{Low=90,High=127,Sample=loud}
      };
      MustFail<InvalidDataException>(()=>layered.Validate(),"legacy kit schema cannot silently ignore layers");
      layered.RefreshSchema();layered.Validate();
      Check(layered.Schema==2&&pad.AtVelocity(40)==soft&&pad.AtVelocity(41)==pad&&pad.AtVelocity(89)==pad&&pad.AtVelocity(90)==loud,"inclusive velocity boundaries and base fallback");
      pad.Layers[1].Low=40;
      MustFail<InvalidDataException>(()=>layered.Validate(),"overlap accepted");
      pad.Layers[1].Low=90;
      string layeredFile=Path.Combine(root,"layered.sonuskit"),layeredSecond=Path.Combine(root,"layered-repeat.sonuskit");
      KitStore.WritePackage(layered,profile,index,layeredFile,None);
      KitStore.WritePackage(layered,profile,index,layeredSecond,None);
      Check(SampleStore.HashFile(layeredFile,None)==SampleStore.HashFile(layeredSecond,None),"layered kit reproducibility");
      var layerRecall=KitStore.ReadPackage(layeredFile,None,Path.Combine(root,"layered-asset-store"));
      Check(layerRecall.Pads[0].AtVelocity(1).Recipe.Start==.5&&layerRecall.Pads[0].AtVelocity(127).Recipe.End==.5&&
        layerRecall.Pads[0].Samples().Select(sample=>sample.SourcePath).Distinct().Count()==1,"portable layer recall and source deduplication");
      var universalLayers=Path.Combine(root,"layered-universal");
      KitStore.Universal(layerRecall,profile,index,universalLayers,true,true,None);
      var regions=File.ReadAllLines(Path.Combine(universalLayers,"kit.sfz"));
      Check(regions.Length==3&&regions.Any(s=>s.EndsWith("lovel=1 hivel=40"))&&regions.Any(s=>s.EndsWith("lovel=41 hivel=89"))&&
        regions.Any(s=>s.EndsWith("lovel=90 hivel=127"))&&Directory.GetFiles(universalLayers,"*.wav").Length==3,"SFZ exports disjoint mapped regions with base fallback");
      foreach(string destination in KitInterchange.Destinations){
        var target=Path.Combine(root,"workflow-"+Array.IndexOf(KitInterchange.Destinations,destination));
        KitStore.Universal(layerRecall,profile,index,target,false,true,None,destination);
        var rows=File.ReadAllLines(Path.Combine(target,"pad-mapping.csv"));
        Check(rows.Length==4&&rows.Skip(1).All(row=>File.Exists(Path.Combine(target,row.Split(',')[7])))&&
          File.ReadAllText(Path.Combine(target,"IMPORT.md")).StartsWith("# "+destination),"Host mapping workflow produced incomplete assets");
      }
      var copy=Path.Combine(root,"recovered.wav");
      File.Copy(layerRecall.Pads[0].SourcePath,copy);
      var copySource=SourceSample.Open(copy,None);
      var sampleForRecovery=layerRecall.Pads[0].AtVelocity(1);
      KitStore.Relink(sampleForRecovery,copySource,new LibraryItem{Id="recovered"});
      Check(sampleForRecovery.SourcePath==copy&&sampleForRecovery.Recipe.Start==.5,"Relink lost source location or crop");
      MustFail<InvalidDataException>(()=>KitStore.Relink(sampleForRecovery,SourceSample.Open(output,None),new LibraryItem()),"Relink accepted different bytes");
      var cache=new PreviewWaveCache();
      var cacheWatch=Stopwatch.StartNew();var firstPreview=cache.Read(copy,None);long decodeTicks=cacheWatch.ElapsedTicks;
      cacheWatch.Restart();var repeatPreview=cache.Read(copy,None);long hitTicks=cacheWatch.ElapsedTicks;
      Check(Object.ReferenceEquals(firstPreview,repeatPreview),"Library preview did not reuse decoded PCM");
      File.SetLastWriteTimeUtc(copy,File.GetLastWriteTimeUtc(copy).AddSeconds(2));
      Check(!Object.ReferenceEquals(repeatPreview,cache.Read(copy,None)),"Preview cache survived signature change");
      evidence.Add("PASS WAV interchange mappings for all listed workflows, checksum-only relink, octave repitch and warm preview cache invalidation.");
      evidence.Add("Preview decode "+decodeTicks+" stopwatch ticks; warm cache hit "+hitTicks+" ticks on the test runner.");
      evidence.Add("PASS velocity layer boundaries, overlap rejection, schema compatibility, deterministic portable kit recall and SFZ velocity export.");
      Check(SourceSample.Open(Path.Combine(moved,"Kick 01.wav"),None).Hash==hash,"source SHA-256 changed");
      var attributes=Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories);
      Check(attributes.Length==0,"staged output leaked");
      var split=NativeWorkspace.Split(new Rectangle(0,0,1280,800),30,false);
      Check(split.Item1.Width==384&&split.Item2.Width==896&&split.Item1.Right==split.Item2.Left,"split geometry");
      evidence.Add("PASS seeded duplicate-free generation, pad locks, reusable MIDI profile conflicts and bank isolation, portable kit save/reload, universal WAV/SFZ/MIDI export, split geometry and byte-identical original SHA-256.");
      evidence.Add("PASS crop-bounded chop detection, exact Library content groups, seed independence from cached hashes, and byte-identical portable kit archives.");
      evidence.Add("Original SHA-256 before and after: "+hash);
      evidence.Add("Automated fixture verification. No listening, physical touch, attached MIDI controller or destination import attempted.");
      File.WriteAllLines(report,evidence);
    }
    static int Crossings(WaveFile wave,int first,int last){
      int transitions=0;for(int i=first;i<last;i++)if(wave.Samples[i-1]<0&&wave.Samples[i]>=0)transitions++;return transitions;
    }
    static void MustFail<T>(Action action,string test)where T:Exception{
      try{action();}catch(T){return;}
      throw new InvalidOperationException(test);
    }
  }
  internal sealed partial class Launcher {
    internal void CheckDeckLayout(string report){
      ClientSize=new Size(1280,800);MinimumSize=new Size(490,360);
      Show();Application.DoEvents();
      var results=new List<string>();
      var pages=sections.Concat(new[]{"Presets","Sample Lab","Kit Generator","Sampler","Sample Transfer","Workspace","About"});
      labSelection=new LibraryItem{Name="Layout fixture.wav",Format=".wav",Path=Path.Combine(Path.GetDirectoryName(report),"layout-fixture.wav")};
      foreach(string page in pages){
        Navigate(page);Application.DoEvents();
        if(body.HorizontalScroll.Visible)throw new InvalidOperationException(page+" has horizontal clipping.");
        body.ScrollBy(1000000);Application.DoEvents();
        var last=body.Controls.Cast<Control>().LastOrDefault(c=>c.Visible);
        if(last==null||last.Bottom>body.ClientSize.Height+1)throw new InvalidOperationException(page+" bottom is clipped: "+(last==null?"no rows":last.Bottom+" / "+body.ClientSize.Height));
        results.Add("PASS "+page+" 1280 × 800 last row reachable");
      }
      File.WriteAllLines(report,results);
    }
  }
}
