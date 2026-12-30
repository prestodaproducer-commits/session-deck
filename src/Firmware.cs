// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  internal static class Firmware {
    internal static readonly string Library = Path.Combine(Core.Root,"firmware");
    internal static readonly string Imports = Path.Combine(Core.UserData,"Firmware","Imports");
    internal static readonly string States = Path.Combine(Core.UserData,"Firmware","States");
    internal static readonly string DefaultLive = Path.Combine(Core.Root,"packages","music-tools",
      "fm1-emu-0.5.1-windows-x86_64","fm1-emu-0.5.1-windows-x86_64","fm1-live.exe");
    internal static void VerifyRuntime(string path,string expected) {
      if(!Core.IsExecutable(path)||!String.Equals(Hash(path),expected,StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("The FM-1 emulation runtime is missing or differs from the verified release. Locate the supported engine under Settings → Discovery & import.");
    }
    internal const string LiveHash="4FBC833031A71E1603C97A25C1B212D53767D909F656D45133F893B58A951E5E";
    internal static string Live=DefaultLive;
    static string[] available;
    internal static bool SetInventory(DiscoveryReport report){
      bool changed=available==null||!available.SequenceEqual(report.FirmwareFiles)||Live!=(report.Runtime??DefaultLive);
      available=report.FirmwareFiles;Live=report.Runtime??DefaultLive;
      return changed;
    }
    internal static string[] Packages(bool includeCatalog=true) {
      if(available!=null)return available.Where(File.Exists).ToArray();
      return DiscoveryReport.Packages(Core.Children(Library).Concat(Core.Children(Imports)),out _);
    }
    internal static string Identity(string path) {
      using(var input=File.OpenRead(path)) {
        if(input.Length<960||input.Length>16*1024*1024)
          throw new InvalidDataException("The FM-1 package size is outside the supported range.");
        var header=new byte[960];
        int remaining=header.Length;
        while(remaining>0) {
          int count=input.Read(header,header.Length-remaining,remaining);
          if(count==0)throw new EndOfStreamException("Incomplete FM-1 package header.");
          remaining-=count;
        }
        int last=19;
        while(last>=0&&header[48*last+47]==0x7d)last--;
        var name=new StringBuilder();
        for(int i=0;i<=last;i++) {
          int value=(header[48*i+47]-i-1)&255;
          if(value<32||value>126)throw new InvalidDataException("Unrecognized FM-1 package header.");
          name.Append((char)value);
        }
        if(name.Length==0)throw new InvalidDataException("The FM-1 package has no identity.");
        if(last==19)
          throw new InvalidDataException("The package does not use the FM-1 header layout.");
        string identity=name.ToString();
        if(!identity.StartsWith("FM-1_",StringComparison.OrdinalIgnoreCase))
          throw new InvalidDataException("The package is for a different device.");
        return identity;
      }
    }
    internal static string DisplayName(string path) {
      string name=Path.GetFileNameWithoutExtension(path);
      return Path.GetDirectoryName(path)==Imports&&name.Length>65?name.Substring(0,name.Length-65):name;
    }
    internal static string Hash(string path) {
      using(var sha=SHA256.Create())
      using(var input=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
    }
    internal static string Import(string original,string folder) {
      if(!Path.GetExtension(original).Equals(".fwsc",StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Choose the original .fwsc file from its publisher.");
      Identity(original);
      Directory.CreateDirectory(folder);
      string temporary=Path.Combine(folder,Guid.NewGuid().ToString("N")+".import");
      try {
        File.Copy(original,temporary);
        Identity(temporary);
        string name=Path.GetFileNameWithoutExtension(original);
        string hash=Hash(temporary);
        if(String.Equals(folder,Imports,StringComparison.OrdinalIgnoreCase)) {
          string known=FirmwareCatalog.Read().Where(entry=>String.Equals(entry.SHA256,hash,StringComparison.OrdinalIgnoreCase))
            .Select(FirmwareCatalog.PathFor).FirstOrDefault(path=>path!=null&&Hash(path)==hash);
          if(known!=null)return known;
        }
        string destination=Path.Combine(folder,name.Substring(0,Math.Min(name.Length,100))+"-"+hash+".fwsc");
        if(!File.Exists(destination))File.Move(temporary,destination);
        else if(Hash(destination)!=hash)throw new IOException("The existing import differs from the original.");
        return destination;
      } finally {File.Delete(temporary);}
    }
    // Windows command-line escaping for quoted paths and device names.
    internal static string Quote(string argument) {
      var result=new StringBuilder("\"");
      int slashes=0;
      foreach(char character in argument) {
        if(character=='\\'){slashes++;continue;}
        result.Append('\\',character=='"'?slashes*2+1:slashes);
        result.Append(character);slashes=0;
      }
      return result.Append('\\',slashes*2).Append('"').ToString();
    }
  }

  internal sealed partial class Launcher {
    Process firmwareProcess;
    string runningFirmware, selectedFirmware, firmwareView;
    bool switchingFirmware;

    void FirmwarePage() {
      Line("FM-1 .fwsc packages run inside the Session Deck software emulator. Virtual flash is saved as a local file.");
      var devices=new[]{"All MIDI inputs","No MIDI input"}.Concat(Midi.Inputs()).ToArray();
      var device=Picker("FM-1 MIDI input");
      device.Items.AddRange(devices);
      int previous=Array.IndexOf(devices,prefs.FirmwareMidi);
      if(previous<0&&!String.IsNullOrEmpty(prefs.FirmwareMidi)){
        device.Items.Add(prefs.FirmwareMidi);
        previous=device.Items.Count-1;
      }
      device.SelectedIndex=previous<0?0:previous;
      device.SelectedIndexChanged+=(s,e)=>{prefs.FirmwareMidi=(string)device.SelectedItem;Core.Save(prefs);};
      var channel=Picker("FM-1 MIDI channel mapping");
      channel.Items.Add("Channel as sent");
      for(int i=1;i<=16;i++)channel.Items.Add("Map input to channel "+i);
      channel.SelectedIndex=Math.Max(0,Math.Min(16,prefs.FirmwareMidiChannel));
      channel.SelectedIndexChanged+=(s,e)=>{prefs.FirmwareMidiChannel=channel.SelectedIndex;Core.Save(prefs);};
      Line("Audio output · "+Audio.Default(false)+" · WASAPI shared");
      var view=Picker("Firmware library view");
      view.Items.AddRange(FirmwareViews);
      view.SelectedIndex=Math.Max(0,Array.IndexOf(FirmwareViews,firmwareView));
      var query=Search("Search firmware, version or developer");
      var list=Results("FM-1 firmware library",248);
      var library=FirmwareCatalog.Read();
      var installed=library.Select(item=>new {Item=item,Path=Firmware.Packages().FirstOrDefault(f=>String.Equals(f,FirmwareCatalog.PathFor(item),StringComparison.OrdinalIgnoreCase))}).ToArray();
      var known=installed.Where(item=>item.Path!=null).Select(item=>item.Path).ToArray();
      var local=Firmware.Packages(false).Where(path=>!known.Contains(path,StringComparer.OrdinalIgnoreCase)).Select(path=>{
        string identity;
        try {identity=Firmware.Identity(path);}catch(InvalidDataException){identity="Invalid package";}catch(IOException){identity="Invalid package";}catch(UnauthorizedAccessException){identity="Inaccessible package";}
        return new Entry(Firmware.DisplayName(path),identity+" · Local import",path,"Experimental");
      }).ToArray();
      var files=Firmware.Packages();
      Action show=()=>{
        string selected=selectedFirmware;
        string category=(string)view.SelectedItem;
        firmwareView=category;
        var entries=installed.Where(item=>category=="Firmware Updates" ? item.Path==null||!item.Item.LocalCore :
          item.Path!=null&&(category=="All Instruments"||
          category=="Experimental"&&(item.Item.Experimental||item.Item.Type=="Experimental")||
          category=="Favorites"&&Favorite(FavoriteKey("firmware",item.Path))||
          category=="Recently Used"&&prefs.RecentFirmware.Contains(item.Path,StringComparer.OrdinalIgnoreCase)||
          item.Item.Type==category))
          .Select(item=>new Entry(item.Item.Name+" "+item.Item.Version,
            String.Join(" · ",new[]{item.Item.Developer,item.Item.Type,item.Item.Status,
              item.Path!=null&&String.Equals(item.Path,runningFirmware,StringComparison.OrdinalIgnoreCase)?"Running":null,
              item.Item.License}.Where(value=>!String.IsNullOrWhiteSpace(value))),item.Path,item.Item.Type));
        if(category=="All Instruments"||category=="Experimental")entries=entries.Concat(local);
        if(category=="Favorites")entries=entries.Concat(local.Where(item=>Favorite(FavoriteKey("firmware",item.Path))));
        if(category=="Recently Used")entries=entries.Concat(local.Where(item=>prefs.RecentFirmware.Contains(item.Path,StringComparer.OrdinalIgnoreCase)))
          .OrderBy(item=>prefs.RecentFirmware.FindIndex(path=>String.Equals(path,item.Path,StringComparison.OrdinalIgnoreCase)));
        Filter(list,entries,query.Text,Math.Max(700,library.Length+local.Length));
        for(int i=0;i<list.Items.Count;i++)
          if(selected!=null&&((Entry)list.Items[i]).Path==selected){list.SelectedIndex=i;break;}
      };
      show();
      view.SelectedIndexChanged+=(s,e)=>show();
      query.TextChanged+=(s,e)=>show();
      var clocks=Picker("Selected firmware performance");
      clocks.Items.AddRange(new object[]{"Standard · 240 MHz","Lower load · 160 MHz","Balanced load · 200 MHz"});
      Action selectClock=()=>{
        var entry=list.SelectedItem as Entry;
        if(entry==null||entry.Path==null){clocks.Enabled=false;return;}
        clocks.Enabled=true;
        selectedFirmware=entry.Path;
        int clock=FirmwareClock(entry.Path);
        clocks.SelectedIndex=clock==160?1:clock==200?2:0;
      };
      selectClock();
      list.SelectedIndexChanged+=(s,e)=>selectClock();
      clocks.SelectionChangeCommitted+=(s,e)=>{
        var entry=list.SelectedItem as Entry;
        if(entry!=null&&entry.Path!=null&&clocks.SelectedIndex>=0) {
          if(prefs.FirmwareClocks==null)prefs.FirmwareClocks=new System.Collections.Generic.Dictionary<string,int>();
          prefs.FirmwareClocks[entry.Path]=new[]{240,160,200}[clocks.SelectedIndex];
          Core.Save(prefs);
          message.Text="Performance setting applies on the next launch of this firmware.";
        }
      };
      Action play=()=>{var entry=list.SelectedItem as Entry;if(entry!=null&&entry.Path!=null)StartFirmware(entry.Path,device.SelectedIndex==0?"all":device.SelectedIndex==1?"none":(string)device.SelectedItem);};
      list.DoubleClick+=(s,e)=>Safe(play);
      Actions(Do("Play selected firmware",play),Do("Import .fwsc…",()=>{
        using(var picker=new OpenFileDialog{Title="Choose an authorized FM-1 firmware package",Filter="FM-1 firmware (*.fwsc)|*.fwsc",CheckFileExists=true}) {
          if(picker.ShowDialog(this)!=DialogResult.OK)return;
          selectedFirmware=Firmware.Import(picker.FileName,Firmware.Imports);Refresh(true);
        }
      }),Do("Toggle favorite",()=>{
        var entry=list.SelectedItem as Entry;
        if(entry!=null&&entry.Path!=null){selectedFirmware=entry.Path;ToggleFavorite(FavoriteKey("firmware",entry.Path));Navigate("Firmware");}
      }),Do("Refresh devices and files",()=>{Navigate("Firmware");Refresh(true);}));
      Actions(Do("FM-1 folders & runtime",()=>Navigate("Discovery")),Do("Package details",()=>{
        var entry=list.SelectedItem as Entry;
        if(entry==null||entry.Path==null)return;
        var hash=Firmware.Hash(entry.Path);
        MessageBox.Show(this,Firmware.Identity(entry.Path)+"\\n"+entry.Path+"\\nSHA-256 "+hash+"\\nHeader checked. Compatibility requires the correct runtime.","Package details");
      }));
      Actions(Do("Audio output settings",()=>Core.Open("ms-settings:sound")),Do("Connected devices",()=>Navigate("Audio")),
        Do("FM-1 package files",()=>Core.Open(Firmware.Library)),Do("Saved settings",()=>{Directory.CreateDirectory(Firmware.States);Core.Open(Firmware.States);}),
        Do("Compatibility guide",()=>Core.Open(Path.Combine(Core.Root,"docs","PORTABLE-MUSIC.md"))));
      Actions(Do("Save state snapshot",()=>FirmwareSnapshot((list.SelectedItem is Entry?(list.SelectedItem as Entry).Path:null),false)),
        Do("Recall state snapshot",()=>FirmwareSnapshot((list.SelectedItem is Entry?(list.SelectedItem as Entry).Path:null),true)),
        Do("Open WAV recordings",()=>{Directory.CreateDirectory(FirmwareRecordings);Core.Open(FirmwareRecordings);}));
      Actions(Do("Check for FM-1 emulator packages",CheckFirmwareUpdates),Do("Back up virtual saves",BackupFirmwareData),
        Do("Library compatibility matrix",()=>Core.Open(Path.Combine(Core.Root,"docs","FIRMWARE-LIBRARY.md"))));
      Line("Catalog data · The Firmware Hub · CC BY 4.0 · adapted by Session Deck");
      if(!File.Exists(Firmware.Live))Line("The native FM-1 emulator is unavailable.");
      else if(files.Length==0)Line("Import a .fwsc package from its publisher.");
    }

    int FirmwareClock(string path) {
      int value;
      return prefs.FirmwareClocks!=null&&prefs.FirmwareClocks.TryGetValue(path,out value)&&(value==160||value==200)?value:240;
    }
    async void StartFirmware(string path,string midi,string stateFolder=null) {
      if(switchingFirmware)return;
      switchingFirmware=true;
      bool realSession=stateFolder==null;
      try {
        Firmware.Identity(path);
        string verifiedEngine=Firmware.Live;
        Firmware.VerifyRuntime(verifiedEngine,Firmware.LiveHash);
        if(midi!="all"&&midi!="none"&&!Midi.Inputs().Contains(midi,StringComparer.OrdinalIgnoreCase))
          throw new InvalidOperationException("The selected MIDI input is disconnected. Reconnect it or select another input.");
        if(firmwareProcess==null&&stateFolder==null) {
          using(var existing=FindApp(Firmware.Live)) {
            if(existing!=null) {
              IntPtr window=existing.MainWindowHandle;
              if(window!=IntPtr.Zero){if(IsIconic(window))ShowWindowAsync(window,9);SetForegroundWindow(window);}
              message.Text="An FM-1 session is already open. Close it to choose another engine.";
              return;
            }
          }
        }
        if(firmwareProcess!=null&&!firmwareProcess.HasExited) {
          if(String.Equals(path,runningFirmware,StringComparison.OrdinalIgnoreCase)){
            var window=firmwareProcess.MainWindowHandle;
            if(window!=IntPtr.Zero){if(IsIconic(window))ShowWindowAsync(window,9);SetForegroundWindow(window);}
            return;
          }
          if(!Confirm("Switch firmware? Close the current FM-1 window to save its settings and open the selected engine."))return;
          var active=firmwareProcess;
          int activeId=active.Id;
          if(!active.CloseMainWindow()||!await Task.Run(()=>WaitForFirmwareExit(activeId))){
            if(!IsDisposed)message.Text="Close the current FM-1 window before switching.";
            return;
          }
        }
        if(IsDisposed)return;
        if(!File.Exists(path))throw new FileNotFoundException("The firmware package moved or was removed.");
        stateFolder=stateFolder??Firmware.States;
        Directory.CreateDirectory(stateFolder);
        string hash=Firmware.Hash(path);
        string state=Path.Combine(stateFolder,hash+".bin");
        StopPreview();
        string chip=FirmwareCatalog.Read().Where(item=>!item.LocalCore&&String.Equals(FirmwareCatalog.PathFor(item),path,StringComparison.OrdinalIgnoreCase))
          .Select(item=>item.Chip).FirstOrDefault(value=>value=="p25q80"||value=="uc25hq80");
        Firmware.VerifyRuntime(verifiedEngine,Firmware.LiveHash);
        var info=new ProcessStartInfo(verifiedEngine) {
          Arguments="--fwsc "+Firmware.Quote(path)+" --midi "+Firmware.Quote(midi)+" --flash "+Firmware.Quote(state)+
            " --midi-ch "+Math.Max(0,Math.Min(16,prefs.FirmwareMidiChannel))+" --mhz "+FirmwareClock(path)+(chip==null?"":" --flash-chip "+chip),
          RedirectStandardError=true,UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=stateFolder
        };
        if(stateFolder!=Firmware.States)info.EnvironmentVariables["USERPROFILE"]=stateFolder;
        var process=Process.Start(info);
        if(process==null)throw new InvalidOperationException("Windows did not start the FM-1 emulator.");
        firmwareProcess=process;runningFirmware=path;selectedFirmware=path;
        firmwareReturnHome=false;
        if(realSession) {
          prefs.RecentFirmware.RemoveAll(item=>String.Equals(item,path,StringComparison.OrdinalIgnoreCase));
          prefs.RecentFirmware.Insert(0,path);
          if(prefs.RecentFirmware.Count>20)prefs.RecentFirmware.RemoveRange(20,prefs.RecentFirmware.Count-20);
          Core.Save(prefs);
        }
        firmwareStrip=new FirmwareStrip(this,process,path,hash,realSession);
        firmwareStrip.StartMonitoring();
        process.ErrorDataReceived+=(s,e)=>ReadFirmwareStatus(process,e.Data);
        process.BeginErrorReadLine();
        if(current=="Firmware")Navigate("Firmware");
        WatchFirmware(process);
      }catch(Exception error){Core.Log(error);if(!IsDisposed)message.Text=error.Message;}
      finally{switchingFirmware=false;}
    }


    internal void TestPortable(string report) {
      string folder=Path.Combine(Path.GetDirectoryName(report),"run-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(folder);
      string firmware=Firmware.Packages().First(path=>Path.GetFileName(path).StartsWith("felucca-",StringComparison.OrdinalIgnoreCase));
      string originalHash=Firmware.Hash(firmware);
      string imported=Firmware.Import(firmware,folder);
      if(Firmware.Import(firmware,folder)!=imported||Firmware.Hash(imported)!=originalHash||Firmware.Hash(firmware)!=originalHash)
        throw new InvalidOperationException("Firmware import failed to preserve bytes or deduplicate.");
      string malformed=Path.Combine(folder,"malformed.fwsc");
      File.WriteAllBytes(malformed,new byte[1000]);
      try {Firmware.Import(malformed,folder);throw new InvalidOperationException("Invalid package imported.");}
      catch(InvalidDataException){}
      Show();Application.DoEvents();Navigate("Firmware");Application.DoEvents();
      var list=Descendants(body).OfType<ListBox>().Single();
      var testView=Descendants(body).OfType<ComboBox>().First(item=>item.AccessibleName=="Firmware library view");
      testView.SelectedItem="Firmware Updates";
      Application.DoEvents();
      var unavailable=list.Items.Cast<Entry>().FirstOrDefault(item=>item.Path==null);
      if(unavailable!=null){
        list.SelectedItem=unavailable;
        var clock=Descendants(body).OfType<ComboBox>().First(item=>item.AccessibleName=="Selected firmware performance");
        if(clock.Enabled)throw new InvalidOperationException("An unavailable package exposed performance controls.");
      }
      testView.SelectedItem="All Instruments";
      if(!list.Items.Cast<Entry>().Any(item=>item.Detail.IndexOf("Felucca",StringComparison.OrdinalIgnoreCase)>=0 || item.Name.IndexOf("Felucca",StringComparison.OrdinalIgnoreCase)>=0))throw new InvalidOperationException("Firmware inventory missing identity.");
      try {
        StartFirmware(firmware,"none",folder);
        WaitForPortable(()=>firmwareProcess!=null&&firmwareProcess.MainWindowHandle!=IntPtr.Zero,9000,"Emulator window");
        int firstId=firmwareProcess.Id;
        StartFirmware(firmware,"none",folder);
        if(firmwareProcess.Id!=firstId)throw new InvalidOperationException("Duplicate emulator launched.");
        if(!firmwareProcess.CloseMainWindow())throw new InvalidOperationException("Could not close emulator.");
        WaitForPortable(()=>firmwareProcess==null,9000,"Emulator exit");
        string flash=Path.Combine(folder,originalHash+".bin");
        if(!File.Exists(flash)||new FileInfo(flash).Length<100000)throw new InvalidOperationException("Emulator did not persist flash state.");
        StartFirmware(firmware,"none",folder);
        WaitForPortable(()=>firmwareProcess!=null&&firmwareProcess.MainWindowHandle!=IntPtr.Zero,9000,"Emulator relaunch");
        if(!firmwareProcess.CloseMainWindow())throw new InvalidOperationException("Could not close relaunched emulator.");
        WaitForPortable(()=>firmwareProcess==null,9000,"Emulator second exit");
        if(!File.Exists(flash)||File.Exists(flash+".tmp")||!Visible||TopMost)
          throw new InvalidOperationException("Flash persistence or application lifecycle.");
        Navigate("Presets");
        WaitForPortable(()=>message.Text.Contains("preset files")||Descendants(body).OfType<ListBox>().Any(view=>view.Items.Count>0),5000,"Preset library scan");
        File.WriteAllLines(report,new[]{
          "PASS publisher FM-1 package import preserved bytes, deduplicated, and rejected invalid package.",
          "PASS firmware inventory showed package identity.",
          "PASS first native launch, duplicate suppression, graceful return, per-package state write, reopen, and second state write.",
          "PASS preset library routed from the console."
        });
      } finally {
        if(firmwareProcess!=null&&!firmwareProcess.HasExited)firmwareProcess.CloseMainWindow();
      }
    }
    static void WaitForPortable(Func<bool> condition,int milliseconds,string stage) {
      var wait=Stopwatch.StartNew();
      while(wait.ElapsedMilliseconds<milliseconds) {
        Application.DoEvents();
        if(condition())return;
        System.Threading.Thread.Sleep(30);
      }
      throw new InvalidOperationException(stage+" timed out.");
    }

    static bool WaitForFirmwareExit(int id) {
      try {using(var process=Process.GetProcessById(id))return process.WaitForExit(4500);}
      catch(ArgumentException){return true;}
    }

    void ReadFirmwareStatus(Process process,string line) {
      if(line==null||IsDisposed||!IsHandleCreated)return;
      bool recording=line.StartsWith("recording to ",StringComparison.Ordinal);
      bool ended=line.StartsWith("recorded ",StringComparison.Ordinal)||line.StartsWith("recording: ",StringComparison.Ordinal);
      if(!recording&&!ended)return;
      try {
        BeginInvoke((Action)(()=>{
          if(!ReferenceEquals(firmwareProcess,process)||firmwareStrip==null)return;
          firmwareStrip.UpdateRecording(recording);
          if(line.StartsWith("recording: ",StringComparison.Ordinal))message.Text=line;
        }));
      }catch(InvalidOperationException){}
    }
    async void WatchFirmware(Process process) {
      try {
        int pid=process.Id;
        await Task.Run(()=>process.WaitForExit());
        int code=process.ExitCode;
        if(!ReferenceEquals(firmwareProcess,process))return;
        firmwareProcess=null;runningFirmware=null;
        if(firmwareStrip!=null){firmwareStrip.Dispose();firmwareStrip=null;}
        if(IsDisposed||switchingFirmware)return;
        if(firmwareReturnHome){
          firmwareReturnHome=false;
          ShowLauncher();Navigate("Home");return;
        }
        uint foregroundPid;var foreground=GetForegroundWindow();
        GetWindowThreadProcessId(foreground,out foregroundPid);
        if(foreground==IntPtr.Zero||foreground==GetShellWindow()||foregroundPid==pid)ShowLauncher();
        if(current=="Firmware")Navigate("Firmware");
        if(code!=0)message.Text="FM-1 exited with code "+code+". Check the selected package or MIDI route.";
      }catch(Exception error){Core.Log(error);}
      finally{process.Dispose();}
    }
  }
}
