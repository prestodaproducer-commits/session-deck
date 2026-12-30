// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Sonus {
  public sealed class LabProject {
    public string Format="SessionDeck.Lab.1",Name="Untitled",Active;
    public List<EditState> Sources=new List<EditState>();
    public SonusKit Kit=SonusKit.Empty(16);
    public int Pad;
    public ControllerProfile Controller;
    public ProductionSession Session;
    public string[] Queue=new string[0];
    internal IEnumerable<PadAssignment> Samples(){return Kit.Pads.SelectMany(x=>x.Samples()).Where(x=>x.HasSample);}
    internal IEnumerable<Tuple<string,string>> Assets(){
      return Sources.Select(s=>Tuple.Create(s.Path,s.Hash)).Concat(Samples().Select(x=>Tuple.Create(x.SourcePath,x.SourceHash)));
    }
    internal void Validate(){
      if(Format!="SessionDeck.Lab.1"||String.IsNullOrWhiteSpace(Name)||Kit==null||Sources==null||Queue==null)throw new InvalidDataException("Invalid Lab project.");
      Kit.Validate();Controller?.Validate();Session?.Validate();
      var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach(var e in Sources){
        if(e==null||!paths.Add(e.Path)||e.Versions==null||!e.Versions.ContainsKey(e.Variation)||
          !(e.ZoomA>=0&&e.ZoomB<=1&&e.ZoomA<e.ZoomB&&e.Vertical>=.25&&e.Vertical<=16&&e.First>=0&&e.Last<=1&&e.First<=e.Last&&e.Cursor>=0&&e.Cursor<=1&&e.Step>0&&e.Step<=1&&e.Strength>=0&&e.Strength<=1&&e.Swing>=0&&e.Swing<=.48))
          throw new InvalidDataException("Invalid editor state.");
        foreach(var entry in e.Versions){
          SampleStore.ValidName(entry.Key);
          var h=entry.Value;
          if(h==null||h.SourceHash!=e.Hash||h.Revisions==null||h.Revisions.Count>32||h.Index<0||h.Index>=h.Revisions.Count)throw new InvalidDataException("Invalid project history.");
          foreach(var r in h.Revisions)r.Validate();
        }
      }
      if(Active!=null&&!paths.Contains(Active))throw new InvalidDataException("Missing active edit.");
      foreach(var pair in Assets()){
        if(String.IsNullOrEmpty(pair.Item1)||!Regex.IsMatch(pair.Item2??"",@"\A[A-F0-9]{64}\z"))throw new InvalidDataException("Missing sample identity. Reassign this pad.");
      }
      if(Pad<0||Pad>=Kit.Pads.Count)throw new InvalidDataException("Invalid current pad.");
    }
    internal void Replace(string path,string hash,string replacement){
      foreach(var e in Sources.Where(e=>e.Path==path&&e.Hash==hash)){
        if(Active==e.Path)Active=replacement;e.Path=replacement;
      }
      foreach(var p in Samples().Where(x=>x.SourcePath==path&&x.SourceHash==hash)){p.AssetId=null;p.Asset=null;p.SourcePath=replacement;}
    }
    internal void Relink(string prior,string hash,string next){
      if(SourceSample.Open(next,CancellationToken.None).Hash!=hash)throw new InvalidDataException("Choose the identical source WAV.");
      Replace(prior,hash,next);Validate();
    }
    internal void Pack(string target,CancellationToken token){
      Validate();
      var copy=Core.Json.Deserialize<LabProject>(Core.Json.Serialize(this));copy.Queue=new string[0];
      SampleStore.Atomic(target,file=>{
        using(var zip=new ZipArchive(file,ZipArchiveMode.Create,true)){
          var seen=new HashSet<string>();int ordinal=0;
          foreach(var a in Assets().Distinct()){
            token.ThrowIfCancellationRequested();
            string entry="audio/"+a.Item2+".wav";
            if(seen.Add(entry)){
              using(var source=File.OpenRead(a.Item1)){
                if(source.Length>WaveFile.MaxBytes||SampleStore.Hash(source,token)!=a.Item2)throw new IOException("Source changed. Relink before packing.");
                source.Position=0;using(var dst=zip.CreateEntry(entry,CompressionLevel.Fastest).Open())source.CopyTo(dst);
              }
            }
            copy.Replace(a.Item1,a.Item2,(ordinal++).ToString()+"-"+a.Item2);
          }
          using(var writer=new StreamWriter(zip.CreateEntry("project.json").Open(),new UTF8Encoding(false)))writer.Write(Core.Json.Serialize(copy));
        }
      },false,token);
    }
    static byte[] ReadEntry(ZipArchive zip,string name,int limit){
      var entry=zip.GetEntry(name);
      if(entry==null||entry.Length>limit)throw new InvalidDataException("Invalid project member.");
      using(var source=entry.Open())using(var dest=new MemoryStream()){
        int n;var buf=new byte[65536];
        while((n=source.Read(buf,0,buf.Length))>0){
          if(dest.Length+n>entry.Length)throw new InvalidDataException("Oversized member.");
          dest.Write(buf,0,n);
        }
        if(dest.Length!=entry.Length)throw new EndOfStreamException();
        return dest.ToArray();
      }
    }
    internal static LabProject Unpack(string file,CancellationToken token){
      using(var stream=File.OpenRead(file))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
        var p=Core.Json.Deserialize<LabProject>(Encoding.UTF8.GetString(ReadEntry(zip,"project.json",4194304)));
        p.Validate();p.Queue=new string[0];
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        foreach(var a in p.Assets().Distinct().ToArray()){
          token.ThrowIfCancellationRequested();
          var data=ReadEntry(zip,"audio/"+a.Item2+".wav",WaveFile.MaxBytes);
          total+=data.Length;if(total>2147483648L)throw new IOException("Portable audio exceeds the 2 GiB import budget.");
          using(var s=new MemoryStream(data)){
            if(SampleStore.Hash(s,token)!=a.Item2)throw new InvalidDataException("Portable sample checksum failed.");
            s.Position=0;WaveFile.Read(new BinaryReader(s),token);
          }
          var path=Path.Combine(SampleStore.Root,"ProjectAudio",a.Item2+".wav");
          if(!File.Exists(path))SampleStore.Atomic(path,s=>s.Write(data,0,data.Length),false,token);
          else if(SampleStore.HashFile(path,token)!=a.Item2)throw new InvalidDataException("Imported asset changed.");
          if(!paths.Add(path)){
            string alias=Path.Combine(SampleStore.Root,"ProjectAudio","Alias-"+Guid.NewGuid().ToString("N")+".wav");
            SampleStore.Atomic(alias,s=>s.Write(data,0,data.Length),false,token);path=alias;
          }
          p.Replace(a.Item1,a.Item2,path);
        }
        p.Validate();return p;
      }
    }
  }
}
