// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    static readonly string LocalPresets=Path.Combine(Core.Projects,"Presets");
    static readonly string[] PresetFormats={".vstpreset",".fxp",".fxb",".clap-preset",".carxp",".syx",".omnisphere",".keyscape",".trilian",".stylusrmx"};
    static readonly string InstrumentHost=Path.Combine(Core.Root,"packages","music-tools",
      "Carla-2.5.10-win64","Carla-2.5.10-win64","Carla","Carla.exe");
    void OpenInstrumentHost() {
      string path=InstrumentHost;
      if(Core.IsExecutable(path))OpenApplication(path);
      else Core.Open(Path.Combine(Core.Root,"docs","PORTABLE-MUSIC.md"));
    }
    string[] PresetLocations() {
      return (library==null?new[]{LocalPresets}:new[]{LocalPresets,Path.Combine(library,"Presets")})
        .Concat(prefs.Libraries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    void OpenPresetLibrary() {Navigate("Presets");}
    async void PresetPage() {
      var locations=PresetLocations();
      var search=Search("Find presets and instrument sessions");
      var list=Results("Preset files",280);
      var entries=new Entry[0];
      Action filter=()=>Filter(list,entries.OrderByDescending(entry=>Favorite(FavoriteKey("preset",entry.Path)))
        .Select(entry=>new Entry((Favorite(FavoriteKey("preset",entry.Path))?"★ ":"")+entry.Name,entry.Detail,entry.Path)),search.Text);
      search.TextChanged+=(s,e)=>filter();
      Actions(Do("Open preset folder",()=>{
        var entry=list.SelectedItem as Entry;
        if(entry==null){Directory.CreateDirectory(LocalPresets);Core.Open(LocalPresets);}
        else Core.Open(Path.GetDirectoryName(entry.Path));
      }),Do("Open Carla session",()=>{
        var entry=list.SelectedItem as Entry;
        if(entry==null||!File.Exists(entry.Path)||!Path.GetExtension(entry.Path).Equals(".carxp",StringComparison.OrdinalIgnoreCase)) {
          message.Text="Select a Carla session. Load other presets inside their own instrument.";return;
        }
        string host=InstrumentHost;
        if(!Core.IsExecutable(host))throw new FileNotFoundException("The instrument host is unavailable.");
        if(IsApplicationRunning(host)){
          OpenApplication(host);
          message.Text="Open the selected session from Carla’s File menu.";return;
        }
        StopPreview();
        var process=Process.Start(new ProcessStartInfo(host,Firmware.Quote(entry.Path)){
          UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(host)
        });
        if(process!=null)WatchApplication(process);
      }),Do("Toggle favorite",()=>{
        var entry=list.SelectedItem as Entry;
        if(entry!=null){ToggleFavorite(FavoriteKey("preset",entry.Path));filter();}
      }),Do("Instrument Mode",()=>Navigate("Instruments")));
      try {
        var files=await Task.Run(()=>locations.SelectMany(root=>Core.Walk(root,3,3000))
          .Where(path=>PresetFormats.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase)&&File.Exists(path))
          .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        if(list.IsDisposed)return;
        entries=files.Select(path=>new Entry(Path.GetFileNameWithoutExtension(path),Path.GetExtension(path)+" · "+Path.GetDirectoryName(path),path)).ToArray();
        filter();if(entries.Length==0)message.Text="No preset files found in the current library folders.";
      }catch(Exception error){Core.Log(error);if(!list.IsDisposed)message.Text="The preset library could not be read.";}
    }
  }
}
