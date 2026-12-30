// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Sonus {
  public sealed class PortableLibrary {
    public int Schema {get;set;}
    public PortableSampleMetadata[] Samples {get;set;}
  }

  public sealed class PortableSampleMetadata {
    public string Relative {get;set;}
    public string Sha256 {get;set;}
    public string Tags {get;set;}
    public string Collection {get;set;}
    public string Category {get;set;}
    public string Color {get;set;}
    public string Key {get;set;}
    public int Rating {get;set;}
    public bool Favorite {get;set;}
    public double Bpm {get;set;}
  }

  internal sealed partial class LibraryIndex {
    const int TransferBytes=4*1024*1024,TransferRows=10000;
    static readonly Regex ContentDigest=new Regex(@"\A[0-9a-fA-F]{64}\z");

    internal int ExportMetadata(LibraryLocation location,string destination,CancellationToken token){
      var data=new List<PortableSampleMetadata>();
      using(var db=Open()){
        var annotated=db.Rows("SELECT "+Columns+",a.rel FROM assets a JOIN locations l ON a.location=l.id WHERE a.location=?1 AND "+
          "(a.favorite=1 OR a.tags<>'' OR a.collection<>'' OR a.color<>'' OR a.rating>0 OR a.bpm>0 OR a.musicalkey<>'') ORDER BY a.rel LIMIT "+(TransferRows+1),location.Id);
        if(annotated.Count>TransferRows)throw new InvalidDataException("This folder exceeds the 10,000 annotated-sample export limit.");
        foreach(var row in annotated){
          token.ThrowIfCancellationRequested();
          var item=Item(row);
          string hash=item.Hash;
          if(!item.Missing&&File.Exists(item.Path))hash=SampleStore.HashFile(item.Path,token);
          if(!ContentDigest.IsMatch(hash??""))continue;
          data.Add(new PortableSampleMetadata{Relative=row[23],Sha256=hash,Tags=item.Tags,Collection=item.Collection,Category=item.Category,
            Color=item.Color,Key=item.Key,Rating=item.Rating,Favorite=item.Favorite,Bpm=item.Bpm});
        }
      }
      string json=Core.Json.Serialize(new PortableLibrary{Schema=1,Samples=data.ToArray()});
      if(Encoding.UTF8.GetByteCount(json)>TransferBytes)throw new InvalidDataException("Portable metadata exceeds 4 MiB.");
      SampleStore.Atomic(destination,stream=>{
        using(var writer=new StreamWriter(stream,new UTF8Encoding(false),1024,true))writer.Write(json);
      },false,token);
      return data.Count;
    }

    internal Tuple<int,int> ImportMetadata(LibraryLocation location,string source,CancellationToken token){
      var portable=Core.Json.Deserialize<PortableLibrary>(PortableSettings.Read(source,TransferBytes));
      if(portable?.Schema!=1||portable.Samples==null||portable.Samples.Length>TransferRows)
        throw new InvalidDataException("Unsupported portable library metadata.");
      var identities=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach(var row in portable.Samples){
        if(row==null||String.IsNullOrEmpty(row.Relative)||row.Relative.Length>1024||row.Relative.Split('\\').Any(part=>
          String.IsNullOrWhiteSpace(part)||part=="."||part==".."||part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)||
          !identities.Add(row.Relative)||!ContentDigest.IsMatch(row.Sha256??"")||row.Rating<0||row.Rating>5||
          !(row.Bpm>=0&&row.Bpm<=400)||new[]{row.Tags,row.Collection,row.Color,row.Key,row.Category}.Any(field=>field!=null&&(field.Length>4096||field.IndexOf('\0')>=0)))
          throw new InvalidDataException("Portable metadata has a duplicate path or invalid annotation.");
      }
      var matched=new List<Tuple<PortableSampleMetadata,string,string,long,long>>();
      var used=new HashSet<string>();
      int applied=0;
      using(var db=Open()){
        foreach(var row in portable.Samples){
          token.ThrowIfCancellationRequested();
          var existing=db.Rows("SELECT id,path,rel FROM assets WHERE location=?1 AND rel=?2 COLLATE NOCASE AND missing=0",location.Id,row.Relative).SingleOrDefault();
          var file=MatchFile(existing,row.Sha256,token);
          if(file==null){
            var known=db.Rows("SELECT id,path,rel FROM assets WHERE location=?1 AND hash=?2 AND missing=0 LIMIT 2",location.Id,row.Sha256.ToUpperInvariant());
            if(known.Count!=1||identities.Contains(known[0][2]))continue;
            existing=known[0];file=MatchFile(existing,row.Sha256,token);
          }
          if(file==null||!used.Add(existing[0]))continue;
          matched.Add(Tuple.Create(row,existing[0],existing[2],file.Length,file.LastWriteTimeUtc.Ticks));
        }
        ScanTransaction(db,()=>{
          foreach(var match in matched){
            token.ThrowIfCancellationRequested();
            var row=match.Item1;
            db.Run(@"UPDATE assets SET favorite=?1,tags=?2,collection=?3,color=?4,rating=?5,bpm=?6,musicalkey=?7,category=?8,hash=?9
              WHERE id=?10 AND location=?11 AND rel=?12 COLLATE NOCASE AND size=?13 AND modified=?14 AND missing=0",
              row.Favorite?1:0,row.Tags,row.Collection,row.Color,row.Rating,row.Bpm,row.Key,row.Category,row.Sha256.ToUpperInvariant(),
              match.Item2,location.Id,match.Item3,match.Item4,match.Item5);
            if(db.Scalar("SELECT changes()")=="1")applied++;
          }
        });
      }
      return Tuple.Create(applied,portable.Samples.Length-applied);
    }

    static FileInfo MatchFile(string[] item,string hash,CancellationToken token){
      if(item==null||!File.Exists(item[1]))return null;
      var file=new FileInfo(item[1]);
      long length=file.Length,ticks=file.LastWriteTimeUtc.Ticks;
      if(!String.Equals(SampleStore.HashFile(file.FullName,token),hash,StringComparison.OrdinalIgnoreCase))return null;
      file.Refresh();
      return file.Exists&&file.Length==length&&file.LastWriteTimeUtc.Ticks==ticks?file:null;
    }
  }
}
