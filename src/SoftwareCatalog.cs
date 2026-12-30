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

    internal static readonly string[] SoftwareFilters={"Featured","Installed","Updates","Free Software","Open Source","DAWs","Synthesizers","Instruments","Drum Machines","Samplers","Effects","Plugin Hosts","Audio Utilities","MIDI Utilities","Sample Libraries","Vendor Managers","FM-1 Firmware","Commercial Software","Trials","Favorites","Dependencies"};

    MusicApp InstalledSoftware(SoftwareRecord record){
      return apps.FirstOrDefault(app=>app.Installed&&String.Equals(app.Name,record.Name,StringComparison.OrdinalIgnoreCase));
    }
    string SoftwareStatus(SoftwareRecord record,SoftwareQueueState state){
      var app=InstalledSoftware(record);
      Version installed,currentVersion;
      if(app!=null&&Version.TryParse(app.Version,out installed)&&Version.TryParse(record.Version,out currentVersion)&&installed<currentVersion)
        return "Update available";
      if(app!=null||SoftwareCatalog.Portable(state))return "Installed";
      if(prefs.Applications.Any(a=>a.Name==record.Name&&!a.Installed))return "Temporarily unavailable";
      if(state!=null)return state.State??"Unverified";
      if(record.Review==null||record.Review.StartsWith("Publisher link queued",StringComparison.Ordinal))return "Not detected";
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
      }),Do("Locate installed app",()=>{
        var row=results.SelectedItem as Entry;if(row==null)return;
        var item=software.Single(x=>x.Id==row.Path);
        RegisterApplication(Core.InstrumentCategory(item.Category),item.Name);
      }),Do("Discovery folders",()=>Navigate("Discovery")),Do("Toggle favorite",()=>{
        var row=results.SelectedItem as Entry;if(row!=null){ChangeHomeFavorite(FavoriteKey("software",row.Path));Navigate("Install Center");}
      }),Do("Launch installed app",()=>{
        var row=results.SelectedItem as Entry;if(row==null)return;
        var app=InstalledSoftware(software.Single(x=>x.Id==row.Path));
        if(app!=null){LaunchApp(app);return;}
        throw new IOException("No standalone executable is verified. Open hosted plugins through Instrument Mode.");
      }));
      Actions(Do("Refresh discovery",()=>Refresh(true)),Do("FM-1 firmware",()=>Navigate("Firmware")),
        Do("Register application",Register),Do("Content storage",()=>Navigate("Sound Library")));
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
        var detected=InstalledSoftware(record);
        details.Text=record.Name+(detected==null?"":" · "+detected.Version+" · "+detected.Source)+" · "+record.Vendor+" · "+SoftwareStatus(record,queued)+"\r\n"+
          record.Description+"\r\n"+record.License+" · "+record.Account+" · "+(record.Architecture??"Windows architecture pending")+"\r\n"+
          "Download "+SizeLabel(record.DownloadSize)+"  /  Installed "+SizeLabel(record.EstimatedInstalledBytes)+"  /  "+record.InstallerType+"\r\n"+
          (queued==null?record.Compatibility:queued.Detail);
      };
      categories.SelectedIndexChanged+=(s,e)=>update();
      search.TextChanged+=(s,e)=>update();
      update();
    }
  }
}
