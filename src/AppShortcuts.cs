// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace Sonus {
  internal static class AppShortcuts {
    internal static void CreateDesktopReturn() {
      string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
      if(String.IsNullOrEmpty(desktop))throw new DirectoryNotFoundException("Windows Desktop is unavailable.");
      Core.RequireInstalled();
      ReturnShortcut.Ensure(desktop,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Path.Combine(Path.GetPathRoot(Environment.SystemDirectory),"SONUS-DECK"),Application.ExecutablePath);
    }
    internal static string Folder {
      get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"SONUS Applications");}
    }
    static string ShortcutName(MusicApp app) {
      var invalid=Path.GetInvalidFileNameChars();
      string name=new String((app.Name??"Application").Select(c=>invalid.Contains(c)?'_':c).Take(54).ToArray()).Trim().TrimEnd('.');
      if(name.Length==0)name="Application";
      using(var sha=SHA256.Create()) {
        string suffix=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(app.Executable.ToUpperInvariant())),0,4).Replace("-","");
        return name+" ("+suffix+").lnk";
      }
    }
    internal static string Set(MusicApp app,bool create,string folder=null,string shortcutName=null,string arguments=null,string icon=null) {
      Core.RequireInstalled();
      if(String.IsNullOrEmpty(app.Executable)||!Path.IsPathRooted(app.Executable)||(create&&!Core.IsExecutable(app.Executable)))
        throw new FileNotFoundException("Select an installed application with a valid executable.");
      folder=folder??Folder;
      string path=Path.Combine(folder,shortcutName??ShortcutName(app));
      if(!create&&!File.Exists(path))return path;
      if(create)Directory.CreateDirectory(folder);
      Type shellType=Type.GetTypeFromProgID("WScript.Shell");
      if(shellType==null)throw new InvalidOperationException("Windows shortcuts are unavailable.");
      object shell=Activator.CreateInstance(shellType),link=null;
      try {
        link=shellType.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
        Type type=link.GetType();
        if(File.Exists(path)) {
          string target=Convert.ToString(type.InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null));
          if(!String.Equals(target,app.Executable,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The existing shortcut points to a different application.");
        }
        if(create) {
          type.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{app.Executable});
          type.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(app.Executable)});
          type.InvokeMember("Description",BindingFlags.SetProperty,null,link,new object[]{"Session Deck · "+app.Name});
          if(arguments!=null)type.InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{arguments});
          if(icon!=null)type.InvokeMember("IconLocation",BindingFlags.SetProperty,null,link,new object[]{icon+",0"});
          type.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
        }else File.Delete(path);
        return path;
      }finally{
        if(link!=null&&Marshal.IsComObject(link))Marshal.ReleaseComObject(link);
        if(Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);
      }
    }
  }
}
