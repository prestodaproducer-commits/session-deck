// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    static string Battery() {
      var state=SystemInformation.PowerStatus;
      if((state.BatteryChargeStatus&BatteryChargeStatus.NoSystemBattery)!=0||state.BatteryLifePercent<0||state.BatteryLifePercent>1)
        return "Battery unavailable";
      string mode=(state.BatteryChargeStatus&BatteryChargeStatus.Charging)!=0?"Charging":
        state.PowerLineStatus==PowerLineStatus.Online?"AC":state.PowerLineStatus==PowerLineStatus.Offline?"Battery":"Power unknown";
      return String.Format("{0:P0} · {1}",state.BatteryLifePercent,mode);
    }
    void VolumeStep(int change) {
      Core.RequireInstalled();
      float? before=Audio.EndpointVolume();
      if(!before.HasValue){message.Text="Windows output volume is unavailable.";return;}
      var result=Audio.EndpointVolume(before.Value+change/100f);
      var text=result.HasValue?String.Format("Windows volume  {0:P0}",result.Value):"Windows volume unavailable";
      message.Text=text;
      if(overlayVolume!=null&&!overlayVolume.IsDisposed)overlayVolume.Text=text;
      ReadMetric("Windows volume",text,result??-1);
    }
    void AudioPage() {
      var routes=Cards(247,69);
      Metric(routes,"Default output",Theme.Cyan).Read(Audio.Default(false));
      Metric(routes,"Default input",Theme.Violet).Read(Audio.DefaultInput());
      Metric(routes,"Windows volume",Theme.Blue).Read(VolumeText());
      Heading("Windows audio levels");
      var levels=Cards(232,67);
      outputPeak=Metric(levels,"Output peak",Cyan);inputPeak=Metric(levels,"Input peak",Theme.Violet);
      UpdateAudioMeters();
      audioMeters.Start();
      levels.Disposed+=(s,e)=>{audioMeters.Stop();outputPeak=null;inputPeak=null;};
      Actions(Do("Volume −5%",()=>VolumeStep(-5)),Do("Volume +5%",()=>VolumeStep(5)),
        Do("Choose Windows device",()=>Core.Open("ms-settings:sound")),Do("Bluetooth devices",()=>Core.Open("ms-settings:bluetooth")));
      Heading("Connected devices and routing");
      Actions(Do("Refresh devices",()=>Navigate("Audio")),Do("USB and external devices",()=>Core.Open("ms-settings:bluetooth")),
        Do("Displays and docks",()=>Core.Open("ms-settings:display")),Do("External storage",()=>Navigate("Sound Library")));Line(Audio.Default(true));Line(Audio.EnginePeriods());
      string[] input=Audio.Endpoints(1),output=Audio.Endpoints(0),asio=Audio.Asio();
      Line("Playback  ·  "+(output.Length==0?"No active outputs":String.Join(", ",output)));
      Line("Capture  ·  "+(input.Length==0?"No active inputs":String.Join(", ",input)));
      Line("MIDI  ·  "+Midi.Summary(Midi.Inputs())+" / "+Midi.Summary(Midi.Outputs()));
      Line("Displays  ·  "+String.Join(", ",Screen.AllScreens.Select(screen=>screen.Bounds.Width+" × "+screen.Bounds.Height)));
      Line("microSD  ·  "+(library??"SONUS_LIBRARY disconnected"));
      Heading("ASIO and diagnostics");
      Line(asio.Length==0?"No ASIO registrations detected. Set interface buffers in the DAW or vendor control panel.":
        "Registered ASIO drivers  ·  "+String.Join(", ",asio)+"  /  Manage buffers in the host.");
      Actions(Do("48 kHz tone",()=>PlayTone(48000)),Do("44.1 kHz tone",()=>PlayTone(44100)),
        Do("Interfaces and controllers",()=>Core.Open(Path.Combine(Core.Root,"docs","CONTROLLERS.md"))),
        Do("Audio diagnostics",()=>Core.Open(Path.Combine(Core.Root,"docs","AUDIO.md"))));
      AudioMidiControls();
    }
    string VolumeText() {
      var value=Audio.EndpointVolume();
      return value.HasValue?String.Format("{0:P0}",value.Value):"Unavailable";
    }
    void UpdateAudioMeters() {
      if(outputPeak==null||inputPeak==null||!ContainsFocus||WindowState==FormWindowState.Minimized)return;
      float? output=Audio.EndpointPeak(0),input=Audio.EndpointPeak(1);
      outputPeak.Read(output.HasValue?String.Format("{0:P0}",output.Value):"Unavailable",output??-1);
      inputPeak.Read(input.HasValue?String.Format("{0:P0}",input.Value):"Unavailable",input??-1);
    }
    async void PlayTone(int rate) {
      if(playingTone)return;
      playingTone=true;
      try {
        await System.Threading.Tasks.Task.Run(()=>Audio.Tone(rate));
        if(!IsDisposed&&current=="Audio")message.Text="Windows playback completed.";
      } catch(Exception error){Core.Log(error);if(!IsDisposed&&current=="Audio")message.Text=error.Message;}
      finally{playingTone=false;}
    }
    void PerformancePage() {
      Overview(true);
      Heading("Power profiles");
      var grid=Cards(172,48);
      string schemes=Core.Tool("powercfg.exe","/list");
      for(int i=0;i<Core.ProfileNames.Length;i++) {
        int index=i;
        var b=(ConsoleButton)MakeButton(Core.ProfileNames[i],()=>{Core.SelectProfile(index);power=Core.Profile();Navigate("Performance");});
        b.Enabled=schemes.IndexOf(Core.ProfileIds[i],StringComparison.OrdinalIgnoreCase)>=0;
        b.Primary=Core.ProfileNames[i]==power;grid.Controls.Add(b);
      }
      Heading("Background activity");
      var list=Results("Processes by working set",134);
      var all=Process.GetProcesses();
      try {
        var inOrder=all.Select(p=>{ try{return Tuple.Create(p.ProcessName,p.WorkingSet64);}catch(InvalidOperationException){return null;}catch(System.ComponentModel.Win32Exception){return null;} })
          .Where(p=>p!=null).OrderByDescending(p=>p.Item2).Take(6);
        Filter(list,inOrder.Select(p=>new Entry(p.Item1,String.Format("{0:F0} MiB working set",p.Item2/1048576d),null)),"");
      }finally{foreach(var p in all)p.Dispose();}
      Actions(Do("Refresh process snapshot",()=>Navigate("Performance")),Do("Task Manager",OpenTaskManager),Do("Notifications",()=>Core.Open("ms-settings:notifications")));
    }
    void SettingsPage() {
      Actions(Do("Discovery & import",()=>Navigate("Discovery")),Do("About & version",()=>Navigate("About")),Do("Workspace",()=>Navigate("Workspace")));
      var environment=Cards(207,77);
      Tile(environment,"Appearance",prefs.ReduceMotion?"Reduced motion":"Standard motion","UI",()=>{
        prefs.ReduceMotion=!prefs.ReduceMotion;Core.Save(prefs);Navigate("Settings");});
      Tile(environment,"Display","Brightness and orientation","DS",()=>Core.Open("ms-settings:display"));
      Tile(environment,"Audio & MIDI","Devices, routing and levels","AU",()=>Navigate("Audio"));
      Tile(environment,"Connectivity","Open quick settings","NW",()=>ShowOverlay(false));
      Tile(environment,"Controls","Touch keyboard and device controls","CT",()=>Core.Open("ms-settings:typing"));
      Tile(environment,"Storage","SSD and microSD libraries","SD",()=>Navigate("Sound Library"));
      Tile(environment,"Power","Battery and power profiles","PW",()=>Navigate("Performance"));
      Tile(environment,"Startup behavior",prefs.Fullscreen?"Start shortcut opens fullscreen":"Start shortcut opens windowed","ST",()=>{
        prefs.Fullscreen=!prefs.Fullscreen;Core.Save(prefs);Navigate("Settings");});
      Tile(environment,"Updates","Windows Update","UP",()=>Core.Open("ms-settings:windowsupdate"));
      Tile(environment,"Recovery","Windows recovery and SteamOS restoration","RC",()=>Core.Open(Path.Combine(Core.Root,"docs","RECOVERY.md")));
      Tile(environment,"Advanced Windows","Open Task Manager","WM",OpenTaskManager);
      Tile(environment,"About Session Deck","Windows-based music environment","SessionDeck",ShowProductAbout,Theme.Violet);
      Heading("Workspace setup");
      var workspaceActions=Actions(Do("Configure VST2 directory",SetVst2),Do("Set telemetry rate",ChangePoll),
        Do("Power menu",()=>ShowOverlay(true)),
        Do(fullscreen?"Windowed mode (F11)":"Return to fullscreen",ToggleWindow));
      windowModeButton=workspaceActions.Controls.OfType<Button>().Last();
      Line("Beta 4 starts on demand. Windows sign-in still uses your existing installation.");
      Line("Controller where available  ·  D-pad or stick to move  /  A select  /  B back  /  shoulders switch sections  /  X quick settings");
      KeyboardSettings();
      Heading("Desktop Mode");
      var returnShortcut=Picker("Controller shortcut to return to Session Deck");
      var returnOptions=new[]{"Off","BackAndStart","BothSticks"};
      returnShortcut.Items.AddRange(new[]{"Off","View + Menu","Click both sticks"});
      returnShortcut.SelectedIndex=Math.Max(0,Array.IndexOf(returnOptions,prefs.DesktopReturnShortcut));
      returnShortcut.SelectedIndexChanged+=(s,e)=>Safe(()=>{
        prefs.DesktopReturnShortcut=returnOptions[returnShortcut.SelectedIndex];Core.Save(prefs);
      });
      Actions(Do("Create desktop return shortcut",()=>Safe(()=>{
        AppShortcuts.CreateDesktopReturn();
        message.Text="Return to Session Deck is available on your desktop.";
      })));
      Heading("Startup Applications");
      Actions(Do("Manage Windows startup apps",()=>Core.Open("ms-settings:startupapps")));
    }
    void ShowProductAbout() {
      MessageBox.Show(this,
        Brand.Caption+"\n\nSession Deck is a custom-modified Windows-based music-production environment for Steam Deck LCD.\n\n"+
        "FM-1 .fwsc binaries run inside a Windows software emulator. Virtual flash is saved as a local file. Session Deck installation and updates leave the Steam Deck BIOS, UEFI, embedded controller and other hardware firmware untouched.\n\n"+
        "Windows and Valve recovery remain available. See Recovery in Settings before choosing any disk erase or format.",
        "About Session Deck",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    void SetVst2() {
      string path=Ask("VST2 directory","Folder path (blank clears it)",prefs.Vst2??"");
      if(path==null)return;
      if(path!=""&&!Directory.Exists(path))throw new DirectoryNotFoundException(path);
      prefs.Vst2=path;Core.Save(prefs);Refresh(true);
    }
    void ChangePoll() {
      int[] rates={1500,3000,5000,10000};
      prefs.PollMilliseconds=rates[(Array.IndexOf(rates,prefs.PollMilliseconds)+1)%rates.Length];
      status.Interval=prefs.PollMilliseconds;Core.Save(prefs);
      message.Text=String.Format("Telemetry refresh every {0:g} seconds",prefs.PollMilliseconds/1000d);
    }
    void OpenTaskManager(){Core.Open(Path.Combine(Environment.SystemDirectory,"Taskmgr.exe"));}
    void WriteDiscoveryReport() {
      Core.RequireInstalled();
      Directory.CreateDirectory(Path.Combine(Core.UserData,"logs"));
      string file=Path.Combine(Core.UserData,"logs","discovery-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".json");
      var info=new ProcessStartInfo(Application.ExecutablePath,"--report \""+file+"\""){UseShellExecute=false};
      using(var process=Process.Start(info)){}
      message.Text="Discovery report requested in the Session Deck logs folder.";
    }
    void SelectInstallerFolder() {
      using(var dialog=new FolderBrowserDialog{Description="Choose a folder for downloaded installers",ShowNewFolderButton=true}) {
        if(Directory.Exists(prefs.InstallerFolder))dialog.SelectedPath=prefs.InstallerFolder;
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        prefs.InstallerFolder=dialog.SelectedPath;Core.Save(prefs);Navigate("Install Center");
      }
    }
    Label overlayVolume;
    Timer overlayMotion; Bitmap overlayBackdrop;
    bool Confirm(string value){return MessageBox.Show(this,value,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
    void SetPower(string action) {
      Core.RequireInstalled();
      if(!Confirm(action+" Windows?"))return;
      if(action=="Sleep") {
        if(!Application.SetSuspendState(PowerState.Suspend,false,false))throw new InvalidOperationException("Windows did not enter sleep.");
      } else Core.Tool("shutdown.exe",action=="Restart"?"/r /t 0":action=="Sign out"?"/l":"/s /t 0");
    }
    Label OverlayLabel(string text,Font font,Color color) {
      return new Label{Text=text,AutoEllipsis=true,Font=font,ForeColor=color,Height=Px(36),Margin=new Padding(0,0,0,3)};
    }
    void ShowOverlay(bool powerMenu) {
      if(overlay!=null){bool same=overlayPower==powerMenu;CloseOverlay();if(same)return;}
      overlayPower=powerMenu;overlayReturnFocus=GetFocused(this);
      if(ClientSize.Width>0&&ClientSize.Height>0) {
        overlayBackdrop=new Bitmap(ClientSize.Width,ClientSize.Height);
        DrawToBitmap(overlayBackdrop,ClientRectangle);
        using(var graphics=Graphics.FromImage(overlayBackdrop))
        using(var dim=new SolidBrush(Color.FromArgb(135,Theme.Ink)))graphics.FillRectangle(dim,ClientRectangle);
      }
      overlay=new Panel{BackColor=Theme.Rail,TabStop=false};
      overlayCanvas=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Canvas,TabStop=false,BackgroundImage=overlayBackdrop,BackgroundImageLayout=ImageLayout.Stretch};
      overlayCanvas.Click+=(s,e)=>CloseOverlay();
      Controls.Add(overlayCanvas);overlayCanvas.Controls.Add(overlay);
      var stack=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(18,15,14,12)};
      overlay.Controls.Add(stack);
      stack.Controls.Add(OverlayLabel(powerMenu?"Power":"Quick settings",Theme.Heading,Ink));
      stack.Controls.Add(OverlayLabel(Battery(),Theme.Medium,Cyan));
      var actions=powerMenu?new[]{Do("Sleep",()=>SetPower("Sleep")),Do("Restart",()=>SetPower("Restart")),
        Do("Shut down",()=>SetPower("Shut down")),Do("Sign out",()=>SetPower("Sign out")),Do("Windows desktop",Close)}:
        new[]{Do("Volume −5%",()=>VolumeStep(-5)),Do("Volume +5%",()=>VolumeStep(5)),Do("Display and brightness",()=>Core.Open("ms-settings:display")),
          Do("Wi-Fi",()=>Core.Open("ms-settings:network-wifi")),Do("Bluetooth",()=>Core.Open("ms-settings:bluetooth")),
          Do("Audio & MIDI",()=>{CloseOverlay();Navigate("Audio");}),
          Do("Windows desktop",Close)};
      if(!powerMenu) {
        overlayVolume=OverlayLabel("Windows volume  "+VolumeText(),Theme.Body,Muted);stack.Controls.Add(overlayVolume);
        stack.Controls.Add(OverlayLabel(Core.Network(),Theme.Small,Muted));
      }
      stack.Controls.Add(KeyboardButton(this));
      if(!powerMenu)stack.Controls.Add(MakeButton("Beta Feedback & Diagnostics",()=>{CloseOverlay();ShowBetaFeedback();}));
      foreach(var item in actions)stack.Controls.Add(MakeButton(item.Item1,item.Item2));
      if(!powerMenu) {
        var profiles=new ConsolePicker{DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Theme.Surface,ForeColor=Ink,Font=Theme.Body,AccessibleName="Power profile"};
        profiles.Items.Add("Choose power profile");profiles.Items.AddRange(Core.ProfileNames);
        profiles.SelectedIndex=Math.Max(0,Array.IndexOf(Core.ProfileNames,Core.Profile())+1);
        profiles.SelectedIndexChanged+=(s,e)=>{if(profiles.SelectedIndex>0)Safe(()=>{Core.SelectProfile(profiles.SelectedIndex-1);power=Core.Profile();UpdateMetrics();});};
        stack.Controls.Add(profiles);
        stack.Controls.Add(MakeButton("Power menu",()=>ShowOverlay(true)));
      }
      var close=MakeButton("Close",CloseOverlay);stack.Controls.Add(close);
      stack.Resize+=(s,e)=>FitSheetRows(stack);
      overlayCanvas.BringToFront();FitOverlay();FitSheetRows(stack);stack.Controls.OfType<Button>().First().Focus();stack.AutoScrollPosition=Point.Empty;
      if(!prefs.ReduceMotion&&Visible) {
        int step=0;
        overlayMotion=new Timer{Interval=24};
        overlayMotion.Tick+=(s,e)=>{
          FitOverlay(); step++;
          if(step<5)overlay.Left+=Px((5-step)*4);
          else {overlayMotion.Dispose();overlayMotion=null;}
        };
        overlayMotion.Start();
      }
    }
    void FitSheetRows(FlowLayoutPanel stack) {
      int width=Math.Max(Px(80),stack.ClientSize.Width-stack.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth);
      foreach(Control row in stack.Controls)row.Width=width-row.Margin.Horizontal;
    }
    void FitOverlay() {
      if(overlay==null)return;
      int width=Math.Min(ClientSize.Width,Px(360));
      overlay.Bounds=new Rectangle(ClientSize.Width-width,0,width,ClientSize.Height);
    }
    void CloseOverlay() {
      if(overlay==null)return;
      if(overlayMotion!=null){overlayMotion.Dispose();overlayMotion=null;}
      overlayCanvas.Dispose();overlayCanvas=null;overlay=null;overlayVolume=null;
      if(overlayBackdrop!=null){overlayBackdrop.Dispose();overlayBackdrop=null;}
      if(overlayReturnFocus!=null&&!overlayReturnFocus.IsDisposed)overlayReturnFocus.Focus();
      overlayReturnFocus=null;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData) {
      if(overlay!=null&&(keyData==Keys.Tab||keyData==(Keys.Tab|Keys.Shift))) {
        overlay.SelectNextControl(GetFocused(overlay),keyData==Keys.Tab,true,true,true);return true;
      }
      return base.ProcessCmdKey(ref msg,keyData);
    }
  }
}
