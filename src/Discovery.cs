// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Sonus {
  internal static partial class Core {
    static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    internal static bool FolderAllowed(string p){
      if(String.IsNullOrWhiteSpace(p)||!Path.IsPathRooted(p))return false;
      string full=Path.GetFullPath(p);
      return full.TrimEnd('\\').Length>Path.GetPathRoot(full).TrimEnd('\\').Length &&
        Directory.Exists(full)&&(File.GetAttributes(full)&FileAttributes.ReparsePoint)==0;
    }
    internal static IEnumerable<string> FilesBelow(string folder,int depth,int cap){
      try{if(FolderAllowed(folder))return Walk(folder,depth,cap);}
      catch(Exception e) when(e is IOException||e is ArgumentException||e is UnauthorizedAccessException||e is NotSupportedException){}
      return Enumerable.Empty<string>();
    }

    // Parse only the PE header. A plausible binary is still just a host candidate.
    internal static string Architecture(string path,bool library){
      try{
        using(var f=new BinaryReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))){
          if(f.ReadUInt16()!=0x5a4d)return null;
          // e_lfanew points to the PE signature followed by the 20-byte COFF header.
          f.BaseStream.Position=60;
          int offset=f.ReadInt32();
          if(offset<64||offset>f.BaseStream.Length-24)return null;
          f.BaseStream.Position=offset;
          if(f.ReadUInt32()!=0x4550)return null;
          int machine=f.ReadUInt16(),sections=f.ReadUInt16();
          f.BaseStream.Position=offset+20;
          int optional=f.ReadUInt16(),flags=f.ReadUInt16();
          if((flags&2)==0||((flags&0x2000)!=0)!=library||sections<1||optional<96||
             offset+24L+optional+40L*sections>f.BaseStream.Length)return null;
          int magic=f.ReadUInt16();
          // Match the machine type to the optional header format (PE32 or PE32+).
          return machine==0x14c && magic==267 ? "x86" :
                 machine==0x8664 && magic==523 ? "x64" :
                 machine==0xaa64 && magic==523 ? "ARM64" : null;
        }
      }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is NotSupportedException){return null;}
    }
    internal static string PluginCpu(string path){
      if(!Directory.Exists(path))return Architecture(path,true);
      if(!path.EndsWith(".vst3",StringComparison.OrdinalIgnoreCase))return null;
      return FilesBelow(Path.Combine(path,"Contents"),2,100).Where(f=>CI.Equals(Path.GetExtension(f),".vst3"))
        .Select(f=>Architecture(f,true)).FirstOrDefault(a=>a!=null);
    }
    internal static IEnumerable<string> StandardPlugins(){
      foreach(var common in new[]{Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Common")})
        if(!String.IsNullOrEmpty(common))foreach(string kind in new[]{"VST3","CLAP"})yield return Path.Combine(common,kind);
    }
    internal static IEnumerable<string> PluginScan(Preferences prefs,IEnumerable<string> standard){
      var seen=new HashSet<string>(CI);
      foreach(var root in standard.Concat(prefs.PluginFolders).Concat(new[]{prefs.Vst2}).Distinct(CI))
      foreach(var file in FilesBelow(root,5,6000)){
        var ext=Path.GetExtension(file);
        if((CI.Equals(ext,".vst3")||CI.Equals(ext,".clap")||(CI.Equals(ext,".dll")&&
            (CI.Equals(root,prefs.Vst2)||prefs.PluginFolders.Contains(root,CI))))&&
            file.IndexOf(".vst3\\",StringComparison.OrdinalIgnoreCase)<0&&seen.Add(Path.GetFullPath(file))&&PluginCpu(file)!=null)
          yield return file;
      }
    }
    internal static IEnumerable<string> PluginPaths(Preferences p){return PluginScan(p,StandardPlugins());}

    internal sealed class Evidence {
      internal string Path,Name,Version,Origin;
      internal Evidence(string path,string name,string version,string origin){Path=path;Name=name;Version=version;Origin=origin;}
    }
    static string KeyName(string name){return new string((name??"").Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());}
    static bool Related(string title,string name){
      string key=KeyName(name),label=KeyName(title);
      if(key=="abletonlive12suite")key="abletonlive12";
      return key.Length>1&&label.StartsWith(key,StringComparison.Ordinal);
    }
    internal static void Registered(List<Evidence> found,MusicApp[] catalog,string name,string icon,string folder,string version){
      if(!catalog.Any(a=>Related(name,a.Name)))return;
      var match=Regex.Match(icon??"",@"^\s*""?(.*?\.exe)(?:""|,|\s|$)",RegexOptions.IgnoreCase);
      if(match.Success)found.Add(new Evidence(Environment.ExpandEnvironmentVariables(match.Groups[1].Value),name,version,"Windows"));
      foreach(string p in FilesBelow(Environment.ExpandEnvironmentVariables(folder??""),2,500).Where(IsExecutable))
        found.Add(new Evidence(p,name,version,"Windows"));
    }
    internal static void RegistryApps(RegistryKey parent,bool paths,MusicApp[] catalog,List<Evidence> found){
      if(parent==null)return;
      foreach(string key in parent.GetSubKeyNames()){
        try{
          using(var item=parent.OpenSubKey(key)){
            if(item==null)continue;
            string Value(string field){return Convert.ToString(item.GetValue(field));}
            if(paths){
              string path=Value(null).Trim('"');
              if(IsExecutable(path)&&catalog.Any(a=>Related(Path.GetFileNameWithoutExtension(key),a.Name)||Matches(a.Name,path)))
                found.Add(new Evidence(path,Path.GetFileNameWithoutExtension(key),"","App Paths"));
            }else Registered(found,catalog,Value("DisplayName"),Value("DisplayIcon"),Value("InstallLocation"),Value("DisplayVersion"));
          }
        }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException||e is ArgumentException){}
      }
    }
    internal static void StartLinks(IEnumerable<string> folders,MusicApp[] catalog,List<Evidence> found){
      var type=Type.GetTypeFromProgID("WScript.Shell");
      if(type==null)return;
      dynamic shell=Activator.CreateInstance(type);
      try{
        foreach(string file in folders.SelectMany(f=>FilesBelow(f,5,3000)).Where(f=>CI.Equals(Path.GetExtension(f),".lnk"))){
          string title=Path.GetFileNameWithoutExtension(file);
          if(!catalog.Any(a=>Related(title,a.Name)))continue;
          dynamic link=null;
          try{
            link=shell.CreateShortcut(file);
            found.Add(new Evidence((string)link.TargetPath,title,"","Start"));
          }catch(COMException){}
          finally{if(link!=null)Marshal.ReleaseComObject(link);}
        }
      }finally{Marshal.ReleaseComObject(shell);}
    }
    internal static MusicApp[] AppCatalog(){
      var apps=Json.Deserialize<MusicApp[]>(File.ReadAllText(Path.Combine(Root,"config","applications.json")));
      var extra=SoftwareCatalog.Read().Where(s=>!String.IsNullOrEmpty(s.Executable)||(s.Formats??new string[0]).Contains("Standalone")||
        new[]{"DAWs","Synthesizers","Samplers","Drum Machines","Instruments","Plugin Hosts","Audio Utilities","MIDI Utilities"}.Contains(s.Category))
        .Where(s=>!apps.Any(a=>CI.Equals(a.Name,s.Name))).Select(s=>new MusicApp{Name=s.Name,Publisher=s.Vendor,Source="Catalog",
          Mode=InstrumentCategory(s.Category)?"Standalone instrument":"Standalone"});
      return apps.Concat(extra).ToArray();
    }
    internal static bool InstrumentCategory(string category){return new[]{"Synthesizers","Samplers","Drum Machines","Instruments"}.Contains(category);}
    internal static IEnumerable<string> VendorRoots(IEnumerable<string> bases,MusicApp[] catalog){
      string[] vendors=catalog.SelectMany(a=>new[]{a.Name,a.Publisher}).Concat(new[]{"Ableton","Image-Line","Native Instruments","Propellerhead","Arturia","iLok","Steinberg","Cockos","Vital","VCV","PreSonus","Bitwig","Cakewalk"}).Select(KeyName).Where(v=>v.Length>=3).Distinct().ToArray();
      foreach(string root in bases.Where(s=>!String.IsNullOrEmpty(s)).Distinct(CI)){
        foreach(var folder in Children(root)){
          string leaf=KeyName(Path.GetFileName(folder));
          if(vendors.Any(v=>leaf.StartsWith(v,StringComparison.Ordinal)))yield return folder;
        }
      }
    }
    static Version RegisteredVersion(string value){Version version;return Version.TryParse(value,out version)?version:new Version(0,0);}
    internal static MusicApp[] SelectApps(Preferences prefs,MusicApp[] catalog,IEnumerable<Evidence> candidates){
      var result=new List<MusicApp>();
      var claimed=new HashSet<string>(CI);
      var manual=(prefs.Applications??new List<MusicApp>()).Where(a=>a!=null&&IsExecutable(a.Executable)).ToArray();
      foreach(var m in manual)if(claimed.Add(m.Executable)){m.Source="Manual";result.Add(m);}
      var found=new List<Tuple<Evidence,FileVersionInfo,Version>>();
      foreach(var c in candidates.Where(c=>IsExecutable(c.Path)).GroupBy(c=>c.Path,CI).Select(g=>g.First())){
        if(Architecture(c.Path,false)==null||Regex.IsMatch(Path.GetFileName(c.Path),@"(?i)^(setup|unins|update|crash|install|helper|repair)"))continue;
        try{
          var v=FileVersionInfo.GetVersionInfo(c.Path);
          found.Add(Tuple.Create(c,v,new Version(v.FileMajorPart,v.FileMinorPart,v.FileBuildPart,v.FilePrivatePart)));
        }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is System.ComponentModel.Win32Exception){}
      }
      foreach(var app in catalog){
        if(manual.Any(a=>CI.Equals(a.Name,app.Name)))continue;
        var best=found.Where(t=>{
          var c=t.Item1;var v=t.Item2;
          if(claimed.Contains(c.Path))return false;
          bool labeled=Related(c.Name,app.Name),product=Related(v.ProductName,app.Name)||Related(v.FileDescription,app.Name);
          string key=KeyName(app.Name),file=KeyName(Path.GetFileNameWithoutExtension(c.Path));
          bool exact=file==key||Matches(app.Name,c.Path)||key=="vitalbasic"&&file=="vital";
          bool original=!String.IsNullOrEmpty(v.OriginalFilename)&&KeyName(Path.GetFileNameWithoutExtension(v.OriginalFilename))==key;
          bool vendor=KeyName(app.Publisher).Length>=3&&KeyName(v.CompanyName).Contains(KeyName(app.Publisher));
          return exact&&(labeled||product||vendor||c.Origin=="Configured"||c.Origin=="Vendor")||
            product&&(original||labeled&&vendor&&file.StartsWith(key,StringComparison.Ordinal));
        }).OrderByDescending(t=>t.Item3).ThenByDescending(t=>RegisteredVersion(t.Item1.Version)).ThenBy(t=>t.Item1.Path,CI).FirstOrDefault();
        if(best==null){if(app.Source!="Catalog")result.Add(app);continue;}
        app.Executable=best.Item1.Path;claimed.Add(app.Executable);
        app.Version=String.IsNullOrEmpty(best.Item1.Version)?best.Item2.ProductVersion??best.Item3.ToString():best.Item1.Version;
        app.Source=best.Item1.Origin;
        result.Add(app);
      }
      return result.ToArray();
    }
    internal static MusicApp[] Discover(Preferences prefs,string[] extraDirectories=null){
      var catalog=AppCatalog();
      var candidates=new List<Evidence>();
      foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
      foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
      foreach(var name in new[]{"Uninstall","App Paths"}){
        try{
          using(var root=RegistryKey.OpenBaseKey(hive,view))
          using(var key=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\"+name))
            RegistryApps(key,name=="App Paths",catalog,candidates);
        }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){}
      }
      try{StartLinks(new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)},catalog,candidates);}
      catch(COMException){}
      string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      var roots=new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),local,Path.Combine(local,"Programs")};
      foreach(var folder in prefs.AppFolders.Concat(extraDirectories??new string[0]).Distinct(CI))
        candidates.AddRange(FilesBelow(folder,5,5000).Where(IsExecutable).Select(p=>new Evidence(p,"","","Configured")));
      foreach(var folder in VendorRoots(roots,catalog).Distinct(CI))
        candidates.AddRange(FilesBelow(folder,3,1400).Where(IsExecutable).Select(p=>new Evidence(p,"","","Vendor")));
      return SelectApps(prefs,catalog,candidates).Concat(SoftwareCatalog.Installed()).GroupBy(a=>a.Name,CI)
        .Select(g=>g.OrderByDescending(a=>a.Installed).First()).ToArray();
    }
  }
}
