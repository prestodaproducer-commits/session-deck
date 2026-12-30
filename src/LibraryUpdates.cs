// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sonus {
  internal sealed partial class LibraryIndex {
    internal string Status(){
      var locations=Locations();
      using(var db=Open())return locations.Length+" sample locations · "+locations.Count(l=>l.Enabled&&l.Resolve()==null)+
        " offline · "+db.Scalar("SELECT COUNT(*) FROM assets WHERE missing=0")+" indexed";
    }
    internal static bool Overlaps(LibraryLocation a,LibraryLocation b){
      if(!String.IsNullOrEmpty(a.Volume)&&!String.IsNullOrEmpty(b.Volume)&&!String.Equals(a.Volume,b.Volume,StringComparison.OrdinalIgnoreCase))return false;
      string left=(a.Resolve()??a.Path).TrimEnd('\\')+"\\",right=(b.Resolve()??b.Path).TrimEnd('\\')+"\\";
      return left.StartsWith(right,StringComparison.OrdinalIgnoreCase)||right.StartsWith(left,StringComparison.OrdinalIgnoreCase);
    }
    // Preserve the asset ID and annotations on a witnessed same-folder-tree rename.
    // Never move or rename an audio file here.
    internal void ObserveRename(LibraryLocation l,string before,string after,CancellationToken token){
      if(!l.Enabled||!File.Exists(after)||File.Exists(before)||!Formats.Contains(Path.GetExtension(after).ToLowerInvariant()))return;
      string root=l.Resolve();
      if(root==null)return;
      root=root.TrimEnd('\\')+"\\";
      if(!before.StartsWith(root,StringComparison.OrdinalIgnoreCase)||!after.StartsWith(root,StringComparison.OrdinalIgnoreCase))return;
      string rel=after.Substring(root.Length);
      var parts=rel.Split('\\');
      if(parts.Length>1&&!l.Recursive||(l.Exclusions??"").Split(';').Any(x=>x.Trim().Length!=0&&
        (parts.Contains(x.Trim(),StringComparer.OrdinalIgnoreCase)||rel.Equals(x.Trim(),StringComparison.OrdinalIgnoreCase)||rel.StartsWith(x.Trim()+"\\",StringComparison.OrdinalIgnoreCase))))return;
      var info=new FileInfo(after);
      ScanGate.Wait(token);
      try{
        using(var db=Open())db.Run(@"UPDATE OR IGNORE assets SET rel=?1,path=?2,name=?3,format=?4 WHERE location=?5 AND rel=?6 AND size=?7 AND modified=?8",
          rel,after,info.Name,info.Extension.ToLowerInvariant(),l.Id,before.Substring(root.Length),info.Length,info.LastWriteTimeUtc.Ticks);
      }finally{ScanGate.Release();}
    }
  }
  // File change notifications are hints. Reconcile with the normal resumable scanner,
  // limited to dirty locations. Keep full manual refresh for offline or remote volumes.
  internal sealed class LibraryUpdates : IDisposable {
    readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
    readonly object gate=new object();
    readonly HashSet<string> dirty=new HashSet<string>();
    readonly List<Tuple<string,string,string>> moves=new List<Tuple<string,string,string>>();
    DateTime last;
    internal void Watch(IEnumerable<LibraryLocation> locations,bool tools=false){
      Dispose();
      foreach(var loc in locations.Where(l=>l.Enabled).Take(24)){
        try{
          string path=loc.Resolve();
          if(path==null||path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed||!Core.FolderAllowed(path))continue;
          var w=new FileSystemWatcher(path){
            IncludeSubdirectories=loc.Recursive,
            NotifyFilter=NotifyFilters.DirectoryName | NotifyFilters.FileName |
                         NotifyFilters.Size | NotifyFilters.LastWrite
          };
          watchers.Add(w);
          bool Relevant(string file){
            if(!tools)return true;
            return new[]{".exe",".fwsc",".dll",".clap",".vst3"}.Contains(Path.GetExtension(file),StringComparer.OrdinalIgnoreCase);
          }
          FileSystemEventHandler hint=(s,e)=>{if(Relevant(e.FullPath))Notify(loc.Id,null,null);};
          w.Created+=hint;
          w.Deleted+=hint;
          w.Changed+=hint;
          w.Renamed+=(s,e)=>{
            if(Relevant(e.FullPath)||Relevant(e.OldFullPath))
              Notify(loc.Id,e.OldFullPath,e.FullPath);
          };
          w.Error+=(s,e)=>Notify(loc.Id,null,null);
          w.EnableRaisingEvents=true;
        }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is InvalidOperationException){}
      }
    }
    internal void Notify(string id,string before,string after){
      lock(gate){
        // Even when the rename queue fills, the next scan still checks this location.
        last=DateTime.UtcNow;
        dirty.Add(id);
        if(before!=null&&moves.Count<512)moves.Add(Tuple.Create(id,before,after));
      }
    }
    internal bool Ready {get{lock(gate)return dirty.Count!=0&&(DateTime.UtcNow-last).TotalSeconds>=2;}}
    internal string[] Drain(out Tuple<string,string,string>[] renames){
      lock(gate){
        renames=moves.ToArray();
        moves.Clear();
        var paths=dirty.ToArray();
        dirty.Clear();
        return paths;
      }
    }
    public void Dispose(){foreach(var w in watchers)w.Dispose();watchers.Clear();}
  }
}
