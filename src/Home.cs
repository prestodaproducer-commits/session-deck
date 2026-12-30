// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Sonus {
  public sealed class HomeShortcut {
    public string Id {get;set;}
    public string Name {get;set;}
    public string Target {get;set;}
    public string Arguments {get;set;}
    public string Folder {get;set;}
    public string Icon {get;set;}
    public string Category {get;set;}
  }

  public sealed class HomeTileStyle {
    public string Name {get;set;}
    public string Icon {get;set;}
    public string Collection {get;set;}
  }

  public sealed class HomeLayout {
    internal static readonly string[] DefaultRows={"Applications","Recent apps","Recent projects","Instruments","FM-1","Libraries","Shortcuts","Devices","Tools"};
    public int Version {get;set;}
    public string Landing {get;set;}
    public string TileSize {get;set;}
    public List<string> Sections {get;set;}
    public List<string> Hidden {get;set;}
    public List<HomeShortcut> Shortcuts {get;set;}
    public Dictionary<string,HomeTileStyle> Styles {get;set;}
    public HomeLayout(){
      Version=1; Landing="Home"; TileSize="Standard";
      Sections=DefaultRows.ToList(); Hidden=new List<string>();
      Shortcuts=new List<HomeShortcut>(); Styles=new Dictionary<string,HomeTileStyle>();
    }
    internal void Validate(){
      if(Version!=1)throw new InvalidDataException("Unsupported Home layout version.");
      Sections=(Sections??new List<string>()).Where(DefaultRows.Contains).Concat(DefaultRows).Distinct().ToList();
      Hidden=(Hidden??new List<string>()).Where(DefaultRows.Contains).Distinct().ToList();
      Shortcuts=(Shortcuts??new List<HomeShortcut>()).Where(item=>item!=null&&!String.IsNullOrWhiteSpace(item.Id)&&!String.IsNullOrWhiteSpace(item.Name)).Take(100).ToList();
      Styles=Styles??new Dictionary<string,HomeTileStyle>();
      if(TileSize!="Compact"&&TileSize!="Large")TileSize="Standard";
    }
  }

  internal sealed partial class Launcher {
    bool movingFavorites;
    readonly Timer homeRefresh=new Timer {Interval=220};
    void RefreshHomeWhenIdle() {
      if(current=="Home"&&!homeRefresh.Enabled)homeRefresh.Start();
    }
    void ApplyHomeRefresh() {
      if(current!="Home"){homeRefresh.Stop();return;}
      var rows=body.Controls.OfType<HomeCarousel>().ToArray();
      if(Control.MouseButtons!=MouseButtons.None||rows.Any(row=>row.Interacting))return;
      homeRefresh.Stop();
      int vertical=-body.AutoScrollPosition.Y;
      var positions=rows.ToLookup(row=>row.AccessibleName,row=>row.Position);
      Navigate("Home");
      foreach(var row in body.Controls.OfType<HomeCarousel>())row.RestorePosition(positions[row.AccessibleName].FirstOrDefault());
      body.ScrollBy(vertical);
    }
    string[] recentHomeProjects=new string[0];
    string homePreferencePath,homeFirmwareState;
    HomeLayout HomePrefs {
      get {
        if(prefs.Home==null)prefs.Home=new HomeLayout();
        try{prefs.Home.Validate();}
        catch(InvalidDataException error){Core.Log(error);prefs.Home=new HomeLayout();}
        return prefs.Home;
      }
    }
    void SaveHome(){Core.Save(prefs,homePreferencePath);}
    sealed class HomeTile {
      internal string Key,Name,Detail,Icon;
      internal MusicApp App;
      internal bool Ready=true;
      internal Action Launch;
    }

    void SetupHome(){

      var layout=HomePrefs;
      Actions(Do("Edit Home",EditHome),Do("Add shortcut",()=>EditShortcut(null)),
        Do(movingFavorites?"Finish reorder":"Reorder favorites",()=>{movingFavorites=!movingFavorites;Navigate("Home");}),
        Do("Desktop Mode",EnterDesktopMode));
      Carousel("Favorites",prefs.Favorites.Select(ResolveHomeTile),true);
      foreach(var section in layout.Sections.Where(name=>!layout.Hidden.Contains(name))){
        switch(section){
          case "Applications":
            if(apps.Any(app=>app.Installed))Carousel(section,apps.Where(app=>app.Installed).Select(AppHomeTile));
            else if(!discoveryKnown||discoveryFailed)Line(discoveryFailed?"Application discovery is unavailable.":"Checking installed applications…");
            break;
          case "Recent apps": Carousel(section,prefs.RecentApps.Select(name=>ResolveHomeTile(FavoriteKey("app",name))).Where(item=>item.Ready));break;
          case "Recent projects": Carousel(section,recentHomeProjects.Select(path=>ResolveHomeTile(FavoriteKey("project",path))));break;
          case "Instruments": Carousel(section,apps.Where(app=>app.Installed&&(app.Publisher=="Spectrasonics"||(app.Mode??"").IndexOf("instrument",StringComparison.OrdinalIgnoreCase)>=0)).Select(AppHomeTile));break;
          case "FM-1": Carousel(section,prefs.RecentFirmware.Concat(Firmware.Packages(false)).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).Take(24).Select(path=>ResolveHomeTile(FavoriteKey("firmware",path))));break;
          case "Libraries": Carousel(section,prefs.Libraries.Concat(library==null?Enumerable.Empty<string>():new[]{library}).Distinct().Select(path=>ResolveHomeTile(FavoriteKey("folder",path))));break;
          case "Shortcuts": Carousel(section,layout.Shortcuts.Select(item=>ResolveHomeTile(FavoriteKey("shortcut",item.Id))));break;
          case "Tools": Carousel(section,new[]{"Audio","Performance","Settings","Install Center"}.Select(page=>ResolveHomeTile(FavoriteKey("section",page))));break;
          case "Devices":
            Heading("Audio and MIDI");
            Line(audio??"Audio devices are being detected.");
            ActionRow("Open audio and MIDI",()=>Navigate("Audio"),220);
            break;
        }
      }
      foreach(var group in layout.Styles.Where(item=>item.Value!=null&&!String.IsNullOrWhiteSpace(item.Value.Collection)&&Favorite(item.Key))
        .GroupBy(item=>item.Value.Collection,StringComparer.OrdinalIgnoreCase))
        Carousel(group.Key,group.Select(item=>ResolveHomeTile(item.Key)));
    }

    void Carousel(string title,IEnumerable<HomeTile> items,bool favorites=false){
      var entries=items.Take(100).ToArray();
      if(entries.Length==0&&!favorites)return;
      Heading(title);
      if(entries.Length==0){Line("Pin an app, project, or firmware from its tile menu.");return;}
      var layout=HomePrefs;
      string size=layout.TileSize;
      var carousel=new HomeCarousel(title,Px(size=="Compact"?150:size=="Large"?245:192),Px(size=="Large"?113:98),!prefs.ReduceMotion);
      carousel.VerticalPan=body.ScrollBy;
      if(favorites){
        carousel.EnableReordering(movingFavorites);
        carousel.Reorder=(from,to)=>Safe(()=>{MoveFavorite(from,to);Navigate("Home");});
      }
      foreach(var entry in entries){
        HomeTileStyle style;
        layout.Styles.TryGetValue(entry.Key,out style);
        string label=style!=null&&!String.IsNullOrWhiteSpace(style.Name)?style.Name:entry.Name;
        var tile=new ConsoleButton {Text=label,AccessibleName=label,AccessibleDescription=entry.Detail,
          BackColor=Theme.Canvas,ForeColor=Ink,Detail=entry.Detail,Tile=true,SelectBeforeTouchActivation=true,Mark=entry.Ready?null:"!"};
        if(entry.Ready && entry.Key!=null && entry.Key.StartsWith("section|",StringComparison.Ordinal))
          tile.GlyphKey=entry.Key.Substring(8);
        else if(entry.Ready && entry.Key!=null && entry.Key.StartsWith("firmware|",StringComparison.Ordinal))
          tile.GlyphKey="Firmware";
        tile.ContextMenuStrip=HomeTileMenu(entry);
        var menu=tile.ContextMenuStrip;
        tile.Disposed+=(s,e)=>menu.Dispose();
        if(style!=null&&!String.IsNullOrEmpty(style.Icon))LoadHomeIcon(tile,style.Icon);
        else if(!String.IsNullOrEmpty(entry.Icon))LoadHomeIcon(tile,entry.Icon);
        else if(entry.App!=null)SetTileIcon(tile,entry.App,true);
        carousel.AddTile(tile,()=>Safe(()=>{
          if(!entry.Ready||entry.Launch==null)throw new IOException("This shortcut is unavailable. Check its target in the tile menu.");
          entry.Launch();
        }));
      }
      body.Controls.Add(carousel);
    }

    HomeTile AppHomeTile(MusicApp app){
      return new HomeTile {Key=FavoriteKey("app",app.Name),Name=app.Name,App=app,Ready=app.Installed,
        Detail=app.Installed?"Installed":"Unavailable",Launch=()=>LaunchApp(app)};
    }
    HomeTile ResolveHomeTile(string key){
      int bar=key.IndexOf('|');
      string kind=bar<0?"":key.Substring(0,bar),value=bar<0?key:key.Substring(bar+1);
      var result=new HomeTile{Key=key,Name=value,Detail="Unavailable",Ready=false};
      if(kind=="app"||kind=="instrument"){
        var app=apps.FirstOrDefault(item=>String.Equals(item.Name,value,StringComparison.OrdinalIgnoreCase));
        if(app!=null){var entry=AppHomeTile(app);entry.Key=key;return entry;}
      }
      if(kind=="software"){
        var record=SoftwareCatalog.Read().FirstOrDefault(item=>item.Id==value);
        if(record!=null){
          var app=InstalledSoftware(record);
          if(app!=null){var entry=AppHomeTile(app);entry.Key=key;return entry;}
          result.Name=record.Name;result.Detail="Catalog";result.Ready=true;
          result.Launch=()=>{softwareSelected=record.Id;softwareCategory="Favorites";Navigate("Install Center");};
        }
        return result;
      }
      if(kind=="shortcut"){
        var item=HomePrefs.Shortcuts.FirstOrDefault(entry=>entry.Id==value);
        if(item!=null){
          bool folder=Directory.Exists(item.Target);
          result.Name=item.Name;result.Icon=item.Icon;
          result.Ready=folder||Core.IsExecutable(item.Target)||File.Exists(item.Target);
          result.Detail=result.Ready?(item.Category??"Shortcut"):"Target is missing";
          result.Launch=()=>OpenHomeShortcut(item);
        }
        return result;
      }
      if(kind=="section"&&sections.Contains(value)){
        result.Ready=true;result.Name=SectionLabel(value);result.Detail="Session Deck";
        result.Launch=()=>Navigate(value);return result;
      }
      if(kind=="firmware"||kind=="project"||kind=="folder"||kind=="sample"||kind=="preset"){
        result.Name=kind=="firmware"?Firmware.DisplayName(value):DisplayHomeFile(value);
        result.Ready=kind=="folder"?Directory.Exists(value):File.Exists(value);
        if(kind=="firmware")result.Ready=result.Ready&&Core.IsExecutable(Firmware.Live);
        if(kind=="preset"&&Path.GetExtension(value)==".carxp")result.Ready=result.Ready&&Core.IsExecutable(InstrumentHost);
        if(result.Ready)result.Detail=kind=="firmware"?"FM-1":kind=="folder"?"Library":kind=="project"?"Project":"Library file";
        result.Launch=()=>{
          if(kind=="firmware"){
            string midi=prefs.FirmwareMidi;
            StartFirmware(value,String.IsNullOrEmpty(midi)||midi=="All MIDI inputs"?"all":midi=="No MIDI input"?"none":midi,homeFirmwareState);
          }else if(kind=="project")OpenProject(value);
          else if(kind=="preset"&&Path.GetExtension(value)==".carxp")
            OpenApplication(InstrumentHost,Firmware.Quote(value),null);
          else Core.Open(value);
        };
      }
      return result;
    }
    static string DisplayHomeFile(string path){
      string name=Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
      return String.IsNullOrEmpty(name)?path:name;
    }
    void OpenHomeShortcut(HomeShortcut item){
      if(Directory.Exists(item.Target)){Core.Open(item.Target);return;}
      if(!File.Exists(item.Target))throw new FileNotFoundException("The shortcut target was moved or removed.",item.Target);
      if(Core.IsExecutable(item.Target)){OpenApplication(item.Target,item.Arguments,item.Folder);return;}
      string extension=Path.GetExtension(item.Target);
      if(extension==".carxp"&&Core.IsExecutable(InstrumentHost)){OpenApplication(InstrumentHost,Firmware.Quote(item.Target),null);return;}
      if(extension==".fwsc"){
        string midi=prefs.FirmwareMidi;
        StartFirmware(item.Target,String.IsNullOrEmpty(midi)||midi=="All MIDI inputs"?"all":midi=="No MIDI input"?"none":midi,homeFirmwareState);return;
      }
      if(ProjectTypes.ContainsKey(extension)){OpenProject(item.Target);return;}
      throw new IOException("Use a verified executable, folder, project, Carla session or original FM-1 package.");
    }
    void LoadHomeIcon(ConsoleButton tile,string path){
      if(!File.Exists(path))return;
      try {
        using(var input=File.OpenRead(path))
        using(var image=Image.FromStream(input,true,true)){
          var copy=new Bitmap(image,32,32);
          tile.Image=copy;tile.Disposed+=(s,e)=>copy.Dispose();
        }
      }catch(ArgumentException){}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void ChangeHomeFavorite(string key){
      if(Favorite(key))prefs.Favorites.RemoveAll(item=>String.Equals(item,key,StringComparison.OrdinalIgnoreCase));
      else prefs.Favorites.Add(key);
      SaveHome();
    }
    void MoveFavorite(int from,int to){
      if(from<0||to<0||from>=prefs.Favorites.Count||to>=prefs.Favorites.Count||from==to)return;
      var key=prefs.Favorites[from];prefs.Favorites.RemoveAt(from);prefs.Favorites.Insert(to,key);SaveHome();
    }
    ContextMenuStrip HomeTileMenu(HomeTile tile){
      var menu=new SessionMenu {BackColor=Theme.Surface,ForeColor=Ink};
      Action<string,Action> command=(name,action)=>menu.Items.Add(name,null,(s,e)=>Safe(action));
      command(Favorite(tile.Key)?"Remove from Favorites":"Add to Favorites",()=>{ChangeHomeFavorite(tile.Key);Navigate("Home");});
      command("Customize tile",()=>EditTile(tile));
      if(tile.Key.StartsWith("shortcut|",StringComparison.Ordinal)){
        var item=HomePrefs.Shortcuts.FirstOrDefault(x=>x.Id==tile.Key.Substring(9));
        if(item!=null){
          command("Edit shortcut",()=>EditShortcut(item));
          command("Remove shortcut",()=>{
            if(!Confirm("Remove this Session Deck shortcut?"))return;
            HomePrefs.Shortcuts.Remove(item);prefs.Favorites.Remove(tile.Key);SaveHome();Navigate("Home");
          });
        }
      }
      int index=prefs.Favorites.IndexOf(tile.Key);
      if(index>0)command("Move earlier",()=>{MoveFavorite(index,index-1);Navigate("Home");});
      if(index>=0&&index+1<prefs.Favorites.Count)command("Move later",()=>{MoveFavorite(index,index+1);Navigate("Home");});
      return menu;
    }
  }
}
