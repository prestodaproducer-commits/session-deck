// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sonus {
  internal static class DiscoveryTests {
    internal static void Run(string report){
      string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"discovery-"+Guid.NewGuid().ToString("N").Substring(0,7));
      Directory.CreateDirectory(root);
      string Dir(string name){return Directory.CreateDirectory(Path.Combine(root,name)).FullName;}
      void Assert(bool ok,string name){
        if(!ok)throw new Exception(name);
        File.AppendAllText(report,"PASS "+name+Environment.NewLine);
      }
      void Reject(Action act,string name){
        try{act();}catch(Exception e) when(e is IOException||e is InvalidDataException){Assert(true,name);return;}
        throw new Exception(name);
      }
      string changedHelper=Path.Combine(root,"FirmwareLibrary.mjs");
      File.WriteAllText(changedHelper,"// synthetic input only");
      Reject(()=>FirmwareCatalog.VerifyHelper(changedHelper),"reject a modified firmware helper before process creation");
      using(var readLock=new FileStream(changedHelper,FileMode.Open,FileAccess.Read,FileShare.Read)){
        Reject(()=>File.AppendAllText(changedHelper,"changed"),"Windows read lock prevents helper replacement by a writer");
      }
      File.AppendAllText(changedHelper,"after release");
      Assert(File.ReadAllText(changedHelper).EndsWith("after release"),"helper can be maintained after the lock is released");
      var token=CancellationToken.None;
      var prefs=new Preferences();
      string fixture=typeof(DiscoveryTests).Assembly.Location;
      string apps=Dir("Apps"),vendor=Dir(@"Apps\Image-Line"),file=Path.Combine(vendor,"FL64.exe");
      File.Copy(fixture,file);
      var catalog=Core.AppCatalog();
      var evidence=new List<Core.Evidence>();
      Core.Registered(evidence,catalog,"FL Studio 24","\""+file+"\",0",vendor,"24.0");
      Core.Registered(evidence,catalog,"FL Studio 22","missing.exe","", "22.0");
      string older=Path.Combine(Dir("Old"),"FL64.exe");
      File.Copy(fixture,older);Core.Registered(evidence,catalog,"FL Studio 22",older,"","22.0");
      var selected=Core.SelectApps(prefs,catalog,evidence);
      Assert(selected.Single(a=>a.Name=="FL Studio").Executable==file&&selected.Any(a=>a.Name=="Reason"&&!a.Installed),"registry value parsing, latest version, duplicate suppression and unavailable catalog");
      var paths=Core.VendorRoots(new[]{apps},catalog);
      Assert(paths.Contains(vendor)&&Core.FilesBelow(vendor,2,10).Contains(file),"vendor and configured executable folder");
      string menu=Dir("Menu");
      dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
      dynamic shortcut=shell.CreateShortcut(Path.Combine(menu,"FL Studio.lnk"));
      shortcut.TargetPath=file;shortcut.Save();
      File.WriteAllText(Path.Combine(menu,"FL Studio Broken.lnk"),"not a link");
      evidence.Clear();Core.StartLinks(new[]{menu},catalog,evidence);
      Assert(evidence.Any(x=>x.Path==file),"Start shortcut without executing the target");
      var manual=new MusicApp{Name="Trusted portable",Executable=file,Mode="Standalone instrument"};
      prefs.Applications.Add(manual);prefs.Applications.Add(manual);prefs.AppFolders.Add(vendor);
      Assert(Core.SelectApps(prefs,Core.AppCatalog(),evidence).Count(a=>a.Executable==file)==1,"manual path takes precedence");
      File.Move(file,file+".offline");
      Assert(!manual.Installed&&!Core.SelectApps(prefs,Core.AppCatalog(),evidence).Any(a=>a.Installed),"absent external executable and stale link");
      File.Move(file+".offline",file);
      string vst=Dir("VST2"),plug=Dir("Plugins");
      foreach(var path in new[]{Path.Combine(vst,"Test.dll"),Path.Combine(plug,"Test.clap"),Path.Combine(plug,"Test.vst3")})
        File.Copy(typeof(Enumerable).Assembly.Location,path);
      File.WriteAllText(Path.Combine(plug,"NotValid.clap"),"invalid");
      prefs.Vst2=vst;prefs.PluginFolders.Add(plug);prefs.PluginFolders.Add(Path.Combine(root,"missing"));
      Assert(Core.PluginScan(prefs,new[]{plug,plug}).Count()==3&&prefs.Vst2==vst&&Core.StandardPlugins().Any(p=>p.EndsWith("CLAP")),"PE inspection, standard paths, VST2, VST3, CLAP, duplicate and invalid paths");
      string expected=Firmware.Hash(file);
      Assert(DiscoveryReport.RuntimeMatches(file,expected)&&!DiscoveryReport.RuntimeMatches(file,Firmware.LiveHash)&&!DiscoveryReport.RuntimeMatches(file+"no",expected),"mock runtime pin, invalid and missing engine");
      var header=new byte[1024];
      const string test="FM-1_TEST";
      for(int i=0;i<20;i++)header[48*i+47]=i<test.Length?(byte)(test[i]+i+1):(byte)125;
      string pack=Path.Combine(root,"test.fwsc"),copy=Path.Combine(root,"copy.fwsc"),bad=Path.Combine(root,"invalid.fwsc");
      File.WriteAllBytes(pack,header);File.Copy(pack,copy);File.WriteAllBytes(bad,new byte[960]);
      Assert(DiscoveryReport.Packages(new[]{pack,bad,copy,bad+".fwsc"},out int invalid).Single()==pack&&invalid==2,"synthetic FM-1 header, content deduplication, invalid and unavailable package");
      string source=Dir("Previous"),data=Dir(@"Previous\Data"),lab=Dir(@"Previous\Data\SampleLab"),db=Path.Combine(lab,"library.sqlite");
      string marker=Path.Combine(source,"PublicPackage.txt");
      File.WriteAllText(marker,"Community fork");
      string pref=Path.Combine(data,"preferences.json");
      Core.Save(prefs,pref);
      Assert(Migration.VersionOf(source,true)==0,"reject unofficial marker");
      File.WriteAllText(marker,"Session Deck Beta 4 / 1.1.0-beta.4+public.1");
      Assert(Migration.VersionOf(source,true)==4&&Migration.VersionOf(source,false)==0,"recognize a Beta 4 backup without starting a prior executable");
      File.WriteAllText(marker,"Session Deck Beta 3 / 1.1.0-beta.3+public.1");
      Assert(Migration.VersionOf(source,true)==3&&Migration.VersionOf(source,false)==0,"trusted backup supported, automatic discovery requires launcher");
      string state=Path.Combine(Dir(@"Previous\Data\Firmware\States\Snapshots"),"fixture.bin");
      File.WriteAllText(state,"state");
      prefs.RecentFirmware.Add(Path.Combine(data,@"Firmware\Imports\abc.fwsc"));
      prefs.FirmwareFolders.Add(root);prefs.Favorites.Add("app|Trusted portable");prefs.RuntimePath=file;
      Core.Save(prefs,pref);
      string kit=Path.Combine(Dir(@"Previous\Data\SampleLab\Kits"),"demo.sonuskit");
      using(var zip=new System.IO.Compression.ZipArchive(File.Create(kit),System.IO.Compression.ZipArchiveMode.Create))
        using(var entry=zip.CreateEntry("kit.json").Open())entry.Write(header,0,header.Length);
      string project=Path.Combine(Dir(@"Previous\Data\SampleLab\Projects"),"demo.labproject");
      File.WriteAllText(project,Core.Json.Serialize(new LabProject{Name="Demo"}));
      string samples=Dir("Samples"),sub=Dir(@"Samples\Drums"),audio=Path.Combine(sub,"hit.wav");
      var index=new LibraryIndex(db);
      var loc=LibraryLocation.From(samples);loc.Exclusions="excluded";index.Put(loc);
      File.WriteAllBytes(Path.Combine(Dir(@"Samples\excluded"),"ignored.wav"),new byte[28]);
      Assert(index.Scan(loc,token,null)==0&&LibraryIndex.Overlaps(loc,LibraryLocation.From(sub)),"empty library, nested overlap and exclusions");
      using(var w=new LibraryUpdates()){
        w.Watch(new[]{loc});
        File.WriteAllBytes(audio,new byte[32]);
        Assert(SpinWait.SpinUntil(()=>w.Ready,6000)&&w.Drain(out var events).Contains(loc.Id),"debounced fixed-disk file notification");
      }
      Assert(index.Scan(loc,token,null)==1,"new sample indexed");
      var hit=index.Search(new LibraryQuery{Text="hit"},0,10,out int total).Single();
      hit.Favorite=true;hit.Tags="kit";hit.Rating=5;index.Annotate(hit);
      File.WriteAllBytes(audio,new byte[48]);index.Scan(loc,token,null);
      Assert(index.Find(hit.Id).Size==48,"modified sample retains identity");
      string renamed=Path.Combine(sub,"hit2.wav");
      File.Move(audio,renamed);index.ObserveRename(loc,audio,renamed,token);index.Scan(loc,token,null);
      string original=Firmware.Hash(renamed);
      Assert(index.Find(hit.Id).Path==renamed&&index.Find(hit.Id).Favorite,"witnessed rename preserves metadata");
      string volume=loc.Volume;loc.Volume=@"\\?\Volume{00000000-0000-0000-0000-000000000000}\";
      index.Put(loc);index.Scan(loc,token,null);
      Assert(index.Find(hit.Id).Missing&&index.Find(hit.Id).Tags=="kit","wrong volume at old path stays offline");
      var extra=LibraryLocation.From(Dir("Second"));index.Put(extra);
      index.SaveSmart("Kicks",new LibraryQuery{Text="kit"});
      string dest=Dir("New"),old=Path.Combine(Dir(@"New\Data\SampleLab\Projects"),"demo.labproject");
      File.WriteAllText(old,"newer local work");
      string Fingerprint(){return String.Join("|",Directory.GetFiles(source,"*",SearchOption.AllDirectories).OrderBy(f=>f).Select(Firmware.Hash));}
      string baseline=Fingerprint();
      using(var gate=new Mutex(false,@"Local\SessionDeck.Beta3.Launcher")){
        Reject(()=>Migration.Import(source,dest,null),"active previous launcher refused");
      }
      Reject(()=>Migration.Import(source,dest,null,()=>{throw new IOException("simulated commit failure");}),"commit failure refused");
      Assert(File.ReadAllText(old)=="newer local work"&&Fingerprint()==baseline,"rollback restored prior destination and original data");
      Migration.Recover(dest);
      Migration.Import(source,dest,null);
      string target=Path.Combine(dest,"Data");
      var imported=Core.Load(Path.Combine(target,"preferences.json"));
      Assert(Firmware.Hash(Path.Combine(target,@"SampleLab\Kits\demo.sonuskit"))==Firmware.Hash(kit),"portable kit bytes preserved");
      var next=new LibraryIndex(Path.Combine(target,@"SampleLab\library.sqlite"));
      Assert(imported.Favorites.Single()==prefs.Favorites.Single()&&imported.AppFolders.Single()==vendor&&imported.RuntimePath==file&&
        imported.RecentFirmware.Single().StartsWith(target)&&File.ReadAllText(Path.Combine(target,@"Firmware\States\Snapshots\fixture.bin"))=="state","settings, applications, firmware references and snapshots");
      Assert(next.Locations().Length==2&&next.Find(hit.Id).Missing&&next.Smart().Any()&&next.Find(hit.Id).Rating==5&&
        Core.Json.Deserialize<LabProject>(File.ReadAllText(old)).Name=="Demo","SQLite snapshot, offline rows, ratings, smart collections, project and two locations");
      var reconnect=next.Locations().Single(l=>l.Id==loc.Id);
      reconnect.Volume=volume;reconnect.Path=Path.Combine(root,"stale");next.Put(reconnect);
      next.Scan(reconnect,token,null);
      Assert(!next.Find(hit.Id).Missing&&next.Find(hit.Id).Path==renamed&&next.Find(hit.Id).Favorite&&next.Find(hit.Id).Tags=="kit","volume-relative reconnect with tags and favorites");
      Migration.Import(source,dest,null);
      Assert(Directory.GetFiles(Path.Combine(dest,"MigrationBackups"),"demo.labproject",SearchOption.AllDirectories).Any(f=>File.ReadAllText(f)=="newer local work")&&
        Fingerprint()==baseline&&Firmware.Hash(renamed)==original,"repeat import preserves both destinations, source data and sample bytes");
      string validProject=File.ReadAllText(project);
      File.WriteAllText(project,"{\"Format\":\"unknown\"}");
      Reject(()=>Migration.Import(source,dest,null),"incompatible project blocked before applying");
      File.WriteAllText(project,validProject);
      string valid=File.ReadAllText(pref);
      File.WriteAllText(pref,"{}");Reject(()=>Migration.Import(source,dest,null),"incomplete preferences");
      File.WriteAllText(pref,valid);
      using(var sql=new LibrarySql(db))sql.Run("PRAGMA user_version=42");
      Reject(()=>Migration.Import(source,dest,null),"unsupported database schema");
      File.WriteAllText(db,"broken");Reject(()=>Migration.Import(source,dest,null),"database corruption");
      string interrupted=Dir(@"New\MigrationBackups\"+Guid.NewGuid().ToString("N"));
      File.WriteAllText(Path.Combine(interrupted,"pending"),"prepared");
      Directory.Move(target,Path.Combine(interrupted,"Data"));
      Migration.Recover(dest);
      Assert(File.Exists(old),"restart recovery after interruption between directory renames");
    }
  }
}
