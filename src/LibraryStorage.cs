// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    Label contentStorageSummary;

    void ShowContentStorage(){
      contentStorageSummary=Line(ContentStorageStatus());
    }

    string ContentStorageStatus(){
      string root=Core.Library(prefs);
      if(root==null)return String.IsNullOrEmpty(prefs.VolumeId)
        ?"External library storage · Select a volume in Storage preferences"
        :"Selected library volume is offline · Reconnect it to restore access";
      try {
        var drive=new DriveInfo(root);
        string warning=drive.DriveType==DriveType.Removable?" · Test streaming before moving large instruments":"";
        if(drive.AvailableFreeSpace<LibraryCopy.Reserve(drive.TotalSize))warning+=" · Below 15% free";
        return "Library volume "+root+" · "+Core.Capacity(root)+warning;
      } catch(IOException){return "Library volume is unavailable";} catch(UnauthorizedAccessException){return "Library volume is inaccessible";}
    }

    void ContentStoragePreferences(){
      string system=Path.GetPathRoot(Environment.SystemDirectory);
      var volumes=DriveInfo.GetDrives().Where(drive=>drive.DriveType==DriveType.Fixed||drive.DriveType==DriveType.Removable)
        .Where(drive=>drive.IsReady&&!String.Equals(drive.Name,system,StringComparison.OrdinalIgnoreCase))
        .Select(drive=>new {Root=drive.Name,Id=Core.VolumeIdentity(drive.Name)}).Where(drive=>drive.Id!=null).ToArray();
      var labels=new[]{"Automatic (SONUS_LIBRARY)"}.Concat(volumes.Select(drive=>drive.Root+"  ·  "+new DriveInfo(drive.Root).VolumeLabel)).ToList();
      int index=Array.FindIndex(volumes,drive=>String.Equals(drive.Id,prefs.VolumeId,StringComparison.OrdinalIgnoreCase))+1;
      bool offline=index==0&&!String.IsNullOrEmpty(prefs.VolumeId);
      if(offline){index=labels.Count;labels.Add("Keep selected volume (offline)");}
      var selection=Options(labels.ToArray(),index);
      FormFields("Content storage",()=>{
        var selected=selection.SelectedIndex;
        if(selected<0)return;
        string identity=selected==0?null:selected<=volumes.Length?volumes[selected-1].Id:prefs.VolumeId;
        prefs.VolumeId=identity;
        Core.Save(prefs);
        Navigate(current=="Install Center"?"Install Center":"Sound Library");
      },FieldOf("Library volume",selection));
    }

    void CopyIndexedLibrary(){
      var locations=sampleIndex.Locations();
      var journals=LibraryCopy.Pending();
      var actions=new[]{"Copy a library folder","Resume a saved copy"};
      var action=Options(actions,0);
      var source=Options(locations.Select(location=>location.Path).ToArray(),0);
      var saved=Options(journals.Select(job=>job.Stage+" · "+job.Source.Path).ToArray(),0);
      FormFields("Copy or resume a sample library",()=>{
        LibraryCopy job;
        if(action.SelectedIndex==1){
          if(saved.SelectedIndex<0)throw new IOException("There are no saved copies to resume.");
          job=journals[saved.SelectedIndex];
        } else {
          if(source.SelectedIndex<0)throw new IOException("Add a sample library folder first.");
          string volume=Core.Library(prefs);
          if(volume==null)throw new IOException("Select and connect an external library volume.");
          string parent=ChooseFolder("Choose a destination folder on the library volume",volume);
          if(parent==null)return;
          var location=locations[source.SelectedIndex];
          var folder=location.Resolve();
          if(folder==null)throw new IOException("Reconnect the source sample library.");
          if(new DirectoryInfo(folder).Parent==null)throw new IOException("Choose a sample folder below the drive root.");
          string identity=Core.VolumeIdentity(volume);
          if(identity==null||!String.Equals(Core.VolumeIdentity(Path.GetPathRoot(parent)),identity,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a folder on the selected library volume.");
          string target=Path.Combine(parent,new DirectoryInfo(folder).Name);
          if(!Confirm("Copy "+folder+" to "+target+"? The source and index stay available while the copy is verified."))return;
          job=LibraryCopy.Create(location,target);
        }
        var progress=new Progress<string>(value=>{if(!IsDisposed&&current=="Sound Library")message.Text=value;});
        RunSampleJob("Checking library files and available capacity…",
          token=>job.Copy(token,progress),verified=>{
            message.Text="Verified copy at "+verified+". Open Library locations → Relink selected folder once you have checked playback.";
          });
      },FieldOf("Action",action),FieldOf("Sample library",source),FieldOf("Saved copy",saved));
    }
  }

  public sealed class LibraryCopy {
    public string Id {get;set;}
    public string Stage {get;set;}
    public LibraryLocation Source {get;set;}
    public LibraryLocation Destination {get;set;}
    public int Files {get;set;}
    public long Bytes {get;set;}
    static string testLedger;
    static string Ledger {get{return testLedger??Path.Combine(Core.UserData,"Library migrations");}}
    string Journal {get{return Path.Combine(Ledger,Id+".json");}}
    internal static long Reserve(long capacity){return (long)Math.Ceiling(capacity*0.15m);}

    internal static LibraryCopy[] Pending(){
      return Core.Children(Ledger).Where(path=>String.Equals(Path.GetExtension(path),".json",StringComparison.OrdinalIgnoreCase))
        .Select(path=>{
          try{return Core.Json.Deserialize<LibraryCopy>(File.ReadAllText(path));}
          catch(IOException){return null;}catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
        }).Where(job=>{
          Guid id;
          return job!=null&&Guid.TryParseExact(job.Id,"N",out id)&&job.Stage!="Verified"&&job.Source!=null&&job.Destination!=null;
        }).ToArray();
    }
    internal static LibraryCopy Create(LibraryLocation source,string target){
      if(Directory.Exists(target)||File.Exists(target))throw new IOException("The destination already exists. Choose a different folder.");
      Core.CheckOutput(target);
      var destination=LibraryLocation.From(target);
      if(String.IsNullOrEmpty(destination.Volume))throw new IOException("The destination requires a trackable Windows volume.");
      var job=new LibraryCopy {Id=Guid.NewGuid().ToString("N"),Source=source,Destination=destination,Stage="Queued"};
      Directory.CreateDirectory(Ledger);
      job.Save(false);
      return job;
    }

    void Save(bool replace){
      SampleStore.SaveJson(Journal,this,replace);
    }

    static void CheckPath(string path){
      for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
        if(dir.Exists&&dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked folders require vendor relocation: "+dir.FullName);
    }

    static IEnumerable<FileSystemInfo> Tree(DirectoryInfo root,CancellationToken token){
      foreach(var item in root.EnumerateFileSystemInfos()){
        token.ThrowIfCancellationRequested();
        if(item.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked content requires vendor relocation: "+item.FullName);
        yield return item;
        var directory=item as DirectoryInfo;
        if(directory!=null)foreach(var child in Tree(directory,token))yield return child;
      }
    }

    internal string Copy(CancellationToken token,IProgress<string> progress){
      return Copy(token,progress,HasCapacity);
    }

    static bool HasCapacity(string volume,long bytesToCopy){
      var drive=new DriveInfo(volume);
      return drive.AvailableFreeSpace-bytesToCopy>=Reserve(drive.TotalSize);
    }

    string Copy(CancellationToken token,IProgress<string> progress,Func<string,long,bool> hasCapacity){
      using(var lease=new FileStream(Path.Combine(Ledger,Id+".lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
        var job=Core.Json.Deserialize<LibraryCopy>(File.ReadAllText(Journal));
        return job.CopyLocked(token,progress,hasCapacity);
      }
    }

    internal static void Validate(string report){
      string fixture=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"storage-"+Guid.NewGuid().ToString("N"));
      testLedger=Path.Combine(fixture,"journals");
      string source=Path.Combine(fixture,"samples");
      string target=Path.Combine(fixture,"external","samples");
      Directory.CreateDirectory(source);
      string input=Path.Combine(source,"sample.wav");
      File.WriteAllBytes(input,new byte[]{19,22,35});
      var location=LibraryLocation.From(source);
      var job=Create(location,target);
      string stage=target+".sonus-copy-"+job.Id;
      bool rejectedLowSpace=false;
      try {job.Copy(CancellationToken.None,null,(_,bytes)=>false);}
      catch(IOException error){rejectedLowSpace=error.Message.StartsWith("The library copy would leave less",StringComparison.Ordinal);}
      if(!rejectedLowSpace||Directory.Exists(stage)||Directory.Exists(target))throw new InvalidOperationException("Low-space copy changed the destination.");
      Func<string,long,bool> fixtureCapacity=(_,bytes)=>bytes>=0&&bytes<=3;
      Directory.CreateDirectory(stage);
      string prior=Path.Combine(stage,"sample.wav");
      File.WriteAllText(prior,"conflict");
      bool conflict=false;
      try { job.Copy(CancellationToken.None,null,fixtureCapacity); }
      catch(IOException error){conflict=error.Message.StartsWith("The destination differs",StringComparison.Ordinal);}
      if(!conflict||File.ReadAllText(prior)!="conflict"||Directory.Exists(target))throw new InvalidOperationException("Copy conflict handling");
      File.Delete(prior);
      File.Copy(input,prior);
      using(var canceled=new CancellationTokenSource()){
        canceled.Cancel();
        try{job.Copy(canceled.Token,null,fixtureCapacity);throw new InvalidOperationException("Copy did not cancel");}
        catch(OperationCanceledException){}
      }
      var pending=Pending().Single();
      var missing=new Preferences{VolumeId=@"\\?\Volume{00000000-0000-0000-0000-000000000000}\"};
      string done=pending.Copy(CancellationToken.None,null,fixtureCapacity);
      if(done!=target||!File.Exists(input)||Pending().Length!=0||
        SampleStore.HashFile(input,CancellationToken.None)!=SampleStore.HashFile(Path.Combine(done,"sample.wav"),CancellationToken.None)||
        Core.Library(missing)!=null||Reserve(1000)!=150)throw new InvalidOperationException("Library copy, volume identity or reserve");
      File.WriteAllText(report,"PASS: low-space rejection without destination writes, conflict preservation, cancel and resume, SHA-256, retained source, offline identity, 15% reserve");
    }

    internal static void ValidateIndex(string folder,string report){
      string fixture=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"storage-index-"+Guid.NewGuid().ToString("N"));
      testLedger=Path.Combine(fixture,"journals");
      string root=Path.GetPathRoot(Path.GetFullPath(folder));
      if(String.Equals(root,Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase))
        throw new IOException("Choose a representative sample folder on the external volume.");
      var location=LibraryLocation.From(folder);
      if(String.IsNullOrEmpty(location.Volume)||location.Resolve()==null)
        throw new IOException("The external sample folder must have a resolvable Windows volume identity.");
      var index=new LibraryIndex(Path.Combine(fixture,"index.sqlite"));
      index.Put(location);
      int count=index.Scan(location,CancellationToken.None,null);
      var reopened=LibraryIndex.Default().Locations().Single();
      if(count<=0||reopened.Resolve()==null||reopened.Volume!=location.Volume)
        throw new InvalidOperationException("No indexed samples or unresolved volume after reopening the index.");
      SampleStore.SaveJson(report,new {Folder=folder,Indexed=count,Volume=location.Volume,Reopened=reopened.Resolve()},false);
    }

    string CopyLocked(CancellationToken token,IProgress<string> progress,Func<string,long,bool> hasCapacity){
      string from=Source.Resolve();
      string volume=Core.Library(new Preferences {VolumeId=Destination.Volume});
      if(from==null||volume==null)throw new IOException("Reconnect the recorded source and destination volumes, then resume.");
      string output=Path.GetFullPath(Path.Combine(volume,Destination.Relative));
      if(!output.StartsWith(volume,StringComparison.OrdinalIgnoreCase)||String.Equals(output,volume,StringComparison.OrdinalIgnoreCase))
        throw new IOException("The recorded destination must be a folder on the selected volume.");
      CheckPath(from);
      Core.CheckOutput(output);
      CheckPath(output);
      string prefix=from.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
      if(output.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||String.Equals(output,from,StringComparison.OrdinalIgnoreCase)||
        from.StartsWith(output+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
        throw new IOException("Choose a destination outside the source library.");
      string stage=output+".sonus-copy-"+Id;
      string temporary=stage+".partial";
      CheckPath(stage);
      var entries=Tree(new DirectoryInfo(from),token).ToArray();
      var files=entries.OfType<FileInfo>().ToArray();
      Files=files.Length;
      Bytes=files.Sum(file=>file.Length);
      bool published=Stage=="Verified"||Stage=="Publishing"&&!Directory.Exists(stage)&&Directory.Exists(output);
      if(!published&&(Directory.Exists(output)||File.Exists(output)))throw new IOException("The destination already exists. The saved copy is preserved.");
      string work=published?output:stage;
      var prior=Directory.Exists(work)?Tree(new DirectoryInfo(work),token).ToArray():new FileSystemInfo[0];
      var allowed=new HashSet<string>(entries.Select(item=>item.FullName.Substring(prefix.Length)),StringComparer.OrdinalIgnoreCase);
      if(prior.Any(item=>!allowed.Contains(item.FullName.Substring(work.Length+1))))
        throw new IOException("An unexpected file or folder is present in the staged copy.");
      if(!published&&!hasCapacity(volume,Math.Max(0,Bytes-prior.OfType<FileInfo>().Sum(file=>file.Length))))
        throw new IOException("The library copy would leave less than 15% free on the selected volume.");
      if(!published){
        if(File.Exists(temporary)){
          if(Stage!="Copying"||File.GetAttributes(temporary).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("An unexpected file occupies the copy workspace: "+temporary);
          File.Move(temporary,temporary+".interrupted-"+Guid.NewGuid().ToString("N"));
        }
        Stage="Copying";
        Save(true);
        Directory.CreateDirectory(stage);
      }
      foreach(var directory in entries.OfType<DirectoryInfo>())
        if(!published)Directory.CreateDirectory(Path.Combine(work,directory.FullName.Substring(prefix.Length)));
      string manifest=Path.Combine(Ledger,Id+".sha256");
      SampleStore.Atomic(manifest,stream=>{
        using(var writer=new StreamWriter(stream,System.Text.Encoding.UTF8,4096,true)){
          int done=0;
          foreach(var file in files){
            token.ThrowIfCancellationRequested();
            string relative=file.FullName.Substring(prefix.Length);
            string target=Path.Combine(work,relative);
            string hash=SampleStore.HashFile(file.FullName,token);
            if(!File.Exists(target)&&!published){
              File.Copy(file.FullName,temporary,false);
              try {
                if(hash!=SampleStore.HashFile(temporary,token))throw new IOException("SHA-256 mismatch: "+relative);
                File.Move(temporary,target);
              } finally {
                if(File.Exists(temporary)){
                  File.SetAttributes(temporary,FileAttributes.Normal);
                  File.Delete(temporary);
                }
              }
            } else if(!File.Exists(target)||hash!=SampleStore.HashFile(target,token))
              throw new IOException("The destination differs from the source: "+relative);
            writer.WriteLine(hash+"  "+relative);
            if((++done%32==0||done==Files)&&progress!=null)progress.Report("Verified "+done+" of "+Files+" files");
          }
        }
      },true,token);
      if(!published){
        var observed=Tree(new DirectoryInfo(from),token).ToArray();
        var original=files.ToDictionary(file=>file.FullName,StringComparer.OrdinalIgnoreCase);
        if(observed.Length!=entries.Length||observed.Any(item=>!allowed.Contains(item.FullName.Substring(prefix.Length)))||
          observed.OfType<FileInfo>().Any(file=>!original.ContainsKey(file.FullName)||original[file.FullName].LastWriteTimeUtc!=file.LastWriteTimeUtc||
            original[file.FullName].Length!=file.Length))throw new IOException("The source changed during copying. Close the apps using it and resume.");
        Stage="Publishing";Save(true);
        Directory.Move(stage,output);
      }
      Stage="Verified";Save(true);
      return output;
    }
  }
}
