// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class DiscoveryReport {
    internal string Runtime,Library,Storage;
    internal string[] FirmwareFiles,Choices,Suggestions,Previous;
    internal int Rejected;
    internal static bool RuntimeMatches(string path,string expected){
      try{return Core.IsExecutable(path)&&Firmware.Hash(path).Equals(expected,StringComparison.OrdinalIgnoreCase);}
      catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    internal static string[] Packages(IEnumerable<string> files,out int invalid){
      var hashes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      var accepted=new List<string>();invalid=0;
      foreach(string f in files.Distinct(StringComparer.OrdinalIgnoreCase)){
        if(!String.Equals(Path.GetExtension(f),".fwsc",StringComparison.OrdinalIgnoreCase))continue;
        try{
          Firmware.Identity(f);
          string hash=Firmware.Hash(f);
          if(hashes.Add(hash))accepted.Add(f);
        }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException){invalid++;}
      }
      return accepted.ToArray();
    }
    internal static DiscoveryReport Scan(Preferences p,LibraryIndex index){
      var d=new DiscoveryReport();
      string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      d.Previous=Migration.Previous(local);
      var roots=new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Path.Combine(local,"Programs"),Core.BetaRoot};
      var paths=new List<string>{p.RuntimePath,Firmware.DefaultLive};
      paths.AddRange(d.Previous.Select(r=>Path.Combine(r,@"packages\music-tools\fm1-emu-0.5.1-windows-x86_64\fm1-emu-0.5.1-windows-x86_64\fm1-live.exe")));
      foreach(var root in roots)foreach(var dir in Core.Children(root).Where(f=>Path.GetFileName(f).StartsWith("fm1-emu",StringComparison.OrdinalIgnoreCase)))
        paths.AddRange(Core.FilesBelow(dir,2,150).Where(IsEngine));
      paths.AddRange(p.RuntimeFolders.SelectMany(f=>Core.FilesBelow(f,4,2000)).Where(IsEngine));
      d.Choices=paths.Where(f=>!String.IsNullOrEmpty(f)).Distinct(StringComparer.OrdinalIgnoreCase)
        .Where(f=>RuntimeMatches(f,Firmware.LiveHash)).ToArray();
      d.Runtime=d.Choices.FirstOrDefault();
      d.FirmwareFiles=Packages(Core.Children(Firmware.Imports).Concat(Core.Children(Firmware.Library))
        .Concat(FirmwareCatalog.Read().Select(FirmwareCatalog.PathFor).Where(f=>f!=null))
        .Concat(p.FirmwareFolders.SelectMany(f=>Core.FilesBelow(f,5,5000))),out d.Rejected);
      string music=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
      var suggestions=new List<string>{Path.Combine(music,"Samples"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Samples"),music};
      suggestions.AddRange(p.Libraries??new List<string>());
      var drives=new List<string>();
      foreach(var drive in DriveInfo.GetDrives()){
        try{
          if((drive.DriveType!=DriveType.Fixed&&drive.DriveType!=DriveType.Removable)||!drive.IsReady)continue;
          drives.Add(drive.Name+" "+drive.DriveType);
          foreach(var folder in new[]{"Samples","Loops","One-Shots"})suggestions.Add(Path.Combine(drive.Name,"SONUS_LIBRARY",folder));
        }catch(IOException){}catch(UnauthorizedAccessException){}
      }
      d.Storage=String.Join("   ·   ",drives);
      d.Suggestions=suggestions.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
      try{d.Library=index.Status();}catch(Exception e){d.Library="Library unavailable · "+e.Message;}
      return d;
    }
    static bool IsEngine(string p){return String.Equals(Path.GetFileName(p),"fm1-live.exe",StringComparison.OrdinalIgnoreCase);}
  }

  internal sealed partial class Launcher {
    DiscoveryReport inventory;
    bool refreshQueued;
    readonly LibraryUpdates resourceUpdates=new LibraryUpdates();
    void WatchResources(Preferences p){
      var paths=p.AppFolders.Concat(p.PluginFolders).Concat(p.RuntimeFolders).Concat(p.FirmwareFolders).Concat(new[]{p.Vst2});
      resourceUpdates.Watch(paths.Where(s=>!String.IsNullOrWhiteSpace(s)&&!s.StartsWith(@"\\")).Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(s=>new LibraryLocation{Path=s,Id="configured"}),true);
    }
    void DiscoveryPage(){
      var d=inventory;
      Heading("Discover your music tools");
      Line("Scan locally. Nothing is installed or played. Add only folders you trust.");
      Actions(Do("Skip / open Home",()=>Navigate("Home")),Do("Refresh discovery",()=>Refresh(true)),
        Do("Import on next start",()=>{
          if(!Confirm("Show the optional import chooser next time Session Deck starts? Save your work and exit normally. No files are imported now."))return;
          File.WriteAllText(Migration.Request,"Choose on startup");message.Text="Import chooser enabled. Quit and reopen Session Deck.";
        }));
      if(Migration.Result!="")Line(Migration.Result);
      if(d==null)Line("Checking installed apps, plug-ins, storage and earlier editions…");
      else{
        Line(apps.Count(a=>a.Installed)+" apps · "+apps.Count(a=>a.Installed&&(a.Mode=="Standalone instrument"||a.Publisher=="Spectrasonics"))+
          " instruments · "+plugins.Length+" plug-in candidates · "+d.Previous.Length+" previous installations",true);
        Line(d.Library+"   /   "+d.Storage);
        Line((d.Runtime==null?"FM-1 runtime missing":"Verified FM-1 engine 0.5.1")+" · "+d.FirmwareFiles.Length+" package candidates · "+d.Rejected+" rejected");
      }
      Actions(Do("Install Center",()=>Navigate("Install Center")),Do("Instruments",()=>Navigate("Instruments")),Do("Register application",Register));
      Heading("Sample folders");
      Line("Only selected locations are indexed. Audio stays in place. Use Library locations to exclude, disable or relink a folder.");
      var folders=Picker("Suggested sample folders");
      if(d!=null)folders.Items.AddRange(d.Suggestions);
      if(folders.Items.Count>0)folders.SelectedIndex=0;
      Actions(Do("Add suggested folder",()=>AddSamples(folders.SelectedItem as string)),
        Do("Choose sample folder",()=>AddSamples(ChooseFolder("Select a sample folder"))),
        Do("Sample Lab",()=>Navigate("Sound Library")));
      Heading("Application and plug-in folders");
      Line("VST3 and CLAP use standard and added folders. DLL candidates need a configured VST2 or custom folder. Use a compatible host.");
      FolderControls("application",prefs.AppFolders);
      FolderControls("plug-in",prefs.PluginFolders);
      Actions(Do("VST2 directory",SetVst2),Do("Register instrument",()=>RegisterApplication(true)));
      var manual=Picker("Manual application registrations");
      foreach(var a in prefs.Applications)manual.Items.Add((a.Installed?"Registered · ":"Unavailable · ")+a.Name+" · "+a.Executable);
      if(manual.Items.Count>0)manual.SelectedIndex=0;
      ActionRow("Forget selected registration",()=>{
        if(manual.SelectedIndex<0)return;
        prefs.Applications.RemoveAt(manual.SelectedIndex);SaveDiscovery();
      });
      Heading("FM-1 software emulation");
      Line("Obtain the authorized emulator separately. Only the pinned 0.5.1 executable is accepted. Native controls also require Felucca 1.8.4.");
      var engines=Picker("Verified FM-1 runtime");
      if(d!=null)engines.Items.AddRange(d.Choices);
      if(engines.Items.Count>0)engines.SelectedIndex=0;
      Actions(Do("Locate runtime",()=>{
        var f=ChooseFile("Locate FM-1 engine 0.5.1","FM-1 runtime|*.exe");
        if(f==null)return;
        if(!DiscoveryReport.RuntimeMatches(f,Firmware.LiveHash))throw new IOException("This executable does not match the supported FM-1 runtime.");
        prefs.RuntimePath=f;SaveDiscovery();
      }),Do("Use selected",()=>{if(engines.SelectedIndex>=0){prefs.RuntimePath=(string)engines.SelectedItem;SaveDiscovery();}}),
        Do("Clear runtime choice",()=>{prefs.RuntimePath=null;SaveDiscovery();}));
      FolderControls("runtime",prefs.RuntimeFolders);
      Line("Select a trusted folder of authorized .fwsc packages. Downloads is only a suggestion. Files are checked as candidates and never activated automatically.");
      FolderControls("firmware",prefs.FirmwareFolders);
      Actions(Do("FM-1 library",()=>Navigate("Firmware")),Do("Continue to Home",()=>Navigate("Home")));
    }
    void FolderControls(string kind,List<string> list){
      var picker=Picker("Configured "+kind+" folders");
      picker.Items.AddRange(list.ToArray());
      if(list.Count>0)picker.SelectedIndex=0;
      Actions(Do("Add "+kind+" folder",()=>{
        string path=ChooseFolder("Select a "+kind+" folder",kind=="firmware"?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"):null);
        if(path==null)return;
        if(!Core.FolderAllowed(path))throw new IOException("Select a regular subfolder, not a drive or link.");
        if(!list.Contains(path,StringComparer.OrdinalIgnoreCase))list.Add(path);
        SaveDiscovery();
      }),Do("Forget folder",()=>{
        if(picker.SelectedIndex>=0){list.RemoveAt(picker.SelectedIndex);SaveDiscovery();}
      }));
    }
    void SaveDiscovery(){Core.Save(prefs);Navigate("Discovery");Refresh(true);}
    void AddSamples(string path){
      if(path==null)return;
      if(!Core.FolderAllowed(path))throw new IOException("Choose a regular sample subfolder.");
      if(!Confirm("Index audio in "+path+" and its subfolders? Originals stay in place."))return;
      var loc=LibraryLocation.From(path);
      if(sampleIndex.Locations().Any(x=>LibraryIndex.Overlaps(x,loc)))throw new IOException("This folder overlaps an existing sample location. Check Library locations.");
      sampleIndex.Put(loc);lastIndex=DateTime.MinValue;Navigate("Sound Library");
    }
  }
}
