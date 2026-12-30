// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;

namespace Sonus {
  // Startup holds the destination launch mutex during recovery and import.
  internal static class Migration {
    internal static bool FirstRun;
    internal static string Result="";
    internal static string Request {get{return Path.Combine(Core.BetaRoot,"ImportOnStart");}}
    static readonly StringComparison CI=StringComparison.OrdinalIgnoreCase;
    static void Check(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    static void Plain(string path){
      for(string p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))
        if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked path refused: "+p);
    }
    internal static int VersionOf(string root,bool manual){
      string marker=Path.Combine(root,"PublicPackage.txt"),data=Path.Combine(root,"Data");
      if(!Directory.Exists(data)||!File.Exists(marker))return 0;
      Plain(data);Plain(marker);
      if(new FileInfo(marker).Length>256)return 0;
      string mark=File.ReadAllText(marker).Trim();
      for(int n=3;n>=1;n--){
        string v="1.1.0-beta."+n;
        if(mark!="Session Deck Beta "+n+" / "+v+"+public."+(n==1?"2":"1"))continue;
        var file=Path.Combine(root,@"build\SonusDeck.exe");
        if(File.Exists(file)){
          Plain(file);
          var info=FileVersionInfo.GetVersionInfo(file);
          if(info.ProductVersion!=v||info.ProductName!="Session Deck")return 0;
        }else if(!manual)return 0;
        if(File.Exists(Path.Combine(data,"preferences.json"))||File.Exists(Path.Combine(data,@"SampleLab\library.sqlite"))||
           Directory.Exists(Path.Combine(data,@"SampleLab\Projects"))||Directory.Exists(Path.Combine(data,"Firmware")))return n;
      }
      return 0;
    }
    internal static string[] Previous(string local){
      var list=new List<string>();
      for(int n=3;n>=1;n--){
        string root=Path.Combine(local,"SessionDeck-Beta"+n+"-Public");
        try{if(VersionOf(root,false)==n)list.Add(root);}
        catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is System.ComponentModel.Win32Exception){}
      }
      return list.ToArray();
    }
    static IEnumerable<string> Inventory(string dir,int level=0){
      Check(level<48,"Folder nesting too deep.");
      foreach(string path in Directory.EnumerateFileSystemEntries(dir)){
        string name=Path.GetFileName(path);
        if(level==0&&!new[]{"preferences.json","preferences.json.previous","SampleLab","Firmware"}.Contains(name,StringComparer.OrdinalIgnoreCase))continue;
        Plain(path);
        if(Directory.Exists(path)){
          if(name.Equals("Cache",CI)||name.Equals("logs",CI))continue;
          foreach(string file in Inventory(path,level+1))yield return file;
        }else yield return path;
      }
    }
    static string Map(string text,string from,string to){
      return Regex.Replace(text,Regex.Escape(from.TrimEnd('\\')+"\\"),m=>to.TrimEnd('\\')+"\\",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    static void Database(string source,string dest,string from,string to){
      foreach(string suffix in new[]{"-wal","-shm","-journal"})Check(!File.Exists(source+suffix),"Close the old version and complete SQLite recovery first.");
      using(var input=new LibrarySql(source,true))using(var store=new LibrarySql(dest)){
        input.CopyTo(store);
        store.Run("PRAGMA trusted_schema=OFF");
        Check(store.Scalar("PRAGMA user_version")=="1"&&store.Scalar("PRAGMA integrity_check")=="ok"&&store.Rows("PRAGMA foreign_key_check").Count==0,"Unsupported or damaged Sample Lab database.");
        Check(store.Scalar("SELECT count(*) FROM sqlite_master WHERE type IN ('trigger','view')")=="0","Unsupported database extensions.");
        // A database can declare the expected schema version but have different
        // columns. Compare its tables with a fresh index before updating paths.
        string model=dest+"."+Guid.NewGuid().ToString("N")+".schema-check";
        new LibraryIndex(model).Locations();
        using(var expected=new LibrarySql(model,true)){
          foreach(var table in new[]{"locations","assets","smart"}){
            string query="PRAGMA table_info("+table+")";
            Check(expected.Rows(query).Select(r=>String.Join("|",r)).SequenceEqual(store.Rows(query).Select(r=>String.Join("|",r))),"Incompatible table "+table);
          }
        }
        File.Delete(model);
        foreach(var row in store.Rows("SELECT id,json FROM locations")){
          var loc=Core.Json.Deserialize<LibraryLocation>(row[1]);
          Check(loc!=null&&loc.Id==row[0]&&Path.IsPathRooted(loc.Path)&&loc.Relative!=null&&!Path.IsPathRooted(loc.Relative)&&
            !loc.Relative.Split('\\','/').Contains(".."),"Invalid library location.");
          string next=Map(loc.Path,from,to);
          if(next!=loc.Path){
            var point=LibraryLocation.From(next);
            loc.Path=point.Path;loc.Volume=point.Volume;loc.Relative=point.Relative;
            store.Run("UPDATE locations SET json=?1 WHERE id=?2",Core.Json.Serialize(loc),loc.Id);
            store.Run("UPDATE assets SET path=?1||rel WHERE location=?2",next.TrimEnd('\\')+"\\",loc.Id);
          }
        }
        foreach(var row in store.Rows("SELECT json FROM smart"))Check(Core.Json.Deserialize<LibraryQuery>(row[0])!=null,"Invalid smart collection.");
        Check(store.Scalar("PRAGMA integrity_check")=="ok"&&store.Rows("PRAGMA foreign_key_check").Count==0,"Invalid copied library.");
      }
    }
    static void Copy(string input,string output,string rel,string from,string to){
      Directory.CreateDirectory(Path.GetDirectoryName(output));
      if(rel.Equals(@"SampleLab\library.sqlite",CI)){Database(input,output,from,to);return;}
      Check(!File.Exists(output),"Duplicate destination "+rel);
      if(rel.EndsWith(".json",CI)||rel.EndsWith(".labproject",CI)||rel.EndsWith(".labproject.previous",CI)||rel.EndsWith(".json.previous",CI)){
        string text=File.ReadAllText(input);
        string Escape(string path){string s=Core.Json.Serialize(path);return s.Substring(1,s.Length-2);}
        text=Regex.Replace(text,Regex.Escape(Escape(from+"\\")),m=>Escape(to+"\\"),RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(rel.Equals("preferences.json",CI)){
          var prefs=Core.Json.Deserialize<Preferences>(text);
          var obj=Core.Json.DeserializeObject(text) as Dictionary<string,object>;
          Check(obj!=null&&obj.ContainsKey("Applications")&&obj.ContainsKey("Favorites")&&prefs.Applications!=null&&prefs.Favorites!=null&&
            prefs.RecentApps!=null&&prefs.Libraries!=null&&prefs.LibraryView!=null&&prefs.Sorts!=null&&prefs.AppFolders!=null&&
            prefs.PluginFolders!=null&&prefs.FirmwareFolders!=null&&prefs.Applications.All(a=>a!=null&&!String.IsNullOrWhiteSpace(a.Name)&&
              Path.IsPathRooted(a.Executable)&&a.Executable.EndsWith(".exe",CI)),"Invalid preferences or application registrations.");
        }
        if(rel.EndsWith(".labproject",CI)){
          var project=Core.Json.Deserialize<LabProject>(text);
          project.Validate();
          foreach(var pair in project.Assets()){
            Check(Path.IsPathRooted(pair.Item1),"Invalid project reference.");
            if(pair.Item1.StartsWith(to+"\\",CI)){
              string internalPath=Path.GetFullPath(Map(pair.Item1,to,from));
              Check(internalPath.StartsWith(from+"\\",CI)&&File.Exists(internalPath)&&Firmware.Hash(internalPath)==pair.Item2,"Missing or changed managed project audio.");
            }
          }
        }
        if(text==File.ReadAllText(input))File.Copy(input,output);
        else File.WriteAllText(output,text);
      }else{
        if(rel.EndsWith(".fwsc",CI))Firmware.Identity(input);
        using(var src=File.OpenRead(input))using(var dst=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){src.CopyTo(dst);dst.Flush(true);}
        Check(Firmware.Hash(output)==Firmware.Hash(input),"Copy validation failed.");
      }
    }
    static string Vault(string root){return Path.Combine(root,"MigrationBackups");}
    internal static void Recover(string root){
      string vault=Vault(root);
      if(!Directory.Exists(vault))return;
      Plain(vault);
      foreach(string job in Directory.GetDirectories(vault)){
        if(!Guid.TryParseExact(Path.GetFileName(job),"N",out var id))continue;
        Plain(job);
        string pending=Path.Combine(job,"pending"),old=Path.Combine(job,"Data"),dest=Path.Combine(root,"Data");
        if(!File.Exists(pending))continue;
        Plain(pending);
        // The pending marker survives a crash on either side of the final rename.
        // Restore the backup only when the destination Data directory is absent.
        if(!Directory.Exists(dest)&&Directory.Exists(old)){
          Plain(old);
          Directory.Move(old,dest);
        }
        File.Move(pending,Path.Combine(job,"recovered"));
        Result="Interrupted import checked. Review MigrationBackups before retrying.";
      }
    }
    internal static string Import(string source,string root,IProgress<string> progress,Action beforeCommit=null){
      source=Path.GetFullPath(source).TrimEnd('\\');root=Path.GetFullPath(root).TrimEnd('\\');
      Check(!(source+"\\").StartsWith(root+"\\",CI)&&!(root+"\\").StartsWith(source+"\\",CI),"Choose a separate trusted installation.");
      int n=VersionOf(source,true);
      Check(n>0,"Choose an earlier official public beta folder with PublicPackage.txt and Data.");
      using(var guard=new Mutex(false,@"Local\SessionDeck.Beta"+n+".Launcher",out bool free)){
        Check(free,"Quit Beta "+n+" including the tray before importing.");
        Check(!Process.GetProcessesByName("fm1-live").Any(),"Close FM-1 before importing virtual state.");
        Recover(root);
        string from=Path.Combine(source,"Data"),dest=Path.Combine(root,"Data");
        if(Directory.Exists(dest))Plain(dest);
        // Stage on the destination volume so the swap can use directory renames.
        string job=Path.Combine(Vault(root),Guid.NewGuid().ToString("N")),
               stage=Path.Combine(job,"stage"),
               old=Path.Combine(job,"Data");
        Directory.CreateDirectory(stage);
        Plain(stage);
        string pending=Path.Combine(job,"pending"),log=Path.Combine(job,"result.txt"),item="inventory";
        try{
          var files=Inventory(from).ToArray();
          Check(files.Any(f=>!f.EndsWith(".previous",CI)),"Only backup files were found.");
          File.WriteAllLines(Path.Combine(job,"inventory.txt"),files);
          int count=0,skipped=0;
          foreach(var f in files){
            item=f.Substring(from.Length+1);
            if(Regex.IsMatch(item,@"(?i)\.(exe|com|msi|dll|ps1|vbs|bat|cmd|js|scr|lnk|url|tmp|partial|sqlite-(wal|shm|journal))$")){skipped++;continue;}
            if(count%10==0)progress?.Report("Validating "+(count+1)+" of "+files.Length+" · "+Path.GetFileName(f));
            Copy(f,Path.Combine(stage,item),item,from,dest);
            count++;
          }
          Check(count>0,"No compatible data found.");
          item="destination";
          File.WriteAllText(log,"Verified "+count+" files from Beta "+n+". Skipped "+skipped+".");
          File.WriteAllText(pending,"Prepared");
          if(Directory.Exists(dest))Directory.Move(dest,old);
          try{
            beforeCommit?.Invoke();
            Directory.Move(stage,dest);
          }catch{
            if(Directory.Exists(old)&&!Directory.Exists(dest))Directory.Move(old,dest);
            throw;
          }
          // The import has committed. Recover can reconcile a leftover marker.
          try{
            File.Move(pending,Path.Combine(job,"completed"));
          }catch(IOException){}catch(UnauthorizedAccessException){}
          return "Imported "+count+" files from Beta "+n+" · "+skipped+" skipped. External media stays in place. Backup record: "+job;
        }catch(Exception error){
          string detail="Import failed at "+item+" · "+error.Message;
          File.WriteAllText(log,detail);
          throw new IOException(detail,error);
        }
      }
    }
    internal static void Begin(){
      Recover(Core.BetaRoot);
      string seen=Path.Combine(Core.BetaRoot,"DiscoverySeen");
      bool requested=File.Exists(Request);
      FirstRun=!File.Exists(seen)||requested;
      if(!FirstRun)return;
      var sources=Previous(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
      if(sources.Length!=0||requested)Prompt(sources);
      if(requested)File.Delete(Request);
      File.WriteAllText(seen,BuildIdentity.Version);
    }
    static void Prompt(string[] sources){
      using(var form=new Form{Text="Session Deck · Import previous data",BackColor=Color.FromArgb(34,32,30),ForeColor=Color.White,Font=new Font("Segoe UI",11),StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(680,335),MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
        var note=new Label{Left=20,Top=15,Width=635,Height=95,Text="Optional · Import settings, Sample Lab projects, the index and FM-1 data. Quit all other editions first. Import replaces this edition’s active Data after saving it under MigrationBackups. Previous installations stay intact."};
        var box=new ComboBox{Left=20,Top=112,Width=635,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Previous official installation"};
        box.Items.AddRange(sources);if(sources.Length>0)box.SelectedIndex=0;
        var status=new Label{Left=20,Top=161,Width=635,Height=94,Text="Select an earlier installation or trusted backup containing PublicPackage.txt and Data. Skip keeps your current data."};
        Button Add(string text,int x,int width){
          var b=new Button{Left=x,Top=263,Width=width,Height=52,Text=text,BackColor=Color.FromArgb(245,128,50),ForeColor=Color.Black};
          form.Controls.Add(b);return b;
        }
        var browse=Add("Choose folder",20,170);var start=Add("Import and continue",200,230);var skip=Add("Skip import",440,215);
        skip.DialogResult=DialogResult.Cancel;form.CancelButton=skip;
        form.Controls.AddRange(new Control[]{note,box,status});
        browse.Click+=(s,e)=>{using(var f=new FolderBrowserDialog{ShowNewFolderButton=false})if(f.ShowDialog(form)==DialogResult.OK)box.SelectedIndex=box.Items.Add(f.SelectedPath);};
        bool running=false;
        form.FormClosing+=(s,e)=>{if(running)e.Cancel=true;};
        start.Click+=async(s,e)=>{
          var selected=box.SelectedItem as string;if(selected==null){status.Text="Choose a folder first.";return;}
          if(MessageBox.Show(form,"Import from "+selected+"? Existing destination Data will be preserved separately. Only use a trusted source.","Confirm import",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
          running=true;skip.Enabled=browse.Enabled=start.Enabled=box.Enabled=false;
          try{
            var report=new Progress<string>(text=>status.Text=text);
            Result=await Task.Run(()=>Import(selected,Core.BetaRoot,report));
            MessageBox.Show(form,Result,"Import complete");running=false;form.Close();
          }catch(Exception err){
            status.Text=err.Message;running=false;skip.Enabled=browse.Enabled=start.Enabled=box.Enabled=true;
          }
        };
        form.ShowDialog();
      }
    }
  }
}
