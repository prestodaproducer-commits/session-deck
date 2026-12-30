// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace Sonus {
  public sealed class PadVelocityLayer {
    public int Low {get;set;}
    public int High {get;set;}
    public PadAssignment Sample {get;set;}
  }
  public sealed class PadAssignment {
    internal const int MaximumLayers=4;
    public string AssetId {get;set;}
    public string SourcePath {get;set;}
    public string SourceHash {get;set;}
    public string Asset {get;set;}
    public string Label {get;set;}
    public SampleRecipe Recipe {get;set;}
    public bool Locked {get;set;}
    public string Mode {get;set;}
    public double Gain {get;set;}
    public double Pan {get;set;}
    public double Pitch {get;set;}
    public int Attack {get;set;}
    public int Release {get;set;}
    public int Choke {get;set;}
    public List<PadVelocityLayer> Layers {get;set;}
    public PadAssignment(){Mode="One-shot";Recipe=new SampleRecipe();}
    internal PadAssignment Copy(){return Core.Json.Deserialize<PadAssignment>(Core.Json.Serialize(this));}
    internal bool HasSample {get{return !String.IsNullOrEmpty(SourcePath)||!String.IsNullOrEmpty(AssetId)||!String.IsNullOrEmpty(Asset);}}
    internal PadAssignment AtVelocity(int velocity){
      return Layers?.FirstOrDefault(layer=>velocity>=layer.Low&&velocity<=layer.High)?.Sample??this;
    }
    internal IEnumerable<PadAssignment> Samples(){
      yield return this;
      if(Layers!=null)foreach(var layer in Layers)yield return layer.Sample;
    }
    internal void Validate(){
      if(!new[]{"One-shot","Gated","Loop","Chromatic"}.Contains(Mode)||!(Gain>=-60&&Gain<=24)||
        !(Pan>=-1&&Pan<=1)||!(Pitch>=-24&&Pitch<=24)||Attack<0||Attack>2000||Release<0||Release>2000||Choke<0||Choke>16||Recipe==null)
        throw new InvalidDataException("Invalid pad assignment.");
      Recipe.Validate();
      int previousHigh=0;
      if(Layers==null)return;
      if(Layers.Count>MaximumLayers||Layers.Any(layer=>layer==null))
        throw new InvalidDataException("A pad supports up to four velocity layers.");
      foreach(var layer in Layers.OrderBy(item=>item.Low)){
        if(layer.Low<=previousHigh||layer.High<layer.Low||layer.High>127||layer.Sample==null||
          !layer.Sample.HasSample||layer.Sample.Layers!=null)
          throw new InvalidDataException("Each velocity layer needs a sample and a unique, non-overlapping range from 1 to 127.");
        layer.Sample.Validate();
        previousHigh=layer.High;
      }
    }
  }
  public sealed class SonusKit {
    public int Schema {get;set;}
    public string Name {get;set;}
    public int Seed {get;set;}
    public List<PadAssignment> Pads {get;set;}
    public int[] ExportNotes {get;set;}
    public int[] ExportChannels {get;set;}
    public string Compatibility {get;set;}
    public SonusKit(){Schema=1;Name="Untitled";Pads=new List<PadAssignment>();Compatibility="SONUS schema 1; local integer PCM WAV bank";}
    internal static SonusKit Empty(int size){
      if(!new[]{4,8,16,32,64}.Contains(size))throw new ArgumentException("Use 4, 8, 16, 32 or 64 pads.");
      return new SonusKit{Pads=Enumerable.Range(0,size).Select(i=>new PadAssignment()).ToList()};
    }
    internal SonusKit Copy(){return Core.Json.Deserialize<SonusKit>(Core.Json.Serialize(this));}
    internal SonusKit EditPadRange(int first,int count,Action<PadAssignment,int> edit){
      if(first<0||count<1||first>=Pads.Count||count>Pads.Count-first)
        throw new ArgumentOutOfRangeException(nameof(first),"The selected range must fit inside the kit.");
      var next=Copy();
      for(int i=0;i<count;i++){
        var pad=next.Pads[first+i];
        if(pad.Locked)throw new InvalidOperationException("Unlock pad "+(first+i+1)+" before editing this range.");
        edit(pad,i);
        pad.Validate();
      }
      next.RefreshSchema();
      return next;
    }
    internal SonusKit AddLayerRange(int first,IList<PadAssignment> samples,int low,int high){
      return EditPadRange(first,samples.Count,(pad,i)=>{
        if(pad.Layers==null)pad.Layers=new List<PadVelocityLayer>();
        if(pad.Layers.Count>=PadAssignment.MaximumLayers||pad.Layers.Any(layer=>low<=layer.High&&high>=layer.Low))
          throw new InvalidOperationException("Pad "+(first+i+1)+" has no free layer for that velocity range.");
        pad.Layers.Add(new PadVelocityLayer{Low=low,High=high,Sample=samples[i].Copy()});
      });
    }
    internal void RefreshSchema(){
      bool layered=Pads.Any(p=>p.Layers!=null&&p.Layers.Count>0);
      Schema=layered?2:1;
      Compatibility=layered?"SONUS schema 2; velocity layers":"SONUS schema 1; local integer PCM WAV bank";
    }
    internal void Validate(){
      if((Schema!=1&&Schema!=2)||Pads==null||!new[]{4,8,16,32,64}.Contains(Pads.Count)||Pads.Any(p=>p==null)||
        Schema==1&&Pads.Any(p=>p.Layers!=null&&p.Layers.Count>0))
        throw new InvalidDataException("Unsupported Session Deck kit schema or pad count.");
      foreach(var pad in Pads)pad.Validate();
      if(ExportNotes!=null&&(ExportNotes.Length!=Pads.Count||ExportNotes.Any(n=>n<0||n>127)))throw new InvalidDataException("Invalid exported MIDI notes.");
      if(ExportChannels!=null&&(ExportChannels.Length!=Pads.Count||ExportChannels.Any(n=>n<1||n>16)))throw new InvalidDataException("Invalid exported MIDI channels.");
    }
  }
  public sealed class PadMapping {
    public int Note {get;set;}
    public int Channel {get;set;}
  }
  public sealed class ControllerProfile {
    internal static readonly string[] VelocityCurves={"Linear","Soft","Hard","Fixed"};
    public int Schema {get;set;}
    public string Name {get;set;}
    public string Device {get;set;}
    public string Curve {get;set;}
    public int BankSize {get;set;}
    public List<PadMapping> Pads {get;set;}
    public ControllerProfile(){
      Schema=1;Name="Default";Curve="Linear";BankSize=16;
      Pads=Enumerable.Range(0,64).Select(i=>new PadMapping{Note=36+i,Channel=1}).ToList();
    }
    internal void Validate(){
      if(Schema!=1||!VelocityCurves.Contains(Curve)||!new[]{4,8,16,32,64}.Contains(BankSize)||Pads==null||
         Pads.Count!=64||Pads.Any(m=>m==null||m.Note<0||m.Note>127||m.Channel<1||m.Channel>16))throw new InvalidDataException("Invalid controller profile.");
      for(int i=0;i<Pads.Count;i++)if(Conflict(i,Pads[i].Note,Pads[i].Channel)>=0)throw new InvalidDataException("Conflicting MIDI notes in a pad bank.");
    }
    internal int Conflict(int pad,int note,int channel){
      int start=pad/BankSize*BankSize;
      for(int i=start;i<start+BankSize;i++)if(i!=pad&&Pads[i].Note==note&&Pads[i].Channel==channel)return i;
      return -1;
    }
    internal void Set(int pad,int note,int channel){
      int conflict=Conflict(pad,note,channel);
      if(conflict>=0)throw new InvalidOperationException("The note and channel are already assigned to pad "+(conflict+1)+" in this bank.");
      Pads[pad]=new PadMapping{Note=note,Channel=channel};
    }
    internal float Velocity(int value){return Velocity(value,Curve);}
    internal static float Velocity(int value,string curve){
      double level=value/127d;
      return curve=="Soft"?(float)Math.Sqrt(level):curve=="Hard"?(float)(level*level):curve=="Fixed"?0.8f:(float)level;
    }
  }
  internal static class KitStore {
    internal static readonly string Root=Path.Combine(SampleStore.Root,"Kits");
    static string Label(LibraryItem item){return Path.GetFileNameWithoutExtension(item.Name);}
    internal static PadAssignment Assign(LibraryItem item,SampleRecipe recipe=null){
      return new PadAssignment{AssetId=item.Id,SourcePath=item.Path,SourceHash=item.Hash,Label=Label(item),Recipe=recipe??new SampleRecipe()};
    }
    internal static SourceSample Source(PadAssignment pad,LibraryIndex index,CancellationToken token){
      var item=String.IsNullOrEmpty(pad.AssetId)?null:index.Find(pad.AssetId);
      string path=item!=null&&!item.Missing?item.Path:pad.SourcePath;
      if(!File.Exists(path))throw new FileNotFoundException("Pad sample is offline. Relink it in Library.");
      var source=SourceSample.Open(path,token);
      if(!String.IsNullOrEmpty(pad.SourceHash)&&source.Hash!=pad.SourceHash)throw new InvalidDataException("The pad source has changed. Reassign the sample to accept the new source.");
      return source;
    }
    internal static void Relink(PadAssignment sample,SourceSample replacement,LibraryItem item) {
      if(String.IsNullOrEmpty(sample.SourceHash)||!String.Equals(sample.SourceHash,replacement.Hash,StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Relink requires the original sample bytes. Use sample replacement for a different recording.");
      sample.AssetId=item.Id;
      sample.SourcePath=replacement.Path;
      sample.Asset=null;
    }
    internal static LibraryItem[] Candidates(LibraryIndex index,LibraryQuery query,CancellationToken token,int seed){
      var random=new Random(seed);var items=new List<LibraryItem>(2048);
      int count,offset=0,seen=0;
      query=query.Copy();query.Format=".wav";query.Missing=false;
      do{
        token.ThrowIfCancellationRequested();
        var rows=index.Search(query,offset,256,out count);
        foreach(var item in rows.Where(r=>!r.Missing&&r.Size<=WaveFile.MaxBytes)){
          int slot=random.Next(++seen);
          if(items.Count<2048)items.Add(item);else if(slot<2048)items[slot]=item;
        }
        offset+=rows.Length;if(rows.Length==0)break;
      }while(offset<count);
      return items.ToArray();
    }
    internal static double MatchGain(WaveFile wave){
      double sum=0,peak=0;int count=0;
      foreach(float v in wave.Samples){
        if(Math.Abs(v)<.001)continue;
        sum+=v*v;peak=Math.Max(peak,Math.Abs(v));count++;
      }
      if(count==0)return 0;
      // Active-sample RMS target of -18 dBFS with 1 dB peak headroom.
      return Math.Max(-60,Math.Min(24,Math.Min(-18-10*Math.Log10(sum/count),-1-20*Math.Log10(peak))));
    }
    internal static SonusKit Generate(SonusKit kit,LibraryItem[] assets,int seed,bool categories,int single,bool normalize,bool trim,CancellationToken token,bool match=false,string[] layout=null){
      var result=kit.Copy();result.Seed=seed;
      var random=new Random(seed);
      var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach(var pad in kit.Pads.Where((p,i)=>p.Locked||single>=0&&i!=single).SelectMany(p=>p.Samples())){
        if(!String.IsNullOrEmpty(pad.SourceHash))used.Add(pad.SourceHash);
        if(!String.IsNullOrEmpty(pad.SourcePath))used.Add(pad.SourcePath);
      }
      string[] pattern=layout??new[]{"Kick","Snare","Hat","Clap","Percussion","Hat","Bass","FX"};
      var pool=assets.OrderBy(a=>a.Path,StringComparer.OrdinalIgnoreCase).ToArray();
      for(int i=0;i<result.Pads.Count;i++){
        token.ThrowIfCancellationRequested();
        if(result.Pads[i].Locked||single>=0&&i!=single)continue;
        var order=pool.Select(a=>new{Item=a,Choice=random.Next(),Preferred=categories&&a.Category==pattern[i%pattern.Length]})
          .Where(a=>!used.Contains(a.Item.Path))
          .OrderByDescending(a=>a.Preferred).ThenBy(a=>a.Choice);
        PadAssignment assignment=null;
        foreach(var candidate in order){
          used.Add(candidate.Item.Path);
          try{
            var source=SourceSample.Open(candidate.Item.Path,token);
            if(!used.Add(source.Hash))continue;
            assignment=Assign(candidate.Item,new SampleRecipe{Normalize=normalize&&!match,Gain=match?MatchGain(source.Wave):0,Silence=trim ? .008 : 0});
            assignment.SourceHash=source.Hash;
            break;
          }catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        result.Pads[i]=assignment??new PadAssignment();
      }
      result.RefreshSchema();
      return result;
    }
    internal static int[] Notes(SonusKit kit,ControllerProfile profile){
      return profile.Pads.Take(kit.Pads.Count).Select(p=>p.Note).ToArray();
    }
    internal static int[] Channels(SonusKit kit,ControllerProfile profile){
      return profile.Pads.Take(kit.Pads.Count).Select(p=>p.Channel).ToArray();
    }
    static ZipArchiveEntry PortableEntry(ZipArchive archive,string path){
      var entry=archive.CreateEntry(path);
      entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
      return entry;
    }
    internal static void WritePackage(SonusKit source,ControllerProfile profile,LibraryIndex index,string output,CancellationToken token){
      source.Validate();
      var manifest=source.Copy();manifest.ExportNotes=Notes(source,profile);manifest.ExportChannels=Channels(source,profile);
      var assignments=source.Pads.SelectMany(p=>p.Samples()).Zip(manifest.Pads.SelectMany(p=>p.Samples()),Tuple.Create);
      SampleStore.Atomic(output,stream=>{
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true)){
          var seen=new Dictionary<string,string>();
          long bytes=0;
          foreach(var pair in assignments){
            token.ThrowIfCancellationRequested();var pad=pair.Item1;if(!pad.HasSample)continue;
            var asset=Source(pad,index,token);
            string name;
            if(!seen.TryGetValue(asset.Hash,out name)){
              name="assets/"+asset.Hash.ToLowerInvariant()+".wav";seen.Add(asset.Hash,name);
              using(var entry=PortableEntry(zip,name).Open())using(var original=new FileStream(asset.Path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                bytes+=original.Length;
                if(bytes>512L*1024*1024)throw new InvalidDataException("The kit exceeds its 512 MiB asset budget.");
                if(SampleStore.Hash(original,token)!=asset.Hash)throw new IOException("Source changed during kit packaging.");
                original.Position=0;var buffer=new byte[65536];int size;
                while((size=original.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();entry.Write(buffer,0,size);}
              }
            }
            var mapped=pair.Item2;mapped.AssetId=null;mapped.SourcePath=null;mapped.Asset=name;mapped.SourceHash=asset.Hash;
          }
          using(var writer=new StreamWriter(PortableEntry(zip,"kit.json").Open(),Encoding.UTF8))
            writer.Write(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(manifest));
        }
      },false,token);
    }
    internal static SonusKit ReadPackage(string path,CancellationToken token,string storage=null){
      string root=storage??Path.Combine(Root,"Assets");
      using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
      using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
        var entry=zip.GetEntry("kit.json");
        if(entry==null||entry.Length>1024*1024||zip.Entries.Count>1+64*(1+PadAssignment.MaximumLayers)||
          zip.Entries.Select(item=>item.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=zip.Entries.Count)
          throw new InvalidDataException("Invalid Session Deck kit package.");
        SonusKit kit;
        using(var reader=new StreamReader(entry.Open(),Encoding.UTF8)){
          var text=new char[1024*1024+1];int count=reader.ReadBlock(text,0,text.Length);
          if(count==text.Length)throw new InvalidDataException("Kit manifest exceeds 1 MiB.");
          kit=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<SonusKit>(new string(text,0,count));
        }
        if(kit==null)throw new InvalidDataException("Missing kit manifest.");
        kit.Validate();
        var extracted=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long bytes=0;
        if(kit.Schema==1&&zip.Entries.Count>65)throw new InvalidDataException("Too many assets for a schema 1 kit.");
        foreach(var pad in kit.Pads.SelectMany(p=>p.Samples())){
          token.ThrowIfCancellationRequested();pad.SourcePath=null;pad.AssetId=null;
          if(String.IsNullOrEmpty(pad.Asset))continue;
          if(String.IsNullOrEmpty(pad.SourceHash)||!System.Text.RegularExpressions.Regex.IsMatch(pad.SourceHash,@"\A[0-9A-F]{64}\z")||
            pad.Asset!="assets/"+pad.SourceHash.ToLowerInvariant()+".wav")throw new InvalidDataException("Invalid portable kit asset reference.");
          var asset=zip.GetEntry(pad.Asset);
          if(asset==null||asset.Length>WaveFile.MaxBytes)throw new InvalidDataException("Missing or oversized kit asset.");
          string output=Path.Combine(root,Path.GetFileName(pad.Asset));
          if(extracted.Add(output)){
            bytes+=asset.Length;if(bytes>512L*1024*1024)throw new InvalidDataException("The kit exceeds its 512 MiB asset budget.");
            if(!File.Exists(output))SampleStore.Atomic(output,target=>{
              using(var source=asset.Open())
              using(var digest=System.Security.Cryptography.SHA256.Create()){
                var buffer=new byte[65536];int size;long written=0;
                while((size=source.Read(buffer,0,buffer.Length))>0){
                  token.ThrowIfCancellationRequested();written+=size;if(written>asset.Length)throw new InvalidDataException("Invalid kit asset length.");
                  digest.TransformBlock(buffer,0,size,buffer,0);target.Write(buffer,0,size);
                }
                digest.TransformFinalBlock(new byte[0],0,0);
                if(written!=asset.Length||BitConverter.ToString(digest.Hash).Replace("-","")!=pad.SourceHash)
                  throw new InvalidDataException("Portable kit asset failed hash verification.");
              }
            },false,token);
          }
          if(SampleStore.HashFile(output,token)!=pad.SourceHash)throw new InvalidDataException("Portable kit asset failed hash verification.");
          pad.SourcePath=output;
        }
        return kit;
      }
    }
    internal static void Universal(SonusKit kit,ControllerProfile profile,LibraryIndex index,string folder,bool sfz,bool midi,CancellationToken token,string destination=null){
      kit.Validate();
      folder=Path.GetFullPath(folder);
      Core.CheckOutput(folder);
      if(Directory.Exists(folder)||File.Exists(folder))throw new IOException("Choose a new kit folder. The destination already exists.");
      if(!kit.Pads.SelectMany(p=>p.Samples()).Any(s=>s.HasSample))throw new IOException("Assign a sample before exporting a kit.");
      string stage=Path.Combine(Path.GetDirectoryName(folder),".sonus-kit-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(stage);
      try{
        var manifest=kit.Copy();manifest.ExportNotes=Notes(kit,profile);manifest.ExportChannels=Channels(kit,profile);
        var opcodes=new List<string>();var pattern=new List<Tuple<int,int,int>>();
        var mapping=new List<string>();
        for(int i=0;i<kit.Pads.Count;i++){
          token.ThrowIfCancellationRequested();
          var pad=kit.Pads[i];var row=manifest.Pads[i];
          int note=manifest.ExportNotes[i],channel=manifest.ExportChannels[i];
          int firstVelocity=Enumerable.Range(1,127).FirstOrDefault(v=>pad.AtVelocity(v).HasSample);
          if(firstVelocity>0)pattern.Add(Tuple.Create(note,channel,pad.AtVelocity(96).HasSample?96:firstVelocity));
          var samples=pad.Samples().Zip(row.Samples(),Tuple.Create).ToArray();
          for(int j=0;j<samples.Length;j++){
            var sample=samples[j].Item1;var mapped=samples[j].Item2;
            mapped.SourcePath=null;mapped.AssetId=null;mapped.Asset=null;
            if(!sample.HasSample)continue;
            var source=Source(sample,index,token);
            var wave=SampleDsp.Render(source.Wave,sample.Recipe,token);
            string safe=new string((sample.Label??"Pad").Where(c=>c<128&&(Char.IsLetterOrDigit(c)||c=='-'||c=='_')).Take(38).ToArray());
            string prefix=j==0?"-":"_L"+j.ToString(CultureInfo.InvariantCulture)+"-";
            string filename=String.Format(CultureInfo.InvariantCulture,"{0:00}{1}{2}.wav",i+1,prefix,safe==""?"Pad":safe);
            SampleStore.Export(Path.Combine(stage,filename),wave,sample.Recipe,token);
            mapped.Asset=filename;mapped.SourceHash=SampleStore.HashFile(Path.Combine(stage,filename),token);
            mapped.Recipe=new SampleRecipe{LoopStart=sample.Recipe.LoopStart,LoopEnd=sample.Recipe.LoopEnd};
            string loop=pad.Mode=="One-shot"?"one_shot":pad.Mode=="Loop"?"loop_continuous":pad.Mode=="Gated"&&sample.Recipe.LoopEnd>sample.Recipe.LoopStart?"loop_sustain":"no_loop";
            string region=String.Format(CultureInfo.InvariantCulture,"<region> sample={0} key={1} lochan={2} hichan={2} loop_mode={3} volume={4:0.###} pan={5:0.###} tune={6:0} ampeg_attack={7:0.###} ampeg_release={8:0.###}",
              filename,note,channel,loop,pad.Gain,pad.Pan*100,pad.Pitch*100,pad.Attack/1000d,pad.Release/1000d);
            if(pad.Choke>0)region+=" group="+pad.Choke+" off_by="+pad.Choke;
            if(pad.Mode=="Loop"||loop=="loop_sustain"){
              int a=sample.Recipe.LoopEnd>sample.Recipe.LoopStart?(int)(wave.Frames*sample.Recipe.LoopStart):0;
              int b=sample.Recipe.LoopEnd>sample.Recipe.LoopStart?(int)(wave.Frames*sample.Recipe.LoopEnd):wave.Frames;
              region+=" loop_start="+a+" loop_end="+Math.Max(a,b-1);
            }
            for(int low=1;low<=127;low++){
              if(pad.AtVelocity(low)!=sample)continue;
              int high=low;
              while(high<127&&pad.AtVelocity(high+1)==sample)high++;
              opcodes.Add(region+" lovel="+low.ToString(CultureInfo.InvariantCulture)+" hivel="+high.ToString(CultureInfo.InvariantCulture));
              mapping.Add(String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5},{6},{7},{8},{9:0.###},{10:0.###},{11:0.###},{12}",
                i+1,i/profile.BankSize+1,i%profile.BankSize+1,note,channel,low,high,filename,pad.Mode,pad.Gain,pad.Pan,pad.Pitch,pad.Choke));
              low=high;
            }
          }
        }
        SampleStore.SaveJson(Path.Combine(stage,"kit.json"),manifest,false);
        if(sfz)File.WriteAllLines(Path.Combine(stage,"kit.sfz"),opcodes,new UTF8Encoding(false));
        if(midi&&pattern.Count>0)WriteMIDI(Path.Combine(stage,"audition.mid"),pattern);
        KitInterchange.Write(stage,destination??KitInterchange.Destinations[0],mapping);
        token.ThrowIfCancellationRequested();Directory.Move(stage,folder);
      }finally{
        if(Directory.Exists(stage)){foreach(var file in Directory.EnumerateFiles(stage))File.Delete(file);Directory.Delete(stage);}
      }
    }
    static void WriteMIDI(string path,List<Tuple<int,int,int>> pads){
      var track=new List<byte>();
      track.AddRange(new byte[]{0,0xff,0x51,3,0x07,0xa1,0x20});
      foreach(var pad in pads){
        track.AddRange(new[]{(byte)0,(byte)(0x90+pad.Item2-1),(byte)pad.Item1,(byte)pad.Item3});
        track.AddRange(new[]{(byte)120,(byte)(0x80+pad.Item2-1),(byte)pad.Item1,(byte)0});
      }
      track.AddRange(new byte[]{0,0xff,0x2f,0});
      using(var outFile=File.Create(path)){
        var header=new byte[]{77,84,104,100,0,0,0,6,0,0,0,1,1,224,77,84,114,107,
          (byte)(track.Count>>24),(byte)(track.Count>>16),(byte)(track.Count>>8),(byte)track.Count};
        outFile.Write(header,0,header.Length);outFile.Write(track.ToArray(),0,track.Count);
      }
    }
  }
}
