// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Sonus {
  // Shared by Setup and Desktop Mode. Only Start entries carry the edition.
  internal static class ReturnShortcut {
    internal const string Name="Return to Session Deck";
    internal const string Arguments="--workstation --return";
    const RegexOptions IgnoreCase=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}

    // A matching name alone does not establish ownership of a desktop link.
    // Check the return arguments and the target, including previous install paths.
    static bool Managed(object shell,string path,string exe,string local,string legacy){
      if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
      dynamic link=null;
      try{
        link=((dynamic)shell).CreateShortcut(path);
        string target=link.TargetPath;
        if((string)link.Arguments!=Arguments||String.IsNullOrEmpty(target))return false;
        if(Same(target,exe)||Same(target,Path.Combine(legacy,@"build\SonusDeck.exe")))return true;
        string prefix=local.TrimEnd('\\')+"\\";
        return target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&
          Regex.IsMatch(target.Substring(prefix.Length),@"^SessionDeck-Beta[0-9]+(?:-Mod\\build\\DeckMod|(?:-Public)?\\build\\SonusDeck)\.exe$",IgnoreCase);
      }catch(COMException){return false;}
      finally{if(link!=null)Marshal.ReleaseComObject(link);}
    }

    internal static void Ensure(string desktop,string local,string legacy,string exe){
      if(!Directory.Exists(desktop)||!File.Exists(exe))throw new IOException("Desktop or installed launcher unavailable.");
      string path=Path.Combine(desktop,Name+".lnk");
      string tmp=Path.Combine(desktop,Guid.NewGuid().ToString("N")+".lnk");
      dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
      var removed=new Dictionary<string,byte[]>();
      try{
        bool replace=File.Exists(path);
        if(replace&&!Managed(shell,path,exe,local,legacy))
          throw new IOException("Another shortcut occupies "+path+". Rename it before retrying.");
        dynamic link=shell.CreateShortcut(tmp);
        try{
          link.TargetPath=exe;
          link.WorkingDirectory=Path.GetDirectoryName(exe);
          link.Arguments=Arguments;
          link.Description=Name;
          link.IconLocation=exe+",0";
          link.Save();
        }finally{Marshal.ReleaseComObject(link);}
        link=shell.CreateShortcut(tmp);
        try{
          if(!Same((string)link.TargetPath,exe)||(string)link.Arguments!=Arguments)
            throw new IOException("Return shortcut verification failed.");
        }finally{Marshal.ReleaseComObject(link);}
        // Keep the original link bytes until the replacement is in place.
        foreach(string old in Directory.GetFiles(desktop,Name+" *.lnk")){
          if(!Regex.IsMatch(Path.GetFileName(old),@"^Return to Session Deck(?: Mod)? Beta [0-9]+(?: \((?:Public|Unofficial)\))?\.lnk$",IgnoreCase)
             ||!Managed(shell,old,exe,local,legacy))continue;
          removed.Add(old,File.ReadAllBytes(old));
          File.Delete(old);
        }
        if(replace)File.Replace(tmp,path,null);else File.Move(tmp,path);
      }catch{
        foreach(var item in removed)if(!File.Exists(item.Key)){
          using(var file=File.Open(item.Key,FileMode.CreateNew,FileAccess.Write))file.Write(item.Value,0,item.Value.Length);
        }
        throw;
      }finally{
        Marshal.ReleaseComObject(shell);
        if(File.Exists(tmp))File.Delete(tmp);
      }
    }
  }
}
