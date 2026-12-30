// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    static readonly Dictionary<string,string> AppMarks=new Dictionary<string,string> {
      {"Ableton Live 12 Suite","AL"},{"Reason","RE"},{"FL Studio","FL"},{"Omnisphere","OM"},{"Keyscape","KS"},
      {"Trilian","TR"},{"Stylus RMX","RM"}
    };
    static readonly Dictionary<string,string> ProjectTypes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
      {".als","Ableton Live"},{".flp","FL Studio"},{".reason","Reason"},{".rns","Reason"}
    };
    string recentProject, thermal="Unavailable";
    DateTime thermalRead;
    MetricCard outputPeak,inputPeak;
    Panel overlay,overlayCanvas;
    bool overlayPower;
    Control overlayReturnFocus;
    Timer startupMotion;
    readonly Timer audioMeters=new Timer {Interval=450};
    static IEnumerable<Control> Descendants(Control parent) {
      foreach(Control child in parent.Controls){yield return child;foreach(Control item in Descendants(child))yield return item;}
    }
    void UpdateHeader() {
      string network=networkStatus=="Connected to network"?"Connected":networkStatus??"Checking";
      headerStatus.Read(DateTime.Now.ToString("MMM d  h:mm tt"),Battery(),network,audio??"Audio checking");
    }
    Label Heading(string text) {
      var label=Line(text,true);label.Font=Theme.Medium;label.ForeColor=Ink;label.Margin=new Padding(1,11,1,5);
      return label;
    }
    ConsoleGrid Cards(int minimum=225,int height=94) {
      var grid=new ConsoleGrid {CellMinimum=Px(minimum),CellHeight=Px(InLab(current)?Math.Max(52,height):height),Gap=Px(9)};
      body.Controls.Add(grid);return grid;
    }
    ConsoleButton Tile(ConsoleGrid grid,string name,string detail,string mark,Action action,Color? color=null) {
      var b=(ConsoleButton)MakeButton(name,action);
      b.Tile=true;b.Detail=detail;b.Mark=mark;b.Accent=color??Theme.Cyan;
      b.AccessibleDescription=detail;grid.Controls.Add(b);return b;
    }
    ConsoleGrid Actions(params Tuple<string,Action>[] actions) {
      var grid=Cards(165,44);
      foreach(var action in actions)grid.Controls.Add(MakeButton(action.Item1,action.Item2));
      return grid;
    }
    static Tuple<string,Action> Do(string name,Action action) {return Tuple.Create(name,action);}
    MetricCard Metric(ConsoleGrid grid,string key,Color color) {
      var card=new MetricCard(key,color);metrics[key]=card;grid.Controls.Add(card);return card;
    }
    void ReadMetric(string name,string value,double ratio=-1) {
      MetricCard card;
      if(metrics.TryGetValue(name,out card))card.Read(value,ratio);
    }
    static double Percent(string text) {
      double value;return Double.TryParse((text??"").TrimEnd('%',' '),out value)?value/100:-1;
    }
    void StorageMetric(string name,string root) {
      if(!metrics.ContainsKey(name))return;
      double fraction=-1;
      try {if(root!=null){var disk=new DriveInfo(root);fraction=1-(double)disk.AvailableFreeSpace/disk.TotalSize;}}
      catch(IOException){}catch(UnauthorizedAccessException){}
      string capacity=Core.Capacity(root);
      int divider=capacity.IndexOf(" of ",StringComparison.Ordinal);
      ReadMetric(name,divider<0?capacity:capacity.Substring(0,divider),fraction);
    }
    void UpdateMetrics() {
      if(metrics.Count==0)return;
      var memory=new Core.MemoryStatus();
      if(Core.GlobalMemoryStatusEx(memory))
        ReadMetric("Memory",String.Format("{0:F1} / {1:F1} GiB",(memory.TotalPhysical-memory.AvailablePhysical)/1073741824d,memory.TotalPhysical/1073741824d),
          1-(double)memory.AvailablePhysical/memory.TotalPhysical);
      ReadMetric("CPU",cpuSample??"Sampling…",Percent(cpuSample));
      ReadMetric("GPU",gpuSample??"Sampling…",Percent(gpuSample));
      ReadMetric("Battery",Battery(),SystemInformation.PowerStatus.BatteryLifePercent);
      ReadMetric("Power profile",power??"Unavailable");
      ReadMetric("Audio engine",String.IsNullOrEmpty(audio)||audio.Contains("Unavailable")?"Endpoint unavailable":"WASAPI ready");
      StorageMetric("Internal SSD",Path.GetPathRoot(Environment.SystemDirectory));
      StorageMetric("microSD",library);
      if(current=="Performance"&&(DateTime.UtcNow-thermalRead).TotalSeconds>=15) {
        thermalRead=DateTime.UtcNow;thermal=ConsoleHardware.ThermalZone();
      }
      ReadMetric("Temperature",thermal);
    }
    void Overview(bool full) {
      var cards=Cards(172,64);
      foreach(var item in (full?new[]{"CPU","Memory","GPU","Battery","Temperature","Power profile","Internal SSD","microSD"}:
        new[]{"CPU","Memory","Power profile","Internal SSD","microSD","Audio engine"}))
        Metric(cards,item,item=="microSD"||item=="Memory"?Theme.Violet:Theme.Cyan);
      UpdateMetrics();
    }
    async void RefreshRecent() {
      string root=ProjectRoot();
      if(root==null)return;
      try {
        var recent=await Task.Run(()=>FindProjects(root).Take(12).ToArray());
        var found=recent.FirstOrDefault();
        if(!IsDisposed&&root==ProjectRoot()&&!recentHomeProjects.SequenceEqual(recent,StringComparer.OrdinalIgnoreCase)) {
          recentProject=found;recentHomeProjects=recent;RefreshHomeWhenIdle();
        }
      }catch(Exception error){Core.Log(error);}
    }
    static bool IsSpectrasonics(string path) {
      string name=Path.GetFileNameWithoutExtension(path);
      return new[]{"Omnisphere","Keyscape","Trilian","Stylus RMX"}.Any(item=>name.StartsWith(item,StringComparison.OrdinalIgnoreCase));
    }
    void LaunchApp(MusicApp app) {
      OpenApplication(app.Executable);
      prefs.RecentApps.RemoveAll(n=>n==app.Name);
      prefs.RecentApps.Insert(0,app.Name);
      if(prefs.RecentApps.Count>12)prefs.RecentApps.RemoveRange(12,prefs.RecentApps.Count-12);
      SaveHome(); message.Text=app.Name+" requested";
    }
    string FavoriteKey(string scope,string value) {return scope+"|"+value;}
    bool Favorite(string key) {return prefs.Favorites.Contains(key,StringComparer.OrdinalIgnoreCase);}
    bool ToggleFavorite(string key) {
      bool add=!Favorite(key);
      if(add)prefs.Favorites.Add(key);else prefs.Favorites.RemoveAll(x=>String.Equals(x,key,StringComparison.OrdinalIgnoreCase));
      Core.Save(prefs);return add;
    }
    void ApplicationPage(bool instruments) {
      if(instruments){InstrumentPage();return;}
      var controls=Actions(Do("Refresh discovery",()=>Refresh(true)),Do("Register application",Register),Do("Recent projects",()=>Navigate("Projects")),
        Do("Open Start shortcuts",()=>{Core.RequireInstalled();Directory.CreateDirectory(AppShortcuts.Folder);Core.Open(AppShortcuts.Folder);}));
      Heading("Application library");
      var order=SortPicker("Studio");
      order.SelectedIndexChanged+=(s,e)=>Safe(()=>Navigate("Studio"));
      var grid=Cards(186,92);
      var catalog=SortEntries(apps.Where(a=>a.Publisher!="Spectrasonics"&&!String.Equals(a.Mode,"Standalone instrument",StringComparison.OrdinalIgnoreCase))
        .Select(a=>new Entry(a.Name,"",a.Executable,a.Mode,a)),order.SelectedIndex,e=>Favorite(FavoriteKey("app",e.Name)),e=>prefs.RecentApps.IndexOf(e.Name))
        .Select(e=>e.App).ToArray();
      if(catalog.Length==0)Line("Checking installed applications…");
      foreach(var app in catalog) {
        string mark; if(!AppMarks.TryGetValue(app.Name,out mark))mark="APP";
        bool running=app.Installed&&IsApplicationRunning(app.Executable);
        string status=running?"Running · switch":app.Installed?(app.Source=="Manual"?"Registered":"Installed")+" · "+app.Version:"Not installed · setup";
        if(Favorite(FavoriteKey("app",app.Name)))status="★ "+status;
        var tile=Tile(grid,app.Name,status,mark,()=>{if(app.Installed)LaunchApp(app);else Navigate("Install Center");},
          app.Name=="Reason"?Theme.Violet:Theme.Cyan);
        tile.SelectBeforeTouchActivation=true;SetTileIcon(tile,app);tile.ContextMenuStrip=AppMenu(app);
        var menu=tile.ContextMenuStrip;tile.Disposed+=(s,e)=>menu.Dispose();
      }
      if(catalog.Length>0) {
        Heading("Manage application");
        var selected=Picker("Application to manage");selected.Items.AddRange(catalog);selected.DisplayMember="Name";selected.SelectedIndex=0;
        Actions(Do("Toggle favorite",()=>{var choice=selected.SelectedItem as MusicApp;if(choice!=null){ToggleFavorite(FavoriteKey("app",choice.Name));Navigate("Studio");}}),
          Do("Open app folder",()=>{var choice=selected.SelectedItem as MusicApp;if(choice!=null&&choice.Installed)Core.Open(Path.GetDirectoryName(choice.Executable));}),
          Do("Close running app…",()=>{var choice=selected.SelectedItem as MusicApp;if(choice!=null&&choice.Installed&&Confirm("Ask "+choice.Name+" to close? Save any work in its own dialog."))CloseApplication(choice.Executable);}));
      }
      if(catalog.Length>0) {
        var manager=body.Controls.OfType<ComboBox>().Single(box=>box.AccessibleName=="Application to manage");
        Actions(Do("Create Start shortcut",()=>ManageShortcut(manager,true)),Do("Remove Start shortcut",()=>ManageShortcut(manager,false)));
      }
      if(prefs.RecentApps.Count>0) {
        Heading("Recently opened");
        Line(String.Join("  ·  ",prefs.RecentApps.Take(5)));
      }
    }
    async void SetTileIcon(ConsoleButton tile,MusicApp app,bool followRunning=false) {
      if(!app.Installed)return;
      string executable=app.Executable;
      try {
        var result=await Task.Run(()=>{
          bool running=followRunning&&IsApplicationRunning(executable);
          using(var icon=Icon.ExtractAssociatedIcon(executable))return Tuple.Create(icon==null?null:icon.ToBitmap(),running);
        });
        var image=result.Item1;
        if(tile.IsDisposed){if(image!=null)image.Dispose();return;}
        if(result.Item2){tile.Detail="Running";tile.AccessibleDescription=tile.Detail;}
        if(image==null){tile.Invalidate();return;}

        tile.Image=image;
        tile.Disposed+=(s,e)=>image.Dispose();
        tile.Invalidate();
      }catch(System.ComponentModel.Win32Exception){}catch(ArgumentException){}catch(IOException){}
    }
    void ManageShortcut(ComboBox picker,bool create) {
      var app=picker.SelectedItem as MusicApp;
      if(app==null||String.IsNullOrEmpty(app.Executable)){message.Text="Select an application with a known executable.";return;}
      AppShortcuts.Set(app,create);message.Text=create?"Start shortcut saved.":"Managed Start shortcut removed.";
    }
    ContextMenuStrip AppMenu(MusicApp app) {
      var menu=new SessionMenu{BackColor=Theme.Surface,ForeColor=Ink};
      menu.Items.Add("Toggle favorite",null,(s,e)=>Safe(()=>{ToggleFavorite(FavoriteKey("app",app.Name));Navigate("Studio");}));
      if(app.Installed)menu.Items.Add("Open application folder",null,(s,e)=>Safe(()=>Core.Open(Path.GetDirectoryName(app.Executable))));
      return menu;
    }
    void InstrumentPage() {
      Actions(Do("Open instrument host",OpenInstrumentHost),Do("Presets and sessions",OpenPresetLibrary),
        Do("Configure MIDI and audio",()=>Navigate("Audio")),Do("Register standalone instrument",()=>RegisterApplication(true)));
      var categories=Picker("Instrument category");
      categories.Items.AddRange(new object[]{"All instruments","Synthesizers","Samplers","Drum instruments","Virtual instruments","Standalone"});
      categories.SelectedIndex=0;
      var search=Search("Search instruments and plug-ins");
      var results=Results("Instrument inventory",200);
      var instrumentSort=SortPicker("Instruments");
      var instrumentPager=new EntryPages(this,results,4);
      var entries=new List<Entry>();
      foreach(var app in apps.Where(a=>a.Publisher=="Spectrasonics"||a.Mode=="Standalone instrument")) {
        string category=app.Name=="Stylus RMX"?"Drum instruments":app.Name=="Omnisphere"?"Synthesizers":"Virtual instruments";
        entries.Add(new Entry(app.Name=="Omnisphere"?"Omnisphere 3":app.Name,app.Installed?"Standalone detected · "+category:"Standalone not detected · "+category,app.Executable,category,app));
      }
      foreach(string file in plugins) {
        string name=Path.GetFileNameWithoutExtension(file);
        string category=name.IndexOf("sampler",StringComparison.OrdinalIgnoreCase)>=0?"Samplers":
          name.IndexOf("drum",StringComparison.OrdinalIgnoreCase)>=0||name=="Stylus RMX"?"Drum instruments":
          name.IndexOf("synth",StringComparison.OrdinalIgnoreCase)>=0||name=="Omnisphere"?"Synthesizers":"Virtual instruments";
        entries.Add(new Entry(name,"Hosted candidate · "+Path.GetExtension(file)+" · "+category,file,category));
      }
      Func<Entry,bool> favorite=e=>Favorite(FavoriteKey("instrument",e.App!=null?e.App.Name:e.Path));
      Action filter=()=>instrumentPager.Set(SortEntries(entries.Where(e=>(categories.SelectedIndex==0||
        (categories.SelectedIndex==5?e.App!=null&&e.App.Installed:e.Category==Convert.ToString(categories.SelectedItem)))&&Matches(e,search.Text)),
        instrumentSort.SelectedIndex,favorite,e=>e.App==null?-1:prefs.RecentApps.IndexOf(e.App.Name)));
      instrumentSort.SelectedIndexChanged+=(s,e)=>filter();
      EntryMenu(results,()=>filter(),e=>ToggleFavorite(FavoriteKey("instrument",e.App!=null?e.App.Name:e.Path)));
      categories.SelectedIndexChanged+=(s,e)=>filter();search.TextChanged+=(s,e)=>filter();filter();
      Actions(Do("Open selected standalone",()=>{
        var entry=results.SelectedItem as Entry;
        if(entry!=null&&entry.App!=null&&entry.App.Installed)LaunchApp(entry.App);
        else message.Text="Load the selected plug-in in the instrument host or a compatible DAW.";
      }),Do("Toggle favorite",()=>{
        var entry=results.SelectedItem as Entry;
        if(entry!=null){bool added=ToggleFavorite(FavoriteKey("instrument",entry.App!=null?entry.App.Name:entry.Path));filter();message.Text=added?"Instrument added to favorites.":"Instrument removed from favorites.";}
      }),Do("Refresh plug-ins",()=>Refresh(true)),Do("Plug-in locations",()=>Navigate("Discovery")),Do("Show location",()=>{
        var entry=results.SelectedItem as Entry;
        if(entry!=null&&entry.Path!=null)Core.Open(Path.GetDirectoryName(entry.Path));
      }));
      Line(plugins.Length==0?"No hosted plug-in files detected.":"File inventory only. A compatible host determines format and availability.");
    }
    sealed class Entry {
      internal readonly string Name,Detail,Path,Category;
      internal readonly MusicApp App;
      internal Entry(string name,string detail,string path,string category=null,MusicApp app=null){
        Name=name;Detail=detail;Path=path;Category=category;App=app;
      }
      public override string ToString(){return Name;}
    }
    TextBox Search(string name) {
      Heading(name);
      var box=new TextBox{AccessibleName=name,BackColor=Theme.Surface,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,Font=Theme.Medium,Margin=new Padding(0,0,0,8)};
      if(InLab(current)){box.AutoSize=false;box.Height=Px(52);}
      body.Controls.Add(box);return box;
    }
    ComboBox Picker(string name) {
      var list=new ConsolePicker{AccessibleName=name,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Theme.Surface,ForeColor=Ink,
        FlatStyle=FlatStyle.Flat,Font=Theme.Medium,Margin=new Padding(0,0,0,7)};
      if(InLab(current))list.ItemHeight=Px(48);
      body.Controls.Add(list);return list;
    }
    ListBox Results(string name,int height) {
      var list=new ConsoleResults{AccessibleName=name,FullHeight=Px(height),BackColor=Theme.Surface,ForeColor=Ink,BorderStyle=BorderStyle.None,
        DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(40),Height=Px(height),IntegralHeight=false,Margin=new Padding(0,2,0,8)};
      list.DrawItem+=(s,e)=>{
        if(e.Index<0||e.Index>=list.Items.Count)return;
        var entry=(Entry)list.Items[e.Index];
        bool selected=(e.State&DrawItemState.Selected)!=0;
        using(var b=new SolidBrush(selected?Theme.Hover:e.Index%2==0?Theme.Surface:Theme.Rail))e.Graphics.FillRectangle(b,e.Bounds);
        int x=e.Bounds.X+9,y=e.Bounds.Y,w=e.Bounds.Width-18;
        Theme.Text(e.Graphics,entry.Name,Theme.Body,selected?Cyan:Ink,new Rectangle(x,y+1,w,e.Bounds.Height/2+2));
        Theme.Text(e.Graphics,entry.Detail,Theme.Small,Muted,new Rectangle(x,y+e.Bounds.Height/2,w,e.Bounds.Height/2));
        if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
      };
      if(InLab(current))list.ItemHeight=Px(48);
      body.Controls.Add(list);return list;
    }
    void Filter(ListBox box,IEnumerable<Entry> entries,string search,int limit=160) {
      var found=entries.Where(e=>String.IsNullOrEmpty(search)||e.Name.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0||
        e.Detail.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0).Take(limit).Cast<object>().ToArray();
      var results=(ConsoleResults)box;
      box.Height=found.Length==0?Px(74):Math.Min(results.FullHeight,Math.Max(Px(76),found.Length*box.ItemHeight+Px(5)));
      box.BeginUpdate();try{box.Items.Clear();box.Items.AddRange(found);if(found.Length>0)box.SelectedIndex=0;}finally{box.EndUpdate();}
    }
    string ProjectRoot() {
      if(prefs.ProjectLocation!="microSD")return Core.Projects;
      return library==null?null:Path.Combine(library,"Projects");
    }
    static string[] FindProjects(string root) {
      return Core.Walk(root,4,4500).Where(f=>ProjectTypes.ContainsKey(Path.GetExtension(f))&&File.Exists(f))
        .OrderByDescending(File.GetLastWriteTimeUtc).Take(160).ToArray();
    }
    void OpenProject(string path) {
      if(!File.Exists(path))throw new FileNotFoundException("The project is missing or its storage is disconnected.",path);
      Core.Open(path);recentProject=path;
    }
    async void ProjectPage() {
      string root=ProjectRoot();
      Line(root??"The selected microSD is unavailable.");
      Actions(Do(prefs.ProjectLocation=="microSD"?"Use SSD projects":"Use microSD projects",()=>{
        prefs.ProjectLocation=prefs.ProjectLocation=="microSD"?"SSD":"microSD";recentProject=null;
        Core.Save(prefs);Navigate("Projects");RefreshRecent();
      }),Do("Project folder",()=>{if(root!=null){if(!Directory.Exists(root)){Core.CheckOutput(root);Directory.CreateDirectory(root);}Core.Open(root);}}),
        Do("SSD recordings",()=>Core.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Music","SONUS Recordings"))),
        Do("New project folder",()=>NewProjectFolder(root)));
      var query=Search("Search recent projects");
      var list=Results("Recent project files",224);
      string[] files=new string[0];
      Action filter=()=>{
        var favorites=prefs.Favorites.Where(f=>f.StartsWith("project|",StringComparison.Ordinal)).Select(f=>f.Substring(8));
        var entries=files.Concat(favorites).Distinct(StringComparer.OrdinalIgnoreCase)
          .OrderByDescending(f=>Favorite(FavoriteKey("project",f))).Select(f=>{
            bool exists=File.Exists(f);string type;ProjectTypes.TryGetValue(Path.GetExtension(f),out type);
            string detail=exists?(type??"Project")+" · "+File.GetLastWriteTime(f).ToString("MMM d, yyyy  h:mm tt")+" · "+Path.GetDirectoryName(f):"Missing · "+f;
            return new Entry((Favorite(FavoriteKey("project",f))?"★ ":"")+Path.GetFileNameWithoutExtension(f),detail,f);
          }).ToArray();
        Filter(list,entries,query.Text);
        message.Text=list.Items.Count==0?(root==null?"Reconnect the selected library.":"No matching project files."):"";
      };
      Action open=()=>{var entry=list.SelectedItem as Entry;if(entry!=null)OpenProject(entry.Path);};
      query.TextChanged+=(s,e)=>Safe(filter);list.DoubleClick+=(s,e)=>Safe(open);
      Actions(Do("Open selected",open),Do("Toggle favorite",()=>{
        var entry=list.SelectedItem as Entry;if(entry!=null){ToggleFavorite(FavoriteKey("project",entry.Path));filter();}
      }),Do("Open containing folder",()=>{var entry=list.SelectedItem as Entry;if(entry!=null)Core.Open(Path.GetDirectoryName(entry.Path));}),
        Do("New in DAW",()=>Navigate("Studio")));
      message.Text="Looking for projects…";
      try {
        if(root!=null)files=await Task.Run(()=>FindProjects(root));
        if(!list.IsDisposed&&!IsDisposed){recentProject=files.FirstOrDefault();filter();}
      }catch(Exception error){Core.Log(error);if(!list.IsDisposed)message.Text="Project search failed.";}
    }
    void NewProjectFolder(string root) {
      if(root==null){message.Text="Reconnect the selected project drive.";return;}
      string name=Ask("New project folder","Folder name");
      if(String.IsNullOrWhiteSpace(name))return;
      if(name=="."||name==".."||name.EndsWith(".")||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
        throw new ArgumentException("Enter a single Windows folder name.");
      string path=Path.Combine(root,name);Core.CheckOutput(path);Directory.CreateDirectory(path);Core.Open(path);
    }
    void Register() {RegisterApplication(false);}
    void RegisterApplication(bool instrument,string catalogName=null) {
      using(var picker=new OpenFileDialog{Filter="Windows applications (*.exe)|*.exe",CheckFileExists=true}) {
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        string file=picker.FileName, name=catalogName??Ask("Register application","Application name",Path.GetFileNameWithoutExtension(file));
        if(String.IsNullOrWhiteSpace(name))return;
        var version=FileVersionInfo.GetVersionInfo(file);
        prefs.Applications.RemoveAll(a=>String.Equals(a.Executable,file,StringComparison.OrdinalIgnoreCase)||String.Equals(a.Name,name,StringComparison.OrdinalIgnoreCase));
        prefs.Applications.Add(new MusicApp{Name=name,Executable=file,Publisher=version.CompanyName,Version=version.FileVersion,Mode=instrument?"Standalone instrument":"Standalone"});
        Core.Save(prefs);Refresh(true);
      }
    }
    string Ask(string caption,string label,string value="") {
      using(var dialog=new Form{Icon=Icon,Text=caption,BackColor=Dark,ForeColor=Ink,Font=Theme.Body,ClientSize=new Size(430,154),
        StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false}) {
        var field=new TextBox{Text=value,Location=new Point(14,43),Width=399,AccessibleName=label,BackColor=Theme.Surface,ForeColor=Ink};
        var save=MakeButton("Save",()=>{},108);save.Location=new Point(302,88);save.DialogResult=DialogResult.OK;
        var keys=KeyboardButton(dialog);keys.Location=new Point(14,88);
        var cancel=MakeButton("Cancel",()=>{},108);cancel.Location=new Point(169,88);cancel.DialogResult=DialogResult.Cancel;
        dialog.Controls.AddRange(new Control[]{new Label{Text=label,AutoSize=true,Location=new Point(14,13)},field,keys,cancel,save});
        dialog.ActiveControl=field;dialog.AcceptButton=save;dialog.CancelButton=cancel;
        return ShowHandheldDialog(dialog)==DialogResult.OK?field.Text.Trim():null;
      }
    }
  }
}
