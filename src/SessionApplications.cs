// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();

    static Process FindApp(string executable) {
      if(!Core.IsExecutable(executable))return null;
      int session=Process.GetCurrentProcess().SessionId;
      Process found=null;
      foreach(var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable))) {
        try {
          if(found==null&&process.SessionId==session&&String.Equals(process.MainModule.FileName,executable,StringComparison.OrdinalIgnoreCase))
            found=process;
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        if(found!=process)process.Dispose();
      }
      return found;
    }
    bool IsApplicationRunning(string executable){using(var process=FindApp(executable))return process!=null;}
    void CloseApplication(string executable) {
      using(var process=FindApp(executable)) {
        message.Text=process!=null&&process.CloseMainWindow()?"Close requested. Check the application for prompts.":"No application window is ready to close.";
      }
    }
    void OpenApplication(string executable,string arguments=null,string workingDirectory=null) {
      if(!Core.IsExecutable(executable))throw new FileNotFoundException("The application was moved or removed.",executable);
      using(var found=String.IsNullOrWhiteSpace(arguments)?FindApp(executable):null) {
        if(found!=null) {
          IntPtr window=found.MainWindowHandle;
          if(window==IntPtr.Zero){message.Text="The application process is already starting.";return;}
          if(IsIconic(window))ShowWindowAsync(window,9);
          SetForegroundWindow(window);return;
        }
      }
      string folder=String.IsNullOrWhiteSpace(workingDirectory)?Path.GetDirectoryName(executable):workingDirectory;
      if(!Directory.Exists(folder))throw new DirectoryNotFoundException("The shortcut working directory is unavailable.");
      StopPreview();
      var process=Process.Start(new ProcessStartInfo(executable,arguments??""){UseShellExecute=true,WorkingDirectory=folder});
      if(process!=null)WatchApplication(process);
    }
    async void WatchApplication(Process process) {
      try {
        int pid=process.Id;
        await Task.Run(()=>process.WaitForExit());
        if(IsDisposed||!Visible)return;
        IntPtr foreground=GetForegroundWindow();
        uint foregroundPid;GetWindowThreadProcessId(foreground,out foregroundPid);
        if(foreground==IntPtr.Zero||foreground==GetShellWindow()||foregroundPid==pid)ShowLauncher();
        if(ContainsFocus&&current=="Studio")Navigate("Studio");
      }catch(Exception error){Core.Log(error);}
      finally{process.Dispose();}
    }
  }
}
