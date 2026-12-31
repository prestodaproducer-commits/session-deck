// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  public sealed class FirmwareCatalogEntry {
    public string Key {get;set;}
    public string Name {get;set;}
    public string Version {get;set;}
    public string Developer {get;set;}
    public string Type {get;set;}
    public string License {get;set;}
    public string Status {get;set;}
    public string Source {get;set;}
    public string File {get;set;}
    public string SHA256 {get;set;}
    public string Chip {get;set;}
    public bool Experimental {get;set;}
    public bool LocalCore {get;set;}
  }
  internal static class FirmwareCatalog {
    // Restrict the optional external script to the two archived project revisions.
    internal static void VerifyHelper(string path) {
      if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
        throw new InvalidDataException("Missing or linked FM-1 catalog helper.");
      string digest=Firmware.Hash(path);
      if(digest!="AE7612329DD9D0B08EF7A0D3D36EAE2D12FE5D32F0191D2DA52D75AB1E8D8D75"&&
         digest!="379C15843A73579812B7F6450F4BD34F4B74F84C19C27C0C6FE6C01805F061A4")
        throw new InvalidDataException("The FM-1 catalog helper does not match the supported installation. No refresh started.");
    }
    internal static FirmwareCatalogEntry[] Read() {
      string catalog=Path.Combine(Firmware.Library,"catalog.json");
      if(!System.IO.File.Exists(catalog))return new FirmwareCatalogEntry[0];
      try {
        using(var stream=new FileStream(catalog,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var reader=new StreamReader(stream))
          return Core.Json.Deserialize<FirmwareCatalogEntry[]>(reader.ReadToEnd())??new FirmwareCatalogEntry[0];
      }
      catch(IOException){return new FirmwareCatalogEntry[0];}
      catch(ArgumentException error){Core.Log(error);return new FirmwareCatalogEntry[0];}
    }
    internal static string PathFor(FirmwareCatalogEntry entry) {
      if(entry==null||String.IsNullOrWhiteSpace(entry.File)||Path.IsPathRooted(entry.File))return null;
      string path=Path.GetFullPath(Path.Combine(Firmware.Library,entry.File));
      if(!path.StartsWith(Firmware.Library+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
         !".fwsc".Equals(Path.GetExtension(path),StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return null;
      return path;
    }
  }
  internal sealed partial class Launcher {
    Process firmwareUpdate;
    static readonly string[] FirmwareViews={"All Instruments","Factory Firmware","Synthesizers","Grooveboxes",
      "Drum Machines","Samplers","Experimental","Favorites","Recently Used","Firmware Updates"};

    async void CheckFirmwareUpdates() {
      if(Core.Isolated){message.Text="Updates and installation are disabled in the isolated candidate.";return;}
      if(firmwareUpdate!=null){message.Text="The publisher check is already running.";return;}
      try {
        var script=Path.Combine(Core.Root,"scripts","FirmwareLibrary.mjs");
        if(!File.Exists(script))throw new FileNotFoundException("The firmware update utility is missing.");
        string runtime=Path.Combine(Core.Root,"packages","music-tools","firmware-runtime","node.exe");
        if(!File.Exists(runtime))throw new FileNotFoundException("The verified firmware update runtime is unavailable.");
        // Hold the verified inputs for the lifetime of the helper, including asynchronous startup.
        int code;
        using(var node=new FileStream(runtime,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var helper=new FileStream(script,FileMode.Open,FileAccess.Read,FileShare.Read)){
          Firmware.VerifyRuntime(runtime,"86FC4785327DB5F5C7558DC6156C543B433C313E813A222E088086222AB4AFA6");
          Firmware.VerifyRuntime(Firmware.Live,Firmware.LiveHash);
          FirmwareCatalog.VerifyHelper(script);
          var info=new ProcessStartInfo(runtime,Firmware.Quote(script)+" --refresh --retry") {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Core.Root
          };
          using(var process=Process.Start(info)){
            if(process==null)throw new InvalidOperationException("The firmware publisher check could not start.");
            firmwareUpdate=process;
            try {
              message.Text="Checking and testing eligible public releases. Installed versions remain available.";
              await Task.Run(()=>process.WaitForExit());
              code=process.ExitCode;
            } finally { firmwareUpdate=null; }
          }
        }
        if(IsDisposed||current!="Firmware")return;
        Navigate("Firmware");
        message.Text=code==0?"Publisher check finished. Review Firmware Updates.":"The check is already running or could not complete. See the compatibility guide.";
      }catch(Exception error){Core.Log(error);if(!IsDisposed)message.Text=error.Message;}
    }
    void BackupFirmwareData() {
      using(var engine=FindApp(Firmware.Live)){
        if(engine!=null||switchingFirmware){message.Text="Close FM-1 to include its final saved state.";return;}
      }
      if(!Directory.Exists(Firmware.States)){message.Text="There are no virtual FM-1 saves yet.";return;}
      using(var picker=new FolderBrowserDialog {Description="Choose a local folder for virtual FM-1 saves",ShowNewFolderButton=true}){
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        string target=Path.GetFullPath(Path.Combine(picker.SelectedPath,"Session Deck-FM1-Saves-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")));
        if(target.StartsWith(Firmware.States+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
           Directory.Exists(target))throw new IOException("Choose a different backup folder.");
        Directory.CreateDirectory(target);
        int copied=0;
        foreach(string source in Core.Walk(Firmware.States,4,5000).Where(File.Exists)){
          string format=Path.GetExtension(source);
          if(format!=".bin"&&format!=".fm1state"&&format!=".previous")continue;
          string relative=source.Substring(Firmware.States.Length+1);
          string destination=Path.Combine(target,relative);
          Directory.CreateDirectory(Path.GetDirectoryName(destination));
          File.Copy(source,destination,false);
          if(Firmware.Hash(source)!=Firmware.Hash(destination))throw new IOException("The copied FM-1 save did not verify.");
          copied++;
        }
        message.Text="Verified "+copied+" saved state files in "+target;
      }
    }
  }
}
