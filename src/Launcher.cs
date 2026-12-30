// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Sonus {
  static class Program {
    internal static DateTimeOffset ManagedEntryAt { get; private set; }
    [STAThread] static int Main(string[] args) {
      ManagedEntryAt = DateTimeOffset.Now;
      try {
        if (args.Length == 2) {
          if(args[0]=="--test-discovery"){DiscoveryTests.Run(args[1]);return 0;}
          if(args[0]=="--test-beta-feedback"){BetaFeedback.Test(args[1]);return 0;}
          var p = Core.Load();
          switch (args[0]) {
            case "--gpu":
              using (var gpu = new GpuUsage()) {
                Thread.Sleep(900);
                string usage = gpu.Sample();
                File.WriteAllText(args[1], usage);
                if (usage == "Unavailable" || usage == "Sampling…") return 1;
              }
              return 0;
            case "--audio-stream": File.WriteAllText(args[1], Audio.StreamTest(16)); return 0;
            case "--test-handheld":
              ConsoleButton.CheckFirmwareNotes();
              if(!TouchKeyboard.IsTouch(0xff515781L)||TouchKeyboard.IsTouch(0xff515701L)||TouchKeyboard.IsTouch(0)||
                !Launcher.KeyboardChordDown(0x4040,0x0040,"LeftStick") ||
                !Launcher.KeyboardChordDown(0x4080,0x0080,"RightStick") ||
                Launcher.KeyboardChordDown(0x4040,0x4040,"LeftStick") ||
                Launcher.KeyboardChordDown(0x4040,0x4000,"LeftStick") ||
                Launcher.KeyboardChordDown(0x4000,0,"LeftStick") ||
                Launcher.KeyboardChordDown(0x4080,0,"Off") ||
                Core.Json.Deserialize<Preferences>("{}").KeyboardShortcut!="LeftStick" ||
                Core.Json.Deserialize<Preferences>(Core.Json.Serialize(new Preferences {KeyboardShortcut="Off"})).KeyboardShortcut!="Off")
                throw new InvalidOperationException("Touch origin, keyboard shortcut, or preference test failed.");
              File.WriteAllText(args[1],"PASS first press, hold, release, cancellation, chords and 12 repeated firmware notes, touch-origin classification, chord edge and disabled behavior, old preferences and persistence serialization.");
              return 0;
            case "--test-sample-lab":SampleValidation.Run(args[1]);return 0;
            case "--test-wave":
              var wave=WaveFile.Read(args[1]);
              float[] peaks=wave.Peaks();
              if(peaks.Length!=128||peaks.Max()<0.01f||peaks.Max()>1)throw new InvalidOperationException("PCM waveform range");
              using(var media=wave.Player(0.25f)){
                using(var stream=media.Stream)media.Load();
              }
              File.WriteAllText(args[1]+".pass.txt","PASS PCM waveform bins and Windows SoundPlayer load at 25% preview gain.");
              return 0;
            case "--hardware": File.WriteAllText(args[1], HardwareStatus.Snapshot()); return 0;
            case "--assets": Brand.Assets(args[1]); return 0;
            case "--tones": Audio.Tone(44100); Audio.Tone(48000); File.WriteAllText(args[1], "Windows returned from both playback calls. Audibility requires listening."); return 0;
            case "--report":
              var apps = Core.Discover(p);
              File.WriteAllText(args[1], Core.Json.Serialize(new {
                Time = DateTimeOffset.Now.ToString("o"), Applications = apps, Plugins = Core.PluginPaths(p).ToArray(),
                ConfiguredContent = p.Libraries, MissingContent = p.Libraries.Where(x => !Directory.Exists(x)).ToArray(),
                MissingDependencies = apps.Where(a => !a.Installed).Select(a => a.Name + " executable unavailable").ToArray(),
                Projects = Core.Projects, MicroSD = Core.Library(p), DefaultAudio = Audio.Default(true),
                Outputs = Audio.Endpoints(0), Inputs = Audio.Endpoints(1), Asio = Audio.Asio(), Power = Core.Profile(),
                MidiInputs = Midi.Inputs(), MidiOutputs = Midi.Outputs(), EnginePeriods=Audio.EnginePeriods(), WindowsVolume=Audio.EndpointVolume(), OutputPeak=Audio.EndpointPeak(0), InputPeak=Audio.EndpointPeak(1)
              }));
              return 0;
            case "--test-core":
              string fixture = Path.Combine(Environment.SystemDirectory, "notepad.exe");
              try { Firmware.VerifyRuntime(fixture,Firmware.LiveHash);throw new InvalidOperationException("Unpinned emulator accepted"); }
              catch(InvalidDataException) { }
              uint midiCc=0x6420B3u;
              if(Midi.MapControl(midiCc,32,74)!=0x644AB3u ||
                 Midi.MapControl(0x6420E3u,32,74)!=0x6420E3u || Midi.MapControl(midiCc,32,123)!=midiCc)
                throw new InvalidOperationException("MIDI Learn message safety");

              p.Applications.Add(new MusicApp { Name = "SONUS fixture", Executable = fixture });
              p.Applications.Add(new MusicApp { Name = "Absent fixture", Executable = @"Z:\missing-fictional-file.exe" });
              var detected = Core.Discover(p);
              if (!detected.Any(a => a.Name == "SONUS fixture" && a.Installed) || detected.Any(a => a.Name == "Absent fixture"))
                throw new InvalidOperationException("Executable registration");
              if (!detected.Any(a => a.Name == "Ableton Live 12 Suite")) throw new InvalidOperationException("Vendor catalog");
              if (!detected.Single(a => a.Name == "FL Studio").Installed) {
                string privateDirectory = Path.Combine(Path.GetDirectoryName(args[1]), "fixture-" + Guid.NewGuid().ToString("N"));
                string fake = Path.Combine(privateDirectory, "FL64.exe");
                Directory.CreateDirectory(privateDirectory);
                try {
                  File.Copy(fixture, fake);
                  var found = Core.Discover(p, new[] { privateDirectory }).Single(a => a.Name == "FL Studio");
                  if (!found.Installed || found.Executable != fake) throw new InvalidOperationException("Automatic app discovery");
                } finally {
                  if (File.Exists(fake)) File.Delete(fake);
                  Directory.Delete(privateDirectory);
                }
              }
              string linkFolder=Path.Combine(Path.GetDirectoryName(args[1]),"shortcut-fixture-"+Guid.NewGuid().ToString("N"));
              var linkApp=new MusicApp {Name="SONUS fixture",Executable=fixture};
              try {
                var shortcut=AppShortcuts.Set(linkApp,true,linkFolder);
                if(!File.Exists(shortcut))throw new InvalidOperationException("Shortcut create");
                AppShortcuts.Set(linkApp,false,linkFolder);
                if(File.Exists(shortcut))throw new InvalidOperationException("Shortcut remove");
              } finally { if(Directory.Exists(linkFolder))Directory.Delete(linkFolder); }
              if (Audio.Default(true).Contains("Unavailable")) throw new InvalidOperationException("Audio format lookup");
              string actualVolume = Core.Library(p);
              p.VolumeId = @"\\?\Volume{00000000-0000-0000-0000-000000000000}\";
              if (Core.Library(p) != null) throw new InvalidOperationException("Missing volume handling");
              if (!Core.Json.Deserialize<Preferences>(Core.Json.Serialize(p)).Applications.Any(a => a.Executable == fixture))
                throw new InvalidOperationException("Preferences round trip");
              string preferenceFixture = Path.Combine(Path.GetDirectoryName(args[1]), "preferences-fixture-" + Guid.NewGuid().ToString("N") + ".json");
              try {
                p.Fullscreen = false;
                Core.Save(p, preferenceFixture);
                p.Fullscreen = true;
                Core.Save(p, preferenceFixture);
                if (!Core.Load(preferenceFixture).Fullscreen || Core.Load(preferenceFixture + ".previous").Fullscreen)
                  throw new InvalidOperationException("Preference persistence and previous revision");
                File.WriteAllText(preferenceFixture,"invalid JSON");
                if(Core.Load(preferenceFixture).Fullscreen)throw new InvalidOperationException("Preference recovery");
              } finally {
                File.Delete(preferenceFixture);
                File.Delete(preferenceFixture + ".previous");
                File.Delete(preferenceFixture + ".new");
              }
              File.WriteAllLines(args[1], new[] { "PASS executable registration and missing fixture", "PASS vendor catalog and automatic folder discovery", "PASS managed Windows shortcut create and remove", "PASS WASAPI format lookup", "PASS missing volume handling", "PASS preferences serialization, disk replacement and previous revision recovery", "Configured volume: " + actualVolume });
              return 0;
          }
        }
        if (args.Length==3 && args[0]=="--watch-session") return StartupWatch.Run(args);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (sender, error) => Core.Log(error.Exception);
        if (args.Length == 2 && (args[0] == "--test-portable"||args[0]=="--test-virtual"||args[0]=="--test-home")) {
          Exception failure=null;
          using(var form=new Launcher(true)) {
            form.Shown+=(sender,eventArgs)=>form.BeginInvoke((Action)(()=>{
              try {if(args[0]=="--test-virtual")form.TestVirtual(args[1]);else if(args[0]=="--test-home")form.TestHome(args[1]);else form.TestPortable(args[1]);}
              catch(Exception error){failure=error;}
              finally{form.Close();}
            }));
            Application.Run(form);
          }
          if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
          return 0;
        }
        if(args.Length==2&&args[0]=="--test-deck-layout"){
          using(var form=new Launcher(false))form.CheckDeckLayout(args[1]);
          return 0;
        }
        if (args.Length == 2 && args[0] == "--test-ui") {
          using (var form = new Launcher(true)) form.Test(args[1]);
          return 0;
        }
        if (args.Length == 2 && args[0] == "--test-desktop") {
          using (var form = new Launcher(true)) {
            form.Show();
            Application.DoEvents();
            File.WriteAllLines(args[1], form.TestDesktopReturn());
          }
          return 0;
        }
        bool first;
        using (var mutex = new Mutex(true, @"Local\"+"SessionDeck.ModBeta4"+".Launcher", out first)) {
          if (!first) {
            if (!args.Contains("--sign-in") && !args.Contains("--start-session") && !args.Contains("--recover-sign-in")) {
              if (args.Contains("--return")) RequestReturn();
              else PostMessage((IntPtr)0xffff, ShowMessage, IntPtr.Zero, IntPtr.Zero);
            }
            return 0;
          }
          if(!args.Contains("--sign-in")&&!args.Contains("--start-session")&&!args.Contains("--recover-sign-in"))Migration.Begin();
          bool primary=args.Length==1 && args[0]=="--start-session";
          bool signIn=primary||(args.Length==1 && (args[0]=="--sign-in"||args[0]=="--recover-sign-in"));
          using (var form = new Launcher(signIn || args.Contains("--workstation") || args.Contains("--return"), signIn, primary)) Application.Run(form);
        }
        return Environment.ExitCode;
      } catch (Exception error) {
        Core.Log(error);
        if (args.Length == 2) { try { File.WriteAllText(args[1] + ".error.txt", error.ToString()); } catch {} }
        else if (!args.Contains("--sign-in") && !args.Contains("--start-session") && !args.Contains("--recover-sign-in") && !args.Contains("--watch-session")) MessageBox.Show(error.Message, "Session Deck");
        return 1;
      }
    }

    internal static readonly uint ShowMessage = RegisterWindowMessage("SessionDeck.ModBeta4"+".ShowLauncher");
    internal static readonly uint ReturnMessage = RegisterWindowMessage("SessionDeck.ModBeta4"+".ReturnToMode");
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr window, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

    static void RequestReturn() {
      if (ReturnMessage == 0) return;
      using (var current = Process.GetCurrentProcess()) {
        foreach (var process in Process.GetProcessesByName(current.ProcessName)) {
          using (process) {
            try {
              if (process.Id == current.Id || process.SessionId != current.SessionId || process.MainWindowTitle != BuildIdentity.Name) continue;
              var handle = process.MainWindowHandle;
              if (handle == IntPtr.Zero) continue;
              AllowSetForegroundWindow(process.Id);
              PostMessage(handle, ReturnMessage, IntPtr.Zero, IntPtr.Zero);
            } catch (InvalidOperationException) { }
          }
        }
      }
    }
  }

  internal sealed partial class Launcher : Form {
    internal static readonly Color Ink=Theme.Ink, Muted=Theme.Muted, Cyan=Theme.Cyan, Dark=Theme.Canvas, Surface=Theme.Surface;
    readonly string[] sections = { "Home", "Studio", "Instruments", "Firmware", "Sound Library", "Projects", "Audio", "Performance", "Settings", "Install Center" };
    static string SectionLabel(string key) {
      switch(key) {
        case "Studio":return "DAW Mode";
        case "Instruments":return "Instrument Mode";
        case "Firmware":return "FM-1 Emulation";
        case "Audio":return "Audio & MIDI";
        case "Sound Library":return "Sample Lab";
        case "Sample Lab":return "Sample Editor";
        default:return key;
      }
    }
    readonly Preferences prefs;
    readonly TouchFlow nav=new TouchFlow(),body=new TouchFlow();
    readonly Label title=new Label(),message=new Label();
    readonly HeaderStatus headerStatus=new HeaderStatus{Dock=DockStyle.Fill};
    Button desktop;
    readonly Timer status = new Timer { Interval = 3000 }, controller = new Timer { Interval = 100 };
    readonly Timer desktopController = new Timer { Interval = 100 };
    readonly Core.CpuUsage cpu = new Core.CpuUsage();
    string current, library, cpuSample, power, audio;
    string[] plugins = new string[0];
    MusicApp[] apps = new MusicApp[0];
    readonly Dictionary<string, MetricCard> metrics = new Dictionary<string, MetricCard>();
    Panel rail; Control startupSurface; bool pendingSignIn; DateTime statusRead;
    GpuUsage gpu;
    string gpuSample;
    NotifyIcon tray;
    ContextMenuStrip trayMenu;
    bool fullscreen, busy, playingTone;
    bool desktopMode;
    readonly ushort[] previousDesktopButtons = new ushort[4];
    Rectangle windowedBounds;
    TableLayoutPanel split;
    DateTime scanned;
    bool discoveryKnown, discoveryFailed, backgroundStatusBusy;
    DateTimeOffset firstSurfaceAt, processStartedAt, preferencesLoadedAt;
    string networkStatus;
    ushort previousButtons;
    int previousScrollStick;
    readonly Panel bodyClip=new Panel{Dock=DockStyle.Fill};
    TableLayoutPanel contentGrid;
    int libraryStickTicks;
    void FitLibraryViewport(){
      // Keep AutoScroll for focus, layout and pan. Clip its narrow native rail behind
      // the host's right edge so only the wide outer control operates the page.
      if(InLab(current)){
        body.Bounds=new Rectangle(0,0,bodyClip.ClientSize.Width+SystemInformation.VerticalScrollBarWidth,bodyClip.ClientSize.Height);
      }
    }

    internal Launcher(bool fullscreenStartup=false,bool signIn=false,bool primary=false) {
      using(var process=Process.GetCurrentProcess())processStartedAt=process.StartTime;
      prefs=Core.Load();
      preferencesLoadedAt=DateTimeOffset.Now;
      Icon=Brand.LoadIcon();Text=BuildIdentity.Name;Font=Theme.Body;ForeColor=Ink;BackColor=Dark;
      AutoScaleMode=AutoScaleMode.Dpi;StartPosition=FormStartPosition.CenterScreen;
      ClientSize=new Size(1120,676);MinimumSize=new Size(490,360);KeyPreview=true;
      if(fullscreenStartup||prefs.Fullscreen) {
        fullscreen=true;StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;Bounds=Screen.PrimaryScreen.Bounds;
      }
      pendingSignIn=signIn;
      if(signIn)ShowStartupSurface();else BuildConsole();
      Shown+=(s,e)=>{
        if(startupSurface!=null)startupSurface.Update();
        BeginInvoke((Action)(()=>{
          if(IsDisposed)return;
          try {
            if(signIn){BuildConsole();Activate();}
            CompleteStartup();
            EventHandler initialize = null;
            initialize = (sender, args) => {
              Application.Idle -= initialize;
              if(IsDisposed)return;
              Safe(()=>{
                if(primary)StartupWatch.Attach();
                StartConsoleServices(signIn);
              });
            };
            Application.Idle += initialize;
          }catch(Exception error){
            Core.Log(error);
            if(signIn){Environment.ExitCode=1;Close();}
            else message.Text=error.Message;
          }
        }));
      };
    }
    void BuildConsole() {
      var outer = Grid(1, 2);
      outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 69)); outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
      Controls.Add(outer);
      keyboard=new TouchKeyboard(this,RevealKeyboardField);
      var header = Grid(6, 1);
      header.Padding = new Padding(12, 6, 12, 6); header.BackColor = Theme.Rail;
      header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 226));
      header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
      for(int i=0;i<4;i++)header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
      header.Controls.Add(new BrandBanner { Dock = DockStyle.Fill, AccessibleName = "Session Deck" }, 0, 0);
      header.Controls.Add(headerStatus,1,0);
      var quick=(ConsoleButton)MakeButton("Quick settings",()=>ShowOverlay(false),144); quick.GlyphKey="Settings";
      var menu=(ConsoleButton)MakeButton("Power",()=>ShowOverlay(true),108); menu.GlyphKey="Power";
      var keyboardButton=KeyboardButton(this);
      header.Controls.Add(keyboardButton,2,0);
      header.Controls.Add(quick,3,0); header.Controls.Add(menu,5,0);
      var workspaceButton=(ConsoleButton)MakeButton("Workspace",()=>Navigate("Workspace"),45);workspaceButton.GlyphKey="Workspace";
      header.Controls.Add(workspaceButton,4,0);
      Action fitHeader=()=>{
        bool compact=ClientSize.Width<Px(720);
        header.ColumnStyles[0].Width=Px(compact?112:312);
        bool icons=ClientSize.Width<Px(895);
        quick.Width=Px(icons?45:151);menu.Width=Px(45);
        keyboardButton.Width=Px(icons?45:124);
      };
      Resize+=(s,e)=>fitHeader();fitHeader();
      outer.Controls.Add(header, 0, 0);
      split = Grid(2, 1);
      split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 184)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
      outer.Controls.Add(split, 0, 1);
      rail=Grid(1,2); var railGrid=(TableLayoutPanel)rail;
      railGrid.RowStyles.Add(new RowStyle(SizeType.Percent,100)); railGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,62));
      rail.BackColor=Theme.Rail;
      ConfigureFlow(nav); nav.Padding = new Padding(8, 12, 7, 4);
      RailPages(false);
      railGrid.Controls.Add(nav,0,0);
      desktop=MakeButton("Desktop Mode",EnterDesktopMode,145); ((ConsoleButton)desktop).GlyphKey="Desktop"; desktop.Dock=DockStyle.Fill; desktop.Margin=new Padding(8,5,8,8);
      railGrid.Controls.Add(desktop,0,1); split.Controls.Add(rail,0,0);
      var main = contentGrid = Grid(2, 3);
      main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,Px(36)));
      main.Padding = new Padding(20, 11, 19, 5);
      main.RowStyles.Add(new RowStyle(SizeType.Absolute, 49)); main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
      main.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
      body.Padding=new Padding(0,0,0,12);
      split.Controls.Add(main, 1, 0);
      title.Font = Theme.Heading; title.Dock = DockStyle.Fill;
      message.Dock = DockStyle.Fill; message.ForeColor = Cyan; message.Font=Theme.Small; message.AutoEllipsis = true;
      ConfigureFlow(body); body.Resize += (s,e) => FitRows();
      main.Controls.Add(title, 0, 0); main.Controls.Add(bodyClip, 0, 1);
      bodyClip.Controls.Add(body);bodyClip.Resize+=(s,e)=>FitLibraryViewport();
      main.Controls.Add(new TouchScrollBar(body){Dock=DockStyle.Fill,Margin=Padding.Empty},1,1);
      main.Controls.Add(message,0,2);main.SetColumnSpan(message,2);
      Resize += (s,e) => { FitNavigation(); FitOverlay(); };
      audioMeters.Tick += (s,e) => Safe(UpdateAudioMeters);
      status.Tick += (s,e) => Safe(UpdateStatus);
      controller.Tick += (s,e) => ReadController();
      desktopController.Tick += (s,e) => Safe(ReadDesktopController);
      Activated += (s,e) => controller.Start();
      Deactivate += (s,e) => { controller.Stop(); previousButtons=0;previousScrollStick=0; };
      homeRefresh.Tick+=(s,e)=>Safe(ApplyHomeRefresh);
      Disposed += (s,e) => { keyboard.Dispose(); desktopController.Dispose(); };
      takeStatus.Tick+=(s,e)=>{
        if(recording){title.Text="● REC  "+take.Seconds.ToString("0.0")+"s    /    "+LabTitle(current);return;}
        takeStatus.Stop();if(InLab(current))title.Text="Sample Lab   /   "+LabTitle(current);
        message.Text=(take.Failure??"")+" "+take.PathName;
      };
      FormClosing+=(s,e)=>{if(recording){take.Stop();e.Cancel=true;message.Text="Saving take. Close after recording stops.";}};
      Disposed+=(s,e)=>{takeStatus.Dispose();recoverTimer.Dispose();};
      FormClosing+=(s,e)=>Safe(SaveRecovery);
      FormClosing += (s,e)=>{if(workspaceActive)try{RestoreWorkspace();}catch(Exception error){Core.Log(error);}};
      FormClosed += (s,e) => { if(pageJobs!=null){pageJobs.Cancel();pageJobs.Dispose();} resourceUpdates.Dispose();homeRefresh.Dispose(); if(firmwareStrip!=null)firmwareStrip.Dispose(); status.Dispose(); controller.Dispose(); audioMeters.Dispose(); if(startupMotion!=null)startupMotion.Dispose(); StopPreview(); if(sampleAudio!=null)sampleAudio.Dispose(); if (tray != null) { tray.Visible = false; tray.Dispose(); } if (trayMenu != null) trayMenu.Dispose(); if (gpu != null) gpu.Dispose(); };
      KeyDown += (s,e) => {
        if(e.KeyCode==Keys.F11){ToggleWindow();e.Handled=true;}
        if(e.KeyCode==Keys.Escape){Back();e.Handled=true;}
        if((e.KeyCode==Keys.PageUp||e.KeyCode==Keys.PageDown)&&!(GetFocused(this) is SampleResults)){ScrollPage(e.KeyCode==Keys.PageUp?-1:1);e.Handled=true;}
      };
      UpdateHeader();Navigate(Migration.FirstRun?"Discovery":sections.Contains(HomePrefs.Landing)?HomePrefs.Landing:"Home");FitNavigation();
    }
    void StartConsoleServices(bool signIn) {
      status.Interval=Math.Max(1500,Math.Min(10000,prefs.PollMilliseconds));
      cpuSample=cpu.Sample();status.Start();controller.Enabled=ContainsFocus;
      RefreshStatus(true);Refresh(false);RefreshRecent();
      if(current!="Sound Library")Safe(()=>{if(sampleIndex.Locations().Any(l=>l.Enabled))StartIndex(false);});
      string[] args=Environment.GetCommandLineArgs();
      if(args.Length==1||signIn||args.Contains("--workstation")||args.Contains("--return"))SetupTray();
    }
    static TableLayoutPanel Grid(int columns, int rows) {
      return new TableLayoutPanel { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = Padding.Empty };
    }
    static void ConfigureFlow(FlowLayoutPanel flow) {
      flow.Dock = DockStyle.Fill; flow.FlowDirection = FlowDirection.TopDown; flow.WrapContents = false; flow.AutoScroll = true;
    }
    protected override void WndProc(ref Message msg) {
      if (Program.ShowMessage != 0 && msg.Msg == Program.ShowMessage) ShowLauncher();
      if (Program.ReturnMessage != 0 && msg.Msg == Program.ReturnMessage) ReturnToSonus();
      base.WndProc(ref msg);
      if ((msg.Msg == 0x007E || msg.Msg == 0x02E0) && IsHandleCreated)
        BeginInvoke((Action)ReflowDisplay);
      if(msg.Msg==0x0218&&msg.WParam.ToInt64()==0x0012&&IsHandleCreated&&current!=null)
        BeginInvoke((Action)(()=>{if(!IsDisposed){ReflowDisplay();RefreshStatus(true);}}));
    }
    void ReflowDisplay() {
      if (IsDisposed || WindowState != FormWindowState.Normal) return;
      var screen = Screen.FromRectangle(Bounds);
      if (fullscreen) Bounds = screen.Bounds;
      else {
        var area = screen.WorkingArea;
        int width = Math.Min(Width, area.Width), height = Math.Min(Height, area.Height);
        Bounds = new Rectangle(Math.Max(area.Left, Math.Min(Left, area.Right - width)),
          Math.Max(area.Top, Math.Min(Top, area.Bottom - height)), width, height);
      }
      FitNavigation();
      FitRows(); body.PerformLayout();
      if(body.HorizontalScroll.Visible) ResetViewportWidth();
    }
    void SetupTray() {
      trayMenu = new SessionMenu();
      trayMenu.Items.Add(ReturnShortcut.Name, null, (s,e) => ReturnToSonus());
      trayMenu.Items.Add("Quit Session Deck Beta 4", null, (s,e) => Close());
      tray = new NotifyIcon { Icon = Icon, Text = BuildIdentity.Name, ContextMenuStrip = trayMenu, Visible = true };
      tray.DoubleClick += (s,e) => ReturnToSonus();
    }
    void EnterDesktopMode() {
      if (overlay != null) CloseOverlay();
      if (workspaceActive) RestoreWorkspace();
      desktopMode = true;
      WindowState = FormWindowState.Minimized;
      if (prefs.DesktopReturnShortcut == "Off") return;
      for (uint slot = 0; slot < previousDesktopButtons.Length; slot++) {
        Gamepad input;
        previousDesktopButtons[slot] = XInputGetState(slot, out input) == 0 ? input.Buttons : (ushort)0;
      }
      desktopController.Start();
    }
    protected override void OnResize(EventArgs e) {
      base.OnResize(e);
      if (desktopMode && WindowState != FormWindowState.Minimized && IsHandleCreated) {
        // Windows can still restore the old windowed bounds after this resize notification.
        BeginInvoke((Action)(() => {
          if (!IsDisposed && desktopMode && WindowState != FormWindowState.Minimized) ReturnToSonus();
        }));
      }
    }
    void ReturnToSonus() {
      var screen = Screen.FromControl(this);
      desktopMode = false;
      desktopController.Stop();
      SetFullscreen(true, screen);
      Activate();
    }
    void ShowLauncher() {
      if (desktopMode) { ReturnToSonus(); return; }
      if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
      Activate();
    }
    void Back() { if (overlay != null) CloseOverlay(); else if(InLab(current)&&trail.Count>0){returning=true;try{Navigate(trail.Pop());}finally{returning=false;}}else if(current!=null&&current!="Home")Navigate("Home"); }
    Button windowModeButton;
    void ToggleWindow() { SetFullscreen(!fullscreen, Screen.FromControl(this)); }
    void SetFullscreen(bool value, Screen screen) {
      if (value && Visible) windowedBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
      fullscreen = value;
      if(windowModeButton!=null&&!windowModeButton.IsDisposed)
        windowModeButton.Text=windowModeButton.AccessibleName=fullscreen?"Windowed mode (F11)":"Return to fullscreen";
      WindowState = FormWindowState.Normal;
      FormBorderStyle = fullscreen ? FormBorderStyle.None : FormBorderStyle.Sizable;
      if (fullscreen) Bounds = screen.Bounds;
      else {
        var area = screen.WorkingArea;
        if (!windowedBounds.IsEmpty && area.IntersectsWith(windowedBounds)) Bounds = windowedBounds;
        else {
          Size = new Size(Math.Min(1120, area.Width), Math.Min(700, area.Height));
          Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        }
        ReflowDisplay();
      }
      ReflowDisplay();
    }
    void ResetViewportWidth() {
      int offset=body.AutoScrollPosition.Y;
      body.AutoScroll=false;
      FitRows();
      body.AutoScroll=true;
      body.AutoScrollPosition=new Point(0,-offset);
    }
    float ScaleRatio { get { return CurrentAutoScaleDimensions.Width / 96f; } }
    int Px(int value) { return (int)Math.Round(value * ScaleRatio); }
    void FitNavigation() {
      if (split == null || nav.Width <= 0) return;
      bool lab=InLab(current);
      bool compact=ClientSize.Width < Px(680);
      split.ColumnStyles[0].Width = compact ? Px(lab?116:58) : Px(184);
      nav.Margin=compact&&!lab?Padding.Empty:new Padding(Px(3));
      nav.Padding=lab?new Padding(Px(6),Px(3),Px(6),Px(2)):
        compact?new Padding(Px(6),Px(10),0,Px(4)):new Padding(Px(8),Px(10),0,Px(4));
      // The flow's preferred width can extend under the neighbouring page.
      // Constrain hit rectangles to the actual allocated column.
      int available=Math.Min(nav.ClientSize.Width,(int)split.ColumnStyles[0].Width-(lab?Px(7):nav.Margin.Left));
      int extent=nav.Padding.Vertical;
      foreach (Button button in nav.Controls) {
        if(!lab)button.Margin=compact?Padding.Empty:new Padding(Px(2),0,0,0);
        button.Width = Math.Max(Px(52), available - nav.Padding.Horizontal - button.Margin.Horizontal);
        button.Height = Px(52);
        extent+=button.Height+button.Margin.Vertical;
      }
      nav.AutoScrollMinSize=new Size(0,extent);
    }
    void ScrollPage(int direction) {body.ScrollBy(direction*Math.Max(Px(48),body.ClientSize.Height-Px(48)));}
    [StructLayout(LayoutKind.Sequential)] struct Gamepad {
      internal uint Packet; internal ushort Buttons; internal byte LT, RT; internal short X, Y, RX, RY;
    }
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index, out Gamepad gamepad);
    void ReadDesktopController() {
      int chord = prefs.DesktopReturnShortcut == "BackAndStart" ? 0x0030 :
                  prefs.DesktopReturnShortcut == "BothSticks" ? 0x00c0 : 0;
      if (chord == 0) return;
      for (uint slot = 0; slot < previousDesktopButtons.Length; slot++) {
        Gamepad input;
        ushort buttons = XInputGetState(slot, out input) == 0 ? input.Buttons : (ushort)0;
        bool pressed = (buttons & chord) == chord && (previousDesktopButtons[slot] & chord) != chord;
        previousDesktopButtons[slot] = buttons;
        if (pressed) { ReturnToSonus(); break; }
      }
    }
    ContextMenuStrip controllerMenu;
    int controllerMenuIndex;
    void ReadController() {
      Gamepad input=new Gamepad(); bool found=false;
      if(!ContainsFocus&&(controllerMenu==null||!controllerMenu.Visible))return;
      for(uint slot=0;slot<4;slot++)if(XInputGetState(slot,out input)==0){found=true;break;}
      if(!found){previousButtons=0;previousScrollStick=0;return;}
      int scroll=input.RY>20000?-1:input.RY< -20000?1:0;
      if(scroll==0||scroll!=previousScrollStick)libraryStickTicks=0;
      if(scroll!=0&&overlay==null&&(controllerMenu==null||!controllerMenu.Visible)){
        var samples=GetFocused(this) as SampleResults;
        if(samples!=null){
          if(libraryStickTicks==0||libraryStickTicks>=3)samples.ScrollRows(scroll*(libraryStickTicks>12?25:5));
          libraryStickTicks++;
        }else if(scroll!=previousScrollStick)ScrollPage(scroll);
      }
      previousScrollStick=scroll;
      ushort buttons=input.Buttons;
      if(input.Y>19000)buttons|=1;
      if(input.Y< -19000)buttons|=2;
      if(input.X<-19000)buttons|=4; if(input.X>19000)buttons|=8;
      bool keyboardChord=KeyboardChordDown(input.Buttons,previousButtons,prefs.KeyboardShortcut);
      int down=buttons&~previousButtons; previousButtons=buttons;
      if(controllerMenu!=null&&controllerMenu.Visible){
        int count=controllerMenu.Items.Count;
        if(count==0||(down&0x2000)!=0){controllerMenu.Close();return;}
        if((down&5)!=0)controllerMenuIndex=(controllerMenuIndex+count-1)%count;
        if((down&10)!=0)controllerMenuIndex=(controllerMenuIndex+1)%count;
        controllerMenu.Items[controllerMenuIndex].Select();
        if((down&0x1000)!=0){var chosen=controllerMenu.Items[controllerMenuIndex];controllerMenu.Close();chosen.PerformClick();}
        return;
      }
      if(keyboardChord){Safe(()=>keyboard.Toggle(this));return;}
      Control scope=overlay == null ? (Control)this : overlay;
      Control focused=GetFocused(scope);
      var results=focused as SampleResults;
      if(results!=null){
        if((down&3)!=0){results.Step((down&1)!=0?-1:1);return;}
        if((down&0x1000)!=0){results.ActivateRow();return;}
      }
      if(HandleFieldNavigation(focused,down))return;
      HomeCarousel focusedCarousel=null;
      for(Control parent=focused;parent!=null;parent=parent.Parent){
        focusedCarousel=parent as HomeCarousel;
        if(focusedCarousel!=null)break;
      }
      if(focusedCarousel!=null&&(down&12)!=0)
        focusedCarousel.StepFocus(focused,(down&8)!=0?1:-1);
      if(focusedCarousel!=null&&(down&0x8000)!=0){controllerMenu=focusedCarousel.OpenFocusedMenu(focused);controllerMenuIndex=0;return;}
      if((down&(focusedCarousel==null?5:1))!=0)scope.SelectNextControl(focused,false,true,true,true);
      if((down&(focusedCarousel==null?10:2))!=0)scope.SelectNextControl(focused,true,true,true,true);
      if((down&0x2000)!=0)Back();
      if(overlay==null && (down&0x0300)!=0) {
        int offset=(down&0x0100)!=0?-1:1;
        var routes=InLab(current)?LabPages:sections;
        int index=Array.IndexOf(routes,current=="Presets"?"Sound Library":current);
        Navigate(routes[(index+offset+routes.Length)%routes.Length]);
        nav.Controls.OfType<Button>().First(b=>(string)b.Tag==current).Focus();
      }
      if((down&0x4000)!=0 && overlay==null)ShowOverlay(false);
      if((down&0x1000)!=0)SelectHandheld(GetFocused(overlay==null?(Control)this:overlay),this);
    }
    static Control GetFocused(Control root) {
      if(root.Focused)return root;
      var child=root.Controls.Cast<Control>().FirstOrDefault(c=>c.ContainsFocus);
      return child==null?null:GetFocused(child);
    }
    Button MakeButton(string text, Action action, int width = 280) {
      var button=new ConsoleButton { Text=text, Width=Px(width), Height=Px(InLab(current)?52:45), AutoEllipsis=true,
        Margin=new Padding(2,2,5,4), ForeColor=Ink, BackColor=Theme.Canvas, AccessibleName=text };
      button.Click+=(s,e)=>Safe(action);
      return button;
    }
    void Safe(Action action) {
      try { action(); } catch (Exception error) { Core.Log(error); message.Text = error.Message; }
    }
    void FitRows() {
      int width = Math.Max(1, body.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Px(15));
      foreach (Control row in body.Controls) {
        if (row is Label) row.MaximumSize = new Size(width, 0);
        if (row is SampleResults || row is ListBox || row is TextBox || row is ComboBox || row is WaveStrip || row is StudioArtwork) row.Width = width;
        if (row is Button && row.Tag is int) {
          row.Width = Math.Min(Px((int)row.Tag), width);
          row.Height = Px(InLab(current)?52:48);
        }
        var carousel=row as HomeCarousel;if(carousel!=null)carousel.Width=width;
        var grid=row as ConsoleGrid;
        if(grid!=null)grid.Fit(width);
      }
    }
    Label Line(string text, bool strong = false) {
      var label = new Label { Text = text, AutoSize = true, ForeColor = strong ? Cyan : Muted,
        Margin = new Padding(4, 6, 4, 8), UseMnemonic = false };
      body.Controls.Add(label);
      return label;
    }
    Button ActionRow(string text, Action action, int width = 280) {
      var b = MakeButton(text, action, width); b.Tag = width; body.Controls.Add(b); return b;
    }
    void Open(string text, string path) { ActionRow(text, () => Core.Open(path)); }
    void Navigate(string page) {
      if(recording&&!InLab(page)){take.Stop();message.Text="Saving take. Leave after recording stops.";return;}
      if (current != page && gpu != null) { gpu.Dispose(); gpu = null; gpuSample = null; }
      if (page == "Performance" && gpu == null) gpu = new GpuUsage();
      if(page!="Home")homeRefresh.Stop();
      if(InLab(page))StartProject();
      if(InLab(current))Safe(SaveRecovery);
      rememberEdit?.Invoke();rememberEdit=null;
      if(pageJobs!=null){pageJobs.Cancel();pageJobs.Dispose();pageJobs=null;}else if(activeSampleJob!=null)activeSampleJob.Cancel();
      if(activeSampleJob!=null)activeSampleJob=null;
      StopPreview();
      if(InLab(page))pageJobs=new CancellationTokenSource();
      if(current=="Sound Library")libraryPageY=-body.AutoScrollPosition.Y;
      SwitchLab(page);current = page; title.Text = InLab(page)?"Sample Lab   /   "+LabTitle(page):SectionLabel(page); message.Text = "";
      if(InLab(page)){FitNavigation();if(recoveryNotice!=null){message.Text=recoveryNotice;recoveryNotice=null;}}
      metrics.Clear();
      foreach (ConsoleButton b in nav.Controls) { b.Selected=(string)b.Tag==(page=="Presets"?"Sound Library":page); b.Invalidate(); }
      body.SuspendLayout();
      try {
        body.AutoScrollPosition = Point.Empty;
        while (body.Controls.Count > 0) body.Controls[0].Dispose();
        bool libraryMode=InLab(page);
        contentGrid.ColumnStyles[1].Width=libraryMode?Math.Max(52,Px(52)):Px(36);
        body.Dock=libraryMode?DockStyle.None:DockStyle.Fill;
        FitLibraryViewport();
        switch (page) {
          case "Home": SetupHome(); break;
          case "Discovery": DiscoveryPage(); break;
          case "Studio": ApplicationPage(false); break;
          case "Instruments": ApplicationPage(true); break;
          case "Projects": ProjectPage(); break;
          case "Firmware": FirmwarePage(); break;
          case "Presets": PresetPage(); break;
          case "Sound Library": LibraryPage(); break;
          case "Lab Projects": LabProjects(); break;
          case "Lab Record": RecordPage(); break;
          case "Lab Settings": LabSettings(); break;
          case "Lab Chop": case "Lab Warp": case "Sample Lab": SampleLabPage(); break;
          case "Kit Generator": SamplerPage(true); break;
          case "Sampler": SamplerPage(false); break;
          case "Sample Transfer": TransferPage(); break;
          case "Workspace": WorkspacePage(); break;
          case "About": AboutPage(); break;
          case "Audio": AudioPage(); break;
          case "Performance": PerformancePage(); break;
          case "Settings": SettingsPage(); break;
          case "Install Center": InstallPage(); break;
        }
        FitRows();
      } finally { body.ResumeLayout(true); }
      // A newly visible scrollbar narrows the themed rows. Measure their final wrapped height.
      if(body.VerticalScroll.Visible)body.PerformLayout();
      if(page=="Sound Library")body.ScrollBy(libraryPageY+body.AutoScrollPosition.Y);
      else if(InLab(page)&&labScroll.ContainsKey(page))body.ScrollBy(labScroll[page]+body.AutoScrollPosition.Y);
    }
    async void Refresh(bool manual) {
      if (busy) {refreshQueued|=manual;return;}
      busy = true;
      if (manual) message.Text = "Checking applications and plug-ins…";
      try {
        var snapshot = Core.Json.Deserialize<Preferences>(Core.Json.Serialize(prefs));
        var result = await Task.Run(() => Tuple.Create(Core.Discover(snapshot), Core.PluginPaths(snapshot).ToArray(), DiscoveryReport.Scan(snapshot,sampleIndex)));
        if (IsDisposed) return;
        inventory=result.Item3;
        WatchResources(snapshot);
        bool firmwareChanged=Firmware.SetInventory(inventory);
        bool changed = firmwareChanged||!apps.Select(a => a.Name + a.Executable + a.Version).SequenceEqual(result.Item1.Select(a => a.Name + a.Executable + a.Version))
          || !plugins.SequenceEqual(result.Item2);
        apps = result.Item1; plugins = result.Item2; discoveryKnown=true;discoveryFailed=false;
        if(changed||manual||current=="Discovery") {
          if(current=="Home")RefreshHomeWhenIdle();
          else if(current=="Discovery"||current=="Firmware"&&firmwareChanged||current=="Studio"||current=="Instruments"||current=="Install Center")Navigate(current);
        }
        if (manual) message.Text = "Application discovery complete";
      } catch(Exception error) {
        Core.Log(error);
        if(!IsDisposed){
          discoveryFailed=true;
          RefreshHomeWhenIdle();
          message.Text="Discovery failed. Select Refresh discovery to retry.";
        }
      } finally {busy=false;scanned=DateTime.UtcNow;if(refreshQueued&&!IsDisposed){refreshQueued=false;Refresh(true);}}
    }
    async void RefreshStatus(bool initial=false) {
      if(backgroundStatusBusy||(!initial&&(DateTime.UtcNow-statusRead).TotalSeconds<12))return;
      backgroundStatusBusy=true;statusRead=DateTime.UtcNow;
      string volume=prefs.VolumeId;
      try {
        var snapshot=await Task.Run(()=>Tuple.Create(Core.Library(new Preferences{VolumeId=volume}),
          Audio.Default(false),Core.Profile(),Core.Network()));
        if(IsDisposed)return;
        bool changed=!String.Equals(library,snapshot.Item1,StringComparison.OrdinalIgnoreCase);
        library=snapshot.Item1;audio=snapshot.Item2;power=snapshot.Item3;networkStatus=snapshot.Item4;
        if(changed&&(current=="Projects"||current=="Sound Library"||current=="Settings"))Navigate(current);
        else if(changed&&current=="Home")RefreshRecent();
        UpdateHeader();UpdateMetrics();
      }catch(Exception error){Core.Log(error);}
      finally{backgroundStatusBusy=false;}
    }
    void UpdateStatus() {
      if(WindowState==FormWindowState.Minimized)return;
      cpuSample=cpu.Sample();RefreshStatus();UpdateHeader();
      if(current=="Performance"&&gpu!=null)gpuSample=gpu.Sample();
      UpdateMetrics();
      if(current=="Audio")UpdateAudioMeters();
      if(!busy&&resourceUpdates.Ready&&(DateTime.UtcNow-scanned).TotalSeconds>=15){
        resourceUpdates.Drain(out _);Refresh(false);
      }else if((DateTime.UtcNow-scanned).TotalMinutes>=5)Refresh(false);
    }
    void ShowStartupSurface() {
      startupSurface=new StudioArtwork(true) { Dock=DockStyle.Fill };
      startupSurface.Paint+=(s,e)=>{if(firstSurfaceAt==default(DateTimeOffset))firstSurfaceAt=DateTimeOffset.Now;};
      Controls.Add(startupSurface);startupSurface.BringToFront();
      var started=Stopwatch.StartNew();
      startupMotion=new Timer{Interval=prefs.ReduceMotion?150:55};
      startupMotion.Tick+=(s,e)=>{
        if(started.ElapsedMilliseconds>=1300){startupMotion.Stop();return;}
        if(!prefs.ReduceMotion&&startupSurface!=null){
          var art=(StudioArtwork)startupSurface;art.Motion++;art.Invalidate();
        }
      };
      startupMotion.Start();
    }
    void CompleteStartup() {
      if(startupMotion!=null){startupMotion.Dispose();startupMotion=null;}
      if(startupSurface!=null){startupSurface.Dispose();startupSurface=null;}
      if(!pendingSignIn||IsDisposed)return;
      pendingSignIn=false;Update();
      try {
        Directory.CreateDirectory(Core.UserData);
        File.AppendAllText(Path.Combine(Core.UserData,"sign-in.jsonl"),Core.Json.Serialize(new {
          Time=DateTimeOffset.Now.ToString("o"),Pid=Process.GetCurrentProcess().Id,Ready=true,Fullscreen=fullscreen,
          Border=FormBorderStyle.ToString(),Monitor=Screen.FromControl(this).DeviceName,Width=Width,Height=Height,
          CoversMonitor=Bounds==Screen.FromControl(this).Bounds,Session=Process.GetCurrentProcess().SessionId,
          Visible=Visible,ForegroundAtReady=GetForegroundWindow()==Handle,Design="Phase 2",Revision="Post-boot",Build=BuildIdentity.Name,
          ProcessStarted=processStartedAt.ToString("o"),ManagedEntry=Program.ManagedEntryAt.ToString("o"),
          PreferencesLoaded=preferencesLoadedAt.ToString("o"),FirstSurface=firstSurfaceAt==default(DateTimeOffset)?null:firstSurfaceAt.ToString("o")
        })+Environment.NewLine);
      } catch(Exception error){Core.Log(error);}
    }
    void CapturePage(string folder,string name) {
      Application.DoEvents();
      using(var bitmap=new Bitmap(Width,Height)){
        if(FormBorderStyle==FormBorderStyle.None && GetForegroundWindow()==Handle &&
          Screen.AllScreens.Any(s=>s.Bounds.Contains(Bounds))) {
          Refresh(); Application.DoEvents();
          using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(Bounds.Location,Point.Empty,Size);
        } else {
          Control visibleSurface=startupSurface??(Control)overlayCanvas??this;
          visibleSurface.DrawToBitmap(bitmap,new Rectangle(Point.Empty,Size));
        }
        bitmap.Save(Path.Combine(folder,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
      }
    }
    internal void Test(string path) {
      var results = new List<string>();
      string pictures=Path.Combine(Path.GetDirectoryName(path),"phase2-screens"); Directory.CreateDirectory(pictures);
      Show();
      Application.DoEvents();
      if (!fullscreen || FormBorderStyle != FormBorderStyle.None || TopMost || Bounds != Screen.FromControl(this).Bounds)
        throw new InvalidOperationException("Initial borderless sign-in presentation");
      results.Add("PASS initial sign-in presentation is borderless, fills monitor, and allows other windows above it");
      if(!String.IsNullOrEmpty(cpuSample)&&cpuSample=="Sampling…")cpuSample=cpu.Sample();
      var waitRefresh=Stopwatch.StartNew();
      while(busy&&waitRefresh.ElapsedMilliseconds<5000){Application.DoEvents();Thread.Sleep(20);}
      foreach (Button item in nav.Controls) {
        item.PerformClick(); Application.DoEvents();
        if (current != (string)item.Tag || body.Controls.Count == 0)
          throw new InvalidOperationException("Navigation: " + item.Text + " / " + message.Text);
        results.Add("PASS navigation to " + current);
        if(current=="Projects"||current=="Sound Library") {
          var settle=Stopwatch.StartNew();while(settle.ElapsedMilliseconds<250){Application.DoEvents();Thread.Sleep(15);}
        }
        CapturePage(pictures,current);
      }
      Navigate("Audio");
      var controls=Descendants(body).ToArray();
      if(!controls.OfType<ConsolePicker>().Any(x=>x.AccessibleName=="Audio and MIDI profile")||
          !controls.OfType<Button>().Any(b=>b.Text=="MIDI panic"))
        throw new InvalidOperationException("Audio and MIDI controls missing");
      var sample=new Preferences { SelectedAudioMidi="Fixture audio",
        AudioMidi=new List<AudioMidiProfile>{new AudioMidiProfile{Name="Fixture audio",Driver="WASAPI Shared",Buffer="256",Channel=7,Favorite=true}} };
      var parsed=Core.Json.Deserialize<Preferences>(Core.Json.Serialize(sample));
      if(parsed.AudioMidi.Single().Buffer!="256"||parsed.AudioMidi.Single().Channel!=7||!parsed.AudioMidi.Single().Favorite)
        throw new InvalidOperationException("Audio and MIDI profile round trip");
      results.Add("PASS Audio and MIDI controls and preference serialization. No physical ports were exercised.");
      Navigate("Install Center");
      var catalog=SoftwareCatalog.Read();
      if(catalog.Length<100||catalog.Select(x=>x.Id).Distinct().Count()!=catalog.Length)
        throw new InvalidOperationException("Catalog load or duplicate IDs");
      var category=Descendants(body).OfType<ComboBox>().First(x=>x.AccessibleName=="Catalog category");
      category.SelectedItem="Synthesizers";
      var searchBox=Descendants(body).OfType<TextBox>().First();
      searchBox.Text="Dexed";
      Application.DoEvents();
      var catalogMatches=Descendants(body).OfType<ListBox>().SelectMany(l=>l.Items.Cast<object>()).OfType<Entry>().ToArray();
      if(catalogMatches.Length!=1||catalogMatches[0].Path!="dexed")throw new InvalidOperationException("Catalog filter and search");
      results.Add("PASS catalog IDs, touchscreen category selector and Dexed search");
      Guid original = Core.ActiveProfile();
      Navigate("Performance");
      try {
        for (int i = 0; i < Core.ProfileNames.Length; i++) {
          var button = Descendants(body).OfType<Button>().Single(b => b.Text == Core.ProfileNames[i]);
          button.PerformClick();
          if (Core.ActiveProfile() != new Guid(Core.ProfileIds[i])) throw new InvalidOperationException("Profile button " + Core.ProfileNames[i]);
        }
        results.Add("PASS all four launcher profile controls");
      } finally {
        if (original != Guid.Empty && Core.ActiveProfile() != original)
          Core.Tool("powercfg.exe", "/setactive " + original.ToString());
      }
      if (Core.ActiveProfile() != original) throw new InvalidOperationException("Profile restoration");
      results.Add("PASS prior power plan restored");
      if (fullscreen) ToggleWindow();
      ToggleWindow();
      if (FormBorderStyle != FormBorderStyle.None || Bounds != Screen.FromControl(this).Bounds) throw new InvalidOperationException("Fullscreen bounds");
      Navigate("Home"); ToggleWindow();
      if (FormBorderStyle != FormBorderStyle.Sizable) throw new InvalidOperationException("Troubleshooting windowed mode");
      results.Add("PASS fullscreen and return");
      power=Core.Profile(); Navigate("Home");
      Application.DoEvents();
      if (!fullscreen) ToggleWindow();
      Application.DoEvents();
      if (nav.Controls.OfType<Button>().Any(button => button.Height < Px(52)||button.Width < Px(52))) throw new InvalidOperationException("Touch target size");
      results.Add("PASS navigation targets retain stable DPI-scaled height after fullscreen transitions");
      using (var bitmap = new Bitmap(Width, Height)) {
        DrawToBitmap(bitmap, new Rectangle(Point.Empty, Size));
        bitmap.Save(Path.ChangeExtension(path, ".png"));
      }
      ShowOverlay(false); Application.DoEvents();
      if(overlay==null||!Descendants(overlay).OfType<Button>().Any(b=>b.Text=="Volume +5%"))throw new InvalidOperationException("Quick settings");
      CapturePage(pictures,"Quick settings");
      float? volume=Audio.EndpointVolume();
      if(volume.HasValue) {
        float? readback=Audio.EndpointVolume(volume.Value);
        if(!readback.HasValue||Math.Abs(readback.Value-volume.Value)>0.02f)throw new InvalidOperationException("Endpoint volume readback");
        results.Add("PASS Windows endpoint volume readback using existing volume");
      } else results.Add("UNVERIFIED Windows output volume unavailable");
      ShowOverlay(true);Application.DoEvents();CapturePage(pictures,"Power menu");CloseOverlay();
      ShowStartupSurface();Application.DoEvents();CapturePage(pictures,"Startup");CompleteStartup();
      nav.Controls.OfType<Button>().First(b=>(string)b.Tag=="Studio").Focus();Application.DoEvents();CapturePage(pictures,"Navigation focus");
      SetFullscreen(false,Screen.FromControl(this));Size=new Size(680,710);Application.DoEvents();
      CapturePage(pictures,"Compact window");
      SetFullscreen(true,Screen.PrimaryScreen);
      var external=Screen.AllScreens.FirstOrDefault(s=>!s.Primary);
      if(external!=null) {
        SetFullscreen(false,Screen.FromControl(this));
        Location=external.WorkingArea.Location; Application.DoEvents();
        SetFullscreen(true,external);Application.DoEvents();
        if(Bounds!=external.Bounds)throw new InvalidOperationException("External display bounds");
        CapturePage(pictures,"External display");
        SetFullscreen(true,Screen.PrimaryScreen);
        results.Add("PASS external display fullscreen bounds (already connected Windows display)");
      } else results.Add("UNVERIFIED external display not enumerated");
      string fixture = Path.Combine(Path.GetDirectoryName(path), "SonusAppFixture.exe");
      if (File.Exists(fixture)) {
        OpenApplication(fixture);
        Process launched = null;
        try {
          var wait = Stopwatch.StartNew();
          while (wait.ElapsedMilliseconds < 4000) {
            Application.DoEvents();
            var matches = Process.GetProcessesByName("SonusAppFixture");
            if (matches.Length == 1 && matches[0].MainWindowHandle != IntPtr.Zero) { launched = matches[0]; break; }
            foreach (var item in matches) item.Dispose();
            Thread.Sleep(50);
          }
          if (launched == null) throw new InvalidOperationException("Noncommercial application window failed to open");
          OpenApplication(fixture);
          Application.DoEvents();
          if (Process.GetProcessesByName("SonusAppFixture").Length != 1) throw new InvalidOperationException("Application switch spawned a duplicate");
          if (!launched.CloseMainWindow() || !launched.WaitForExit(4000)) throw new InvalidOperationException("Noncommercial application did not close");
          Application.DoEvents();
          if (!Visible || TopMost) throw new InvalidOperationException("Launcher did not remain available after app close");
          results.Add("PASS noncommercial application window opened, switch reused the running app, and Session Deck remained available after its exit");
        } finally {
          if (launched != null) {
            if (!launched.HasExited) launched.CloseMainWindow();
            launched.Dispose();
          }
        }
      }
      results.AddRange(TestDesktopReturn());
      File.WriteAllLines(path, results);
    }
    internal string[] TestDesktopReturn() {
      Navigate("Home");
      var results = new List<string>();
      for (int i = 0; i < 3; i++) {
        bool windowRestore = i % 2 == 0;
        string trigger = windowRestore ? "window restore" : "activation message";
        SetFullscreen(false, Screen.FromControl(this));
        desktop.PerformClick();
        Application.DoEvents();
        if (WindowState != FormWindowState.Minimized || IsDisposed)
          throw new InvalidOperationException("Desktop entry failed before " + trigger + " (trial " + (i + 1) +
            ", state " + WindowState + ", disposed " + IsDisposed + ")");
        var elapsed = Stopwatch.StartNew();
        if (windowRestore) WindowState = FormWindowState.Normal;
        else if (!Program.PostMessage(Handle, Program.ReturnMessage, IntPtr.Zero, IntPtr.Zero))
          throw new InvalidOperationException("Desktop fixture could not post the activation message (trial " + (i + 1) + ")");
        Application.DoEvents();
        Rectangle display = Screen.FromControl(this).Bounds;
        if (WindowState != FormWindowState.Normal || !fullscreen || Bounds != display || current != "Home")
          throw new InvalidOperationException("Desktop return by " + trigger + " failed (trial " + (i + 1) +
            ", " + elapsed.ElapsedMilliseconds + " ms, state " + WindowState + ", desktop mode " + desktopMode +
            ", fullscreen " + fullscreen + ", bounds " + Bounds + ", display " + display + ", page " + current + ")");
        results.Add("PASS desktop return by " + trigger + " in " +
          elapsed.ElapsedMilliseconds + " ms (in-process, excludes user input)");
      }
      return results.ToArray();
    }
  }
}
