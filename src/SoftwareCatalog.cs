// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  public sealed class SoftwareRecord {
    public string Id {get;set;}
    public string Name {get;set;}
    public string Vendor {get;set;}
    public string Category {get;set;}
    public string Description {get;set;}
    public string Tags {get;set;}
    public string License {get;set;}
    public string Terms {get;set;}
    public string Account {get;set;}
    public string ProductPage {get;set;}
    public string DownloadPage {get;set;}
    public string DownloadUrl {get;set;}
    public string Review {get;set;}
    public string InstallerType {get;set;}
    public string Compatibility {get;set;}
    public string Redistribution {get;set;}
    public string Version {get;set;}
    public string SHA256 {get;set;}
    public string Architecture {get;set;}
    public string Executable {get;set;}
    public string Internet {get;set;}
    public string[] Formats {get;set;}
    public long? DownloadSize {get;set;}
    public long? EstimatedInstalledBytes {get;set;}
  }
  public sealed class SoftwareQueueState {
    public string Id {get;set;}
    public string Version {get;set;}
    public string State {get;set;}
    public string Detail {get;set;}
    public string Executable {get;set;}
  }
  internal static class SoftwareCatalog {
    internal static readonly string Data=Path.Combine(Core.ProductionData,"Software");
    internal static SoftwareRecord[] Read(){
      string path=Path.Combine(Core.Root,"config","software-catalog.json");
      if(!File.Exists(path))return new SoftwareRecord[0];
      try{return Core.Json.Deserialize<SoftwareRecord[]>(File.ReadAllText(path))??new SoftwareRecord[0];}
      catch(ArgumentException error){Core.Log(error);return new SoftwareRecord[0];}
      catch(IOException error){Core.Log(error);return new SoftwareRecord[0];}
    }
    internal static SoftwareQueueState[] Queue(){
      var state=new List<SoftwareQueueState>();
      foreach(string file in Core.Children(Path.Combine(Data,"Queue")).Where(path=>Path.GetExtension(path)==".json")){
        try{
          using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
          using(var reader=new StreamReader(input)){
            var item=Core.Json.Deserialize<SoftwareQueueState>(reader.ReadToEnd());
            if(item!=null&&!String.IsNullOrWhiteSpace(item.Id))state.Add(item);
          }
        }catch(IOException){}catch(ArgumentException error){Core.Log(error);}
      }
      return state.ToArray();
    }
    internal static bool Portable(SoftwareQueueState state){
      string root=Path.Combine(Data,"Installed")+Path.DirectorySeparatorChar;
      return state!=null&&state.State=="Installed"&&Core.IsExecutable(state.Executable)&&
        Path.GetFullPath(state.Executable).StartsWith(root,StringComparison.OrdinalIgnoreCase);
    }
    internal static MusicApp[] Installed()
    {
      var state=Queue().Where(Portable).ToArray();
      if(state.Length==0)return new MusicApp[0];
      return (from record in Read()
        join machine in state on record.Id equals machine.Id
        select new MusicApp {Name=record.Name,Publisher=record.Vendor,Version=machine.Version,
          Source=record.ProductPage,Mode=record.Category=="Synthesizers"?"Standalone instrument":"Standalone",Executable=machine.Executable}).ToArray();
    }
  }
  internal sealed partial class Launcher {
    string softwareCategory="Featured";
    string softwareSelected;
    bool softwareChanging;
    internal static readonly string[] SoftwareFilters={"Featured","Installed","Updates","Free Software","Open Source","DAWs","Synthesizers","Instruments","Drum Machines","Samplers","Effects","Plugin Hosts","Audio Utilities","MIDI Utilities","Sample Libraries","Vendor Managers","FM-1 Firmware","Commercial Software","Trials","Favorites","Download Queue","Dependencies"};

    MusicApp InstalledSoftware(SoftwareRecord record){
      return apps.FirstOrDefault(app=>app.Installed&&String.Equals(app.Name,record.Name,StringComparison.OrdinalIgnoreCase));
    }
    string SoftwareStatus(SoftwareRecord record,SoftwareQueueState state){
      var app=InstalledSoftware(record);
      Version installed,currentVersion;
      if(app!=null&&Version.TryParse(app.Version,out installed)&&Version.TryParse(record.Version,out currentVersion)&&installed<currentVersion)
        return "Update available";
      if(app!=null||SoftwareCatalog.Portable(state))return "Installed";
      if(state!=null)return state.State??"Unverified";
      if(record.Review==null||record.Review.StartsWith("Publisher link queued",StringComparison.Ordinal))return "Unverified";
      return record.DownloadUrl!=null?"Available":"Publisher workflow";
    }
    bool FilterSoftware(SoftwareRecord record,SoftwareQueueState state,string filter){
      if(filter=="Featured")return new[]{"surge-xt","dexed","lmms","audacity","fl-studio","native-access","arturia-software-center","carla"}.Contains(record.Id);
      if(filter=="Installed")return SoftwareStatus(record,state)=="Installed";
      if(filter=="Updates")return SoftwareStatus(record,state)=="Update available";
      if(filter=="Open Source")return record.License=="Open source";
      if(filter=="Free Software")return new[]{"Open source","Free tier","Freeware"}.Contains(record.License);
      if(filter=="Trials")return record.License=="Trial"||record.License=="Evaluation";
      if(filter=="Favorites")return Favorite(FavoriteKey("software",record.Id));
      if(filter=="Download Queue")return state!=null;
      return record.Category==filter;
    }
    static string SizeLabel(long? bytes){return bytes.HasValue?(bytes.Value/1048576d).ToString("0.#")+" MiB":"Publisher estimate pending";}
    void InstallPage(){
      var software=SoftwareCatalog.Read();
      var state=SoftwareCatalog.Queue();
      Heading("Software catalog");
      var categories=Picker("Catalog category");
      categories.Items.AddRange(SoftwareFilters);
      categories.SelectedItem=SoftwareFilters.Contains(softwareCategory)?softwareCategory:"Featured";
      var search=Search("Search name, format, vendor, or license");
      var results=Results("Catalog products",216);
      var details=Line("");
      var action=Actions(Do("Open publisher",()=>{
        var row=results.SelectedItem as Entry;if(row==null)return;
        var item=software.Single(x=>x.Id==row.Path);
        Uri url;if(Uri.TryCreate(item.DownloadPage,UriKind.Absolute,out url)&&url.Scheme==Uri.UriSchemeHttps)Core.Open(url.AbsoluteUri);
        else throw new IOException("The official source requires manual review before opening.");
      }),Do("Queue verified download",()=>{
        var row=results.SelectedItem as Entry;if(row==null)return;
        var item=software.Single(x=>x.Id==row.Path);
        if(String.IsNullOrWhiteSpace(item.DownloadUrl)||String.IsNullOrWhiteSpace(item.SHA256)){
          message.Text="Use the official publisher workflow for this product.";return;
        }
        if(InstalledSoftware(item)!=null&&SoftwareStatus(item,null)!="Update available"){message.Text="The application is already installed.";return;}
        RunSoftware("Add",row.Path,true);
      }),Do("Use existing package…",()=>{
        var row=results.SelectedItem as Entry;if(row==null)return;
        using(var dialog=new OpenFileDialog{Title="Choose an existing installer",CheckFileExists=true}){
          if(Directory.Exists(prefs.InstallerFolder))dialog.InitialDirectory=prefs.InstallerFolder;
          if(dialog.ShowDialog(this)==DialogResult.OK)RunSoftware("Add",row.Path,true,dialog.FileName);
        }
      }),Do("Toggle favorite",()=>{
        var row=results.SelectedItem as Entry;if(row!=null){ChangeHomeFavorite(FavoriteKey("software",row.Path));Navigate("Install Center");}
      }),Do("Launch installed app",()=>{
        var row=results.SelectedItem as Entry;if(row==null)return;
        var app=InstalledSoftware(software.Single(x=>x.Id==row.Path));
        if(app!=null){LaunchApp(app);return;}
        throw new IOException("No standalone executable is verified. Open hosted plugins through Instrument Mode.");
      }));
      Actions(Do("Pause download",()=>{var row=results.SelectedItem as Entry;if(row!=null)RunSoftware("Pause",row.Path,false);}),
        Do("Retry or resume",()=>{var row=results.SelectedItem as Entry;if(row!=null)RunSoftware("Retry",row.Path,true);}),
        Do("Cancel download",()=>{var row=results.SelectedItem as Entry;if(row!=null)RunSoftware("Cancel",row.Path,false);}),
        Do("Refresh installed and queue",()=>Refresh(true)),Do("FM-1 firmware",()=>Navigate("Firmware")));
      Actions(Do("Installer folder",SelectInstallerFolder),Do("Register application",Register),
        Do("Open queue evidence",()=>{Directory.CreateDirectory(SoftwareCatalog.Data);Core.Open(SoftwareCatalog.Data);}),
        Do("Content storage",()=>Navigate("Sound Library")));
      Line("Internal SSD  ·  "+Core.Capacity(Path.GetPathRoot(Environment.SystemDirectory)));
      Action update=()=>{
        softwareCategory=(string)categories.SelectedItem;
        string term=search.Text.Trim();
        var selection=software.Where(record=>
           (term.Length>0&&softwareCategory=="Featured"||FilterSoftware(record,state.FirstOrDefault(x=>x.Id==record.Id),softwareCategory))&&
           (term.Length==0||String.Join(" ",new[]{record.Name,record.Vendor,record.Category,record.License,record.Tags,String.Join(" ",record.Formats??new string[0])})
             .IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0));
        Filter(results,selection.Select(record=>new Entry(record.Name,SoftwareStatus(record,state.FirstOrDefault(x=>x.Id==record.Id))+" · "+record.License,record.Id)),"",130);
        for(int i=0;i<results.Items.Count;i++)if(((Entry)results.Items[i]).Path==softwareSelected){results.SelectedIndex=i;break;}
        if(results.Items.Count==0)details.Text=softwareCategory=="FM-1 Firmware"?"Open the separate firmware library to browse actual devices and emulators.":"No software matches this view.";
      };
      results.SelectedIndexChanged+=(s,e)=>{
        var focus=results.SelectedItem as Entry;if(focus==null)return;
        softwareSelected=focus.Path;
        var record=software.Single(x=>x.Id==focus.Path);
        var queued=state.FirstOrDefault(x=>x.Id==record.Id);
        details.Text=record.Name+" · "+record.Vendor+" · "+SoftwareStatus(record,queued)+"\r\n"+
          record.Description+"\r\n"+record.License+" · "+record.Account+" · "+(record.Architecture??"Windows architecture pending")+"\r\n"+
          "Download "+SizeLabel(record.DownloadSize)+"  /  Installed "+SizeLabel(record.EstimatedInstalledBytes)+"  /  "+record.InstallerType+"\r\n"+
          (queued==null?record.Compatibility:queued.Detail);
      };
      categories.SelectedIndexChanged+=(s,e)=>update();
      search.TextChanged+=(s,e)=>update();
      update();
    }
    async void RunSoftware(string action,string id,bool work,string file=null){
      if(Core.Isolated){message.Text="Updates and installation are disabled in the isolated candidate.";return;}
      if(softwareChanging){message.Text="A queue request is in progress.";return;}
      softwareChanging=true;
      try{
        string script=Path.Combine(Core.Root,"scripts","SoftwareQueue.ps1");
        string shell=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe");
        var arguments="-NoProfile -File "+Firmware.Quote(script)+" -Action "+action+" -Id "+Firmware.Quote(id)+(file==null?"":" -Existing "+Firmware.Quote(file));
        var info=new ProcessStartInfo(shell,arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
        using(var request=Process.Start(info)){
          var errors=request.StandardError.ReadToEndAsync();
          await Task.Run(()=>request.WaitForExit());
          if(request.ExitCode!=0)throw new IOException((await errors).Trim());
        }
        if(work)using(var manager=Process.Start(new ProcessStartInfo(shell,"-NoProfile -File "+Firmware.Quote(script)+" -Action Work"){UseShellExecute=false,CreateNoWindow=true})){}
        if(!IsDisposed&&current=="Install Center"){Navigate("Install Center");message.Text="Queue updated. Refresh to read the latest worker status.";}
      }catch(Exception error){Core.Log(error);if(!IsDisposed)message.Text=error.Message;}
      finally{softwareChanging=false;}
    }
  }
}
