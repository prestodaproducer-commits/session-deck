// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Folder=System.Environment.SpecialFolder;
[assembly:AssemblyTitle("Session Deck Mod Beta 4 Setup")]
[assembly:AssemblyProduct("Session Deck Mod Beta 4")]
[assembly:AssemblyCompany("Unofficial local build")]
[assembly:AssemblyCopyright("Copyright © 2026 Black Eclipse Software LLC. All rights reserved.")]
[assembly:AssemblyFileVersion("1.1.0.13")]
[assembly:AssemblyInformationalVersion("1.1.0-beta.4+unofficial")]

// Tests pass a fixture root to redirect installation, Start and desktop paths.
// Production setup always uses the current profile.
sealed class Setup {
 const string Product="Session Deck Mod Beta 4", Channel=" (Unofficial)";
 // Part numbers in Build.ps1 follow this order. Install walks it in reverse
 // so the ownership marker lands first and the launcher becomes available last.
 static readonly string[] Files={
   @"build\DeckMod.exe",
   "Guide.html",
   @"config\applications.json",
   @"config\software-catalog.json",
   "NAudio-LICENSE.txt",
   "Microsoft-LICENSE.txt",
   @"docs\AUDIO.md",
   @"docs\AUDIO-MIDI.md",
   @"docs\CONTROLLERS.md",
   @"docs\PORTABLE-MUSIC.md",
   @"docs\FIRMWARE-LIBRARY.md",
   @"docs\RECOVERY.md",
   "Microsoft-Package-Notices.txt",
   "LICENSE.txt",
   "ModPackage.txt"
 };
 readonly string root,exe,legacy;
 readonly string[] links;
 readonly string[] args={"",Sonus.ReturnShortcut.Arguments};
 readonly dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
 static void Require(bool ok,string why){if(!ok)throw new IOException(why);}
 static void Plain(string path){
   for(string p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p)){
    try{Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"Linked location not supported. "+p);}
    catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
   }
 }
 internal Setup(string fixture){
   string Special(Folder f){
     var path=fixture==null?Environment.GetFolderPath(f):Path.Combine(fixture,f.ToString());
     Require(!String.IsNullOrWhiteSpace(path)&&Path.IsPathRooted(path)&&!path.StartsWith(@"\\"),"A local Windows profile is required.");
     return path;
   }
   root=Path.Combine(Special(Folder.LocalApplicationData),"SessionDeck-Beta4-Mod");
   legacy=Path.Combine(fixture??Path.GetPathRoot(Environment.SystemDirectory),"SONUS-DECK");
   exe=Path.Combine(root,Files[0]);
   links=new[]{Path.Combine(Special(Folder.Programs),Product+Channel+".lnk"),Path.Combine(Special(Folder.DesktopDirectory),Sonus.ReturnShortcut.Name+".lnk")};
 }
 static Stream Payload(int i){return typeof(Setup).Assembly.GetManifestResourceStream("Part"+i);}
 static string Digest(Stream stream){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream));}
 static bool Match(string file,int i){
   using(var input=Payload(i))using(var disk=File.OpenRead(file))return Digest(disk)==Digest(input);
 }
 bool OwnLink(int i){
   dynamic l=shell.CreateShortcut(links[i]);
   return String.Equals((string)l.TargetPath,exe,StringComparison.OrdinalIgnoreCase)&&(string)l.Arguments==args[i];
 }
 void Shortcut(int i){
   string temp=Path.Combine(Path.GetDirectoryName(links[i]),Guid.NewGuid().ToString("N")+".lnk");
   try{
     dynamic l=shell.CreateShortcut(temp);
     l.TargetPath=exe;l.Arguments=args[i];l.Description=Product+Channel;l.WorkingDirectory=Path.GetDirectoryName(exe);l.IconLocation=exe+",0";l.Save();
     File.Move(temp,links[i]);
   }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 string Target(int i){return Path.Combine(root,Files[i]);}
 int Marker {get{return Files.Length-1;}}
 bool Owned {get{return File.Exists(Target(Marker))&&Match(Target(Marker),Marker);}}
 void CheckPaths(){
   foreach(string p in Files.Select(f=>Path.Combine(root,f)).Concat(links).Concat(new[]{Path.Combine(root,"Data")}))Plain(p);
   Require(!Mutex.TryOpenExisting(@"Local\SessionDeck.ModBeta4.Launcher",out var running),"Close Session Deck Mod Beta 4, including the tray, first.");
 }
 internal string Install(){
   CheckPaths();
   // Reject conflicting legacy catalogs before creating any per-user files.
   if(File.Exists(Path.Combine(legacy,Files[0]))){
     for(int i=2;i<=3;i++){
       string catalog=Path.Combine(legacy,Files[i]);Plain(catalog);
       Require(File.Exists(catalog)&&Match(catalog,i),"Existing Session Deck tools have incompatible catalogs. No files replaced.");
     }
   }
   Require(Directory.Exists(Path.GetDirectoryName(links[0]))&&(!File.Exists(links[0])||OwnLink(0)),"Start shortcut unavailable or name occupied. "+links[0]);
   for(int i=0;i<Files.Length;i++)Require(!Directory.Exists(Target(i))&&(!File.Exists(Target(i))||Match(Target(i),i)),"Different file found. Keep a backup and consult Recovery before retrying. "+Files[i]);
   var created=new List<string>();
   try{
    for(int i=Marker;i>=0;i--){
     string path=Target(i);
     if(File.Exists(path))continue;
     Directory.CreateDirectory(Path.GetDirectoryName(path));
     string tmp=path+"."+Guid.NewGuid().ToString("N")+".partial";
     try{
      using(var input=Payload(i))
      using(var output=File.Open(tmp,FileMode.CreateNew,FileAccess.Write)){
       input.CopyTo(output);
       output.Flush(true);
      }
      Require(Match(tmp,i),"Component verification failed.");
      File.Move(tmp,path);
      created.Add(path);
     }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    if(!File.Exists(links[0])){Shortcut(0);created.Add(links[0]);Require(OwnLink(0),"Shortcut verification failed.");}
    Sonus.ReturnShortcut.Ensure(Path.GetDirectoryName(links[1]),Path.GetDirectoryName(root),legacy,exe);
   }catch{
    // Files already present before a repair are outside the rollback set.
    created.Reverse();
    foreach(var f in created)File.Delete(f);
    throw;
   }
   return "Ready. Open Session Deck Mod Beta 4 (Unofficial) from Start. Save this installer for repair or removal.";
 }
 internal string Remove(){
   CheckPaths();
   Require(Owned,"This folder does not have the matching mod package record. Nothing removed.");
   for(int i=0;i<links.Length;i++)if(File.Exists(links[i])&&OwnLink(i))File.Delete(links[i]);
   int kept=0;
   for(int i=0;i<Files.Length;i++){
    string path=Target(i);
    if(File.Exists(path)){if(Match(path,i))File.Delete(path);else kept++;}
   }
   return "Removal finished. Your data, projects and settings were retained."+(kept==0?"":" Changed files retained: "+kept);
 }
 [STAThread] static int Main(){
   Application.EnableVisualStyles();
   try{
    using(var gate=new Mutex(true,@"Local\SessionDeck.ModBeta4.Setup",out var first)){
     if(!first)return 1;
     var setup=new Setup(null);
     bool present=setup.Owned;
     using(var window=new Form{Text=Product+Channel+" Setup",Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),ClientSize=new Size(640,340),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,StartPosition=FormStartPosition.CenterScreen,AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,BackColor=Color.FromArgb(40,37,34),ForeColor=Color.FromArgb(241,237,231),Font=new Font("Segoe UI",11)}){
      var logo=new PictureBox{Left=28,Top=25,Width=48,Height=48,Image=new Icon(window.Icon,48,48).ToBitmap()};
      var title=new Label{Left=92,Top=29,Width=520,Height=48,Text=Product+Channel,Font=new Font("Segoe UI",20,FontStyle.Bold)};
      var info=new Label{Left=28,Top=90,Width=586,Height=164,Text=(present?"Mod package detected. Repair checks files and restores missing items. Removal keeps your data and settings.":"Install Session Deck with Sample Lab and add Start and desktop shortcuts for this account.")+"\n\nWindows 11 x64   /   .NET Framework 4.8   /   Allow 10 MB\n%LOCALAPPDATA%\\SessionDeck-Beta4-Mod\nSign-in and wallpaper stay unchanged. No administrator required."};
      var install=new Button{Text=present?"Repair Beta 4":"Install Beta 4",BackColor=Color.FromArgb(237,96,0),ForeColor=Color.Black,FlatStyle=FlatStyle.Flat,Left=28,Top=262,Width=205,Height=54};
      var remove=new Button{Text="Remove Beta 4",Left=248,Top=262,Width=185,Height=54,FlatStyle=FlatStyle.Flat,Enabled=present};
      var cancel=new Button{Text="Cancel",Left=448,Top=262,Width=164,Height=54,FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Cancel};
      window.Controls.AddRange(new Control[]{logo,title,info,install,remove,cancel});window.CancelButton=cancel;
      Action<bool> run=uninstall=>{
       if(uninstall&&MessageBox.Show(window,"Remove Beta 4 and keep your data?",Product,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
       window.Enabled=false;window.UseWaitCursor=true;window.Update();
       try{string message=uninstall?setup.Remove():setup.Install();MessageBox.Show(message,Product);window.Close();}
       catch(Exception ex){MessageBox.Show(ex.Message,Product);Environment.ExitCode=1;window.Close();}
      };
      install.Click+=(s,e)=>run(false);remove.Click+=(s,e)=>run(true);
      Application.Run(window);
     }
    }
    return Environment.ExitCode;
   }catch(Exception ex){MessageBox.Show(ex.Message,Product);return 1;}
 }
}
