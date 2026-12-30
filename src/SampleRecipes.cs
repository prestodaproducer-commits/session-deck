// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace Sonus {
  public sealed class WarpAnchor {
    public double Source {get;set;}
    public double Target {get;set;}
  }
  public sealed class SampleRecipe {
    public int Schema {get;set;}
    public double Start {get;set;}
    public double End {get;set;}
    public double Gain {get;set;}
    public double FadeIn {get;set;}
    public double FadeOut {get;set;}
    public double LoopStart {get;set;}
    public double LoopEnd {get;set;}
    public double Silence {get;set;}
    public bool Reverse {get;set;}
    public bool Normalize {get;set;}
    public int OutputRate {get;set;}
    public int Channels {get;set;}
    public int[] Order {get;set;}
    public List<double> Chops {get;set;}
    public List<WarpAnchor> Anchors {get;set;}
    public double SourceBpm {get;set;}
    public double TargetBpm {get;set;}
    public double Pitch {get;set;}
    public bool Repitch {get;set;}
    public SampleRecipe(){Schema=1;End=1;Chops=new List<double>();Anchors=new List<WarpAnchor>();}
    internal SampleRecipe Copy(){return Core.Json.Deserialize<SampleRecipe>(Core.Json.Serialize(this));}
    internal void Validate(){
      if(Schema!=1||!(Start>=0&&End>Start&&End<=1)||!(Gain>=-60&&Gain<=24)||
        !(FadeIn>=0&&FadeIn<=1&&FadeOut>=0&&FadeOut<=1)||
        !(LoopStart>=0&&LoopEnd>=LoopStart&&LoopEnd<=1)||!(Silence>=0&&Silence<=1)||
        (OutputRate!=0&&(OutputRate<8000||OutputRate>192000))||Channels<0||Channels>2||!(Pitch>=-24&&Pitch<=24)||
        !ValidBpm(SourceBpm)||!ValidBpm(TargetBpm)||Chops==null||Chops.Count>63||
        (Order!=null&&(Order.Length<1||Order.Length>64||Order.Any(i=>i<0||i>=SampleDsp.ChopBoundaries(this).Length-1)))||Chops.Any(x=>!(x>0&&x<1))||!Ascending(Chops)||Anchors==null||Anchors.Count>63||
        Anchors.Any(a=>a==null||!(a.Source>0&&a.Source<1&&a.Target>0&&a.Target<1))||
        !Ascending(Anchors.Select(a=>a.Source))||!Ascending(Anchors.Select(a=>a.Target)))
        throw new InvalidDataException("The sample recipe contains invalid parameters or crossing markers.");
    }
    static bool ValidBpm(double bpm){return bpm==0||bpm>=20&&bpm<=400;}
    static bool Ascending(IEnumerable<double> values){double before=0;foreach(double d in values){if(d<=before)return false;before=d;}return true;}
  }
  public sealed class SampleHistory {
    public string SourceHash {get;set;}
    public int Index {get;set;}
    public List<SampleRecipe> Revisions {get;set;}
    public SampleHistory(){Revisions=new List<SampleRecipe>{new SampleRecipe()};}
    internal SampleRecipe Current {get{return Revisions[Index];}}
    internal void Commit(SampleRecipe recipe){
      recipe.Validate();
      if(Core.Json.Serialize(Current)==Core.Json.Serialize(recipe))return;
      Revisions.RemoveRange(Index+1,Revisions.Count-Index-1);
      Revisions.Add(recipe);if(Revisions.Count>32)Revisions.RemoveAt(0);
      Index=Revisions.Count-1;
    }
    internal static SampleHistory Load(string path,string hash){
      if(!File.Exists(path))return new SampleHistory{SourceHash=hash};
      var history=SampleStore.ReadJson<SampleHistory>(path);
      if(history==null||history.SourceHash!=hash||history.Revisions==null||history.Revisions.Count==0||
        history.Revisions.Count>32||history.Index<0||history.Index>=history.Revisions.Count)
        throw new InvalidDataException("The saved history does not match the selected source or variation.");
      foreach(var revision in history.Revisions){if(revision==null)throw new InvalidDataException("Missing edit revision.");revision.Validate();}
      return history;
    }
  }
  internal sealed class SourceSample {
    internal string Path, Hash;
    internal long Size;
    internal WaveFile Wave;
    internal static SourceSample Open(string path,CancellationToken token){
      using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
      using(var reader=new BinaryReader(file)){
        if(file.Length>WaveFile.MaxBytes)throw new InvalidDataException("PCM WAV exceeds 32 MiB.");
        string hash=SampleStore.Hash(file,token);file.Position=0;
        return new SourceSample{Path=path,Hash=hash,Size=file.Length,Wave=WaveFile.Read(reader,token)};
      }
    }
  }
  internal static class SampleStore {
    internal static readonly string Root=Path.Combine(Core.UserData,"SampleLab");
    internal static string Hash(Stream stream,CancellationToken token){
      using(var digest=SHA256.Create()){
        var chunk=new byte[65536];int n;
        while((n=stream.Read(chunk,0,chunk.Length))>0){token.ThrowIfCancellationRequested();digest.TransformBlock(chunk,0,n,chunk,0);}
        digest.TransformFinalBlock(new byte[0],0,0);return BitConverter.ToString(digest.Hash).Replace("-","");
      }
    }
    internal static string HashFile(string path,CancellationToken token){
      using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))return Hash(stream,token);
    }
    internal static T ReadJson<T>(string path){
      using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
      using(var reader=new StreamReader(file)){
        if(file.Length>4*1024*1024)throw new InvalidDataException("Session Deck metadata exceeds 4 MiB.");
        return new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=4194304}.Deserialize<T>(reader.ReadToEnd());
      }
    }
    internal static void Atomic(string path,Action<Stream> write,bool replace,CancellationToken token){
      path=Path.GetFullPath(path);
      Core.CheckOutput(path,replace);
      string folder=Path.GetDirectoryName(path);Directory.CreateDirectory(folder);
      string temporary=Path.Combine(folder,".sonus-"+Guid.NewGuid().ToString("N")+".tmp");
      try{
        token.ThrowIfCancellationRequested();
        using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
          write(file);token.ThrowIfCancellationRequested();file.Flush(true);
        }
        token.ThrowIfCancellationRequested();
        if(replace&&File.Exists(path))File.Replace(temporary,path,null);
        else File.Move(temporary,path);
      }finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    internal static void SaveJson(string path,object data,bool replace=true){
      string json=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=4194304}.Serialize(data);
      if(System.Text.Encoding.UTF8.GetByteCount(json)>4194300)throw new InvalidDataException("Metadata exceeds the project size limit.");
      Atomic(path,s=>{using(var writer=new StreamWriter(s,System.Text.Encoding.UTF8,4096,true))writer.Write(json);},replace,CancellationToken.None);
    }
    internal static string ValidName(string name){
      if(String.IsNullOrWhiteSpace(name)||name.Length>64||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith(".")||
        name.EndsWith(" ")||System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        throw new ArgumentException("Enter a valid Windows name, up to 64 characters.");
      return name;
    }
    internal static void Export(string path,WaveFile wave,SampleRecipe recipe,CancellationToken token){
      int first=recipe.LoopEnd>recipe.LoopStart?(int)(recipe.LoopStart*wave.Frames):-1;
      int last=recipe.LoopEnd>recipe.LoopStart?(int)(recipe.LoopEnd*wave.Frames):-1;
      Atomic(path,stream=>wave.Write(stream,first,last,token),false,token);
    }
    static readonly object CacheLock=new object();
    internal static string RenderCopy(SourceSample asset,SampleRecipe recipe,CancellationToken token){
      var json=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(recipe);
      string hash;
      using(var stream=new MemoryStream(System.Text.Encoding.UTF8.GetBytes("pcm16-v2:"+asset.Hash+":"+json)))hash=Hash(stream,token);
      string folder=Path.Combine(Root,"Cache");
      string path=Path.Combine(folder,hash+".wav");
      if(File.Exists(path))return path;
      var wave=SampleDsp.Render(asset.Wave,recipe,token);
      lock(CacheLock){if(!File.Exists(path))Export(path,wave,recipe,token);}
      return path;
    }
    internal static int PruneCache(){
      lock(CacheLock){
        var entries=new DirectoryInfo(Path.Combine(Root,"Cache"));
        if(!entries.Exists)return 0;
        int removed=0;long retained=0;
        foreach(var file in entries.GetFiles("*.wav").OrderByDescending(x=>x.LastWriteTimeUtc)){
          retained+=file.Length;
          if(retained<=256L*1024*1024&&file.LastWriteTimeUtc>DateTime.UtcNow.AddDays(-30))continue;
          try{file.Delete();removed++;}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return removed;
      }
    }
  }
}
