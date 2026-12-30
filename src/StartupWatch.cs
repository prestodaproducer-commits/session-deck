// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  internal static class StartupWatch {
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    const int ShuttingDown=0x2000, DebugTerminateProcess=0x40010004;

    internal static void Attach() {
      string path=Application.ExecutablePath;
      int pid; long ticks;
      using(var app=Process.GetCurrentProcess()) {
        pid=app.Id;ticks=app.StartTime.ToUniversalTime().Ticks;
      }
      Task.Run(()=>{
        try {
          string args=String.Format(CultureInfo.InvariantCulture,"--watch-session {0} {1}",pid,ticks);
          using(var watcher=Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false})){}
        }catch(Exception error){Core.Log(error);}
      });
    }
    internal static int Run(string[] arguments) {
      int pid;long ticks;
      if(!Int32.TryParse(arguments[1],out pid)||!Int64.TryParse(arguments[2],out ticks))return 1;
      try {
        using(var watched=Process.GetProcessById(pid)) {
          if(watched.StartTime.ToUniversalTime().Ticks!=ticks)return 0;
          if(watched.Handle==IntPtr.Zero)return 0;
          watched.WaitForExit();
          if(watched.ExitCode==0||watched.ExitCode==DebugTerminateProcess||GetSystemMetrics(ShuttingDown)!=0)return 0;
          Core.Log(new InvalidOperationException("Session Deck launcher exited with code "+watched.ExitCode+"; retrying once."));
        }
        using(var retry=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--recover-sign-in"){UseShellExecute=false})) {
          retry.WaitForExit();
          if(retry.ExitCode!=0&&GetSystemMetrics(ShuttingDown)==0)
            Core.Log(new InvalidOperationException("Session Deck retry ended with exit code "+retry.ExitCode+"."));
          return retry.ExitCode;
        }
      }catch(ArgumentException){return 0;}
      catch(Exception error){Core.Log(error);return 1;}
    }
  }
}
