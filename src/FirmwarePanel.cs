// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    FirmwareStrip firmwareStrip;

    sealed partial class FirmwareStrip : Form {
      [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetStyle(IntPtr h,int index);
      [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetStyle(IntPtr h,int index,IntPtr style);
      [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
      [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint message,IntPtr w,IntPtr l);
      [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
      [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code,uint mapType);

      readonly Launcher owner;
      readonly Process engine;
      string displayName;
      readonly Timer timer=new Timer {Interval=70};
      readonly Label name=new Label {Dock=DockStyle.Fill,ForeColor=Ink,Font=Theme.Body,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
      IntPtr target;
      Rectangle layout;
      int held, axis;
      bool closing, recording;
      readonly System.Collections.Generic.HashSet<Keys> touchNotes=new System.Collections.Generic.HashSet<Keys>();
      readonly string instrumentName;
      readonly bool rememberMode;
      readonly Form trayWindow=new InstrumentOverlay();
      readonly System.Collections.Generic.HashSet<Keys> sounding=new System.Collections.Generic.HashSet<Keys>();
      sealed class InstrumentOverlay : Form {
        internal InstrumentOverlay(){
          FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true;
          AutoScaleMode=AutoScaleMode.None; StartPosition=FormStartPosition.Manual; BackColor=Theme.Rail;
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
      }

      internal FirmwareStrip(Launcher owner,Process engine,string package,string hash,bool rememberMode) {
        this.owner=owner; this.engine=engine; displayName=Screen.FromControl(owner).DeviceName;
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; StartPosition=FormStartPosition.Manual;
        BackColor=Theme.Rail; TopMost=true; AutoScaleMode=AutoScaleMode.None;
        AccessibleName="Session Deck FM-1 instrument controls";
        instrumentName=Firmware.DisplayName(package);
        this.rememberMode=rememberMode;
        string engineHash=Firmware.Hash(Firmware.Live);
        calibrated=String.Equals(engineHash,Engine051,StringComparison.OrdinalIgnoreCase);
        supportsNative=NativeAvailable(hash,engineHash);
        native=supportsNative&&rememberMode&&owner.prefs.FirmwareNativeMode;
        if(supportsNative){BuildPerformance();trayWindow.Controls.Add(performance);}
        name.Text=instrumentName;
        var row=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=10,RowCount=1,Padding=new Padding(10,3,10,3) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<9;i++)row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,0));
        Add(row,"Volume −",()=>owner.VolumeStep(-5),1);
        Add(row,"Volume +",()=>owner.VolumeStep(5),2);
        Add(row,"Record",()=>Tap(Keys.F3),3);
        Add(row,"Play / stop",()=>Tap(Keys.Space),4);
        Add(row,"Home",ReturnHome,5);
        ((ConsoleButton)row.GetControlFromPosition(5,0)).Mark="SessionDeck";
        mode=(Button)owner.MakeButton(supportsNative?"Native Mode":"Classic Mode",SwitchMode);
        mode.Enabled=supportsNative;
        mode.Dock=DockStyle.Fill;
        row.Controls.Add(mode,6,0);
        zoomButton=(Button)owner.MakeButton("LCD zoom",ToggleZoom);
        zoomButton.Enabled=calibrated;zoomButton.Dock=DockStyle.Fill;row.Controls.Add(zoomButton,7,0);
        Add(row,"Display",MoveDisplay,8);
        var keyboard=(ConsoleButton)owner.MakeButton("Keyboard",()=>owner.keyboard.Toggle(target));
        keyboard.GlyphKey="Keyboard";keyboard.Dock=DockStyle.Fill;
        var options=new SessionMenu();
        options.Items.Add("Windows On-Screen Keyboard",null,(s,e)=>owner.Safe(TouchKeyboard.OpenAccessibility));
        keyboard.ContextMenuStrip=options;keyboard.Disposed+=(s,e)=>options.Dispose();
        row.Controls.Add(keyboard,9,0);
        row.Controls.Add(name,0,0);Controls.Add(row);
        Resize+=(s,e)=>{
          int width=Math.Max(1,Math.Min(126,(ClientSize.Width-92)/10));
          for(int i=1;i<10;i++){
            row.ColumnStyles[i].SizeType=SizeType.Absolute;row.ColumnStyles[i].Width=i==9?52:width;
          }
        };
        timer.Tick+=(s,e)=>UpdatePanel();
      }
      protected override bool ShowWithoutActivation { get { return true; } }
      protected override CreateParams CreateParams {
        get {var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}
      }
      void Add(TableLayoutPanel row,string title,Action action,int column) {
        var button=(ConsoleButton)owner.MakeButton(title,action);button.Dock=DockStyle.Fill;row.Controls.Add(button,column,0);
      }
      internal void StartMonitoring() {timer.Start();}
      internal void UpdateRecording(bool active) {
        if(IsDisposed)return;
        recording=active;
        var row=(TableLayoutPanel)Controls[0];
        row.GetControlFromPosition(3,0).Text=active?"Stop WAV":"Record";
      }
      void UpdatePanel() {
        if(closing||engine.HasExited){if(Visible)Hide();trayWindow.Hide();HideZoom();return;}
        engine.Refresh();
        IntPtr window=engine.MainWindowHandle;
        if(window==IntPtr.Zero||!IsWindow(window))return;
        Rectangle bounds;
        if(!Screen.AllScreens.Any(s=>s.DeviceName==displayName))bounds=Screen.PrimaryScreen.Bounds;
        else bounds=Screen.AllScreens.First(s=>s.DeviceName==displayName).Bounds;
        if(target!=window||layout!=bounds) {
          target=window;layout=bounds;
          long style=GetStyle(target,-16).ToInt64();
          SetStyle(target,-16,new IntPtr(style&~0x00c40000L));
          ApplyLayout(bounds);
        }
        var foreground=GetForegroundWindow();
        if(foreground==target||(IsHandleCreated&&foreground==Handle)||
          (trayWindow.IsHandleCreated&&foreground==trayWindow.Handle)||
          (zoomWindow.IsHandleCreated&&foreground==zoomWindow.Handle)) {
          if(!Visible){Show();UpdateZoom();} if(native&&!trayWindow.Visible)trayWindow.Show();
          PollController();
        } else {
          foreach(var key in touchNotes.ToArray())PlayTouch(key,false); held=0;axis=0;
          if(Visible)Hide(); trayWindow.Hide(); HideZoom();
        }
      }
      [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRect actual);
      void MoveDisplay(){
        var screens=Screen.AllScreens;
        if(screens.Length<2)return;
        int index=Array.FindIndex(screens,screen=>screen.DeviceName==displayName);
        displayName=screens[(index+1)%screens.Length].DeviceName;
        UpdatePanel();
      }
      internal bool? TestConnectedDisplay(){
        if(Screen.AllScreens.Length<2)return null;
        string before=displayName;
        Rectangle origin=layout;
        try{
          MoveDisplay();
          NativeRect actual;
          return layout!=origin&&GetWindowRect(target,out actual)&&actual.Left==panelBounds.Left&&
            actual.Top==panelBounds.Top&&actual.Right==panelBounds.Right&&actual.Bottom==panelBounds.Bottom;
        }finally{displayName=before;UpdatePanel();}
      }
      internal bool NativeSupported {get{return supportsNative;}}
      internal bool NativeActive {get{return native;}}
      internal Rectangle InstrumentBounds {get{return panelBounds;}}
      internal Rectangle DisplayBounds {get{return layout;}}
      internal int TrayHeight {get{return native?trayWindow.Height:0;}}
      void PlayTouch(Keys key,bool down){
        if(down?!touchNotes.Add(key):!touchNotes.Remove(key))return;
        SendKey(key,down);
      }
      internal bool Recording {get{return recording;}}
      internal void FocusEngine(){if(target!=IntPtr.Zero)SetForegroundWindow(target);}
      internal bool ZoomVisible {get{return zoomHandle!=IntPtr.Zero;}}
      internal string ZoomDiagnostic {get{return zoomDiagnostic;}}
      internal void TestNativeMode(){SwitchMode();}
      internal void TestZoom(){zoom=!zoom;UpdateZoom(false);}
      internal bool EngineReady {get{return target!=IntPtr.Zero&&IsWindow(target);}}
      void Tap(Keys key) {Trigger(key,45);}
      internal async void Trigger(Keys key,int heldMs,Keys modifier=Keys.None) {
        if(modifier!=Keys.None)SendKey(modifier,true);
        SendKey(key,true);
        await Task.Delay(heldMs);
        SendKey(key,false);
        if(modifier!=Keys.None)SendKey(modifier,false);
      }
      void SendKey(Keys key,bool down) {
        IntPtr window=target;
        if(window==IntPtr.Zero||!IsWindow(window))return;
        uint pid;
        GetWindowThreadProcessId(window,out pid);
        if(pid!=engine.Id)return;
        if(down?!sounding.Add(key):!sounding.Remove(key))return;
        int scan=(int)MapVirtualKey((uint)key,4);
        int flags=1|((scan&255)<<16)|((scan&0xff00)!=0?0x1000000:0);
        PostMessage(window,down?0x0100u:0x0101u,new IntPtr((int)key),
          new IntPtr(down?flags:unchecked((int)0xc0000000)|flags));
      }
      void PollController() {
        Gamepad input=new Gamepad();bool found=false;
        for(uint i=0;i<4;i++)if(XInputGetState(i,out input)==0){found=true;break;}
        if(!found){held=0;axis=0;return;}
        int next=input.X<-16000?-1:input.X>16000?1:input.Y<-16000?-2:input.Y>16000?2:0;
        if(next!=0&&next!=axis)Tap(next==-1?Keys.Left:next==1?Keys.Right:next==-2?Keys.Down:Keys.Up);
        axis=next;
        int press=input.Buttons&~held;held=input.Buttons;
        if((press&4)!=0)Tap(Keys.Left);
        if((press&8)!=0)Tap(Keys.Right);
        if((press&1)!=0)Tap(Keys.Up);
        if((press&2)!=0)Tap(Keys.Down);
        if((press&0x1000)!=0)Tap(Keys.Space);
        if((press&0x4000)!=0)Tap(Keys.F3);
        if((press&0x0100)!=0)Tap(Keys.Z);
        if((press&0x0200)!=0)Tap(Keys.X);
        if((press&0x2000)!=0)ReturnHome();
      }
      internal void ReturnHome() {
        if(closing)return;
        if(engine.CloseMainWindow()) {
          closing=true;
          owner.firmwareReturnHome=true;
          Hide();
        }
      }
      protected override void Dispose(bool disposing) {
        if(disposing){timer.Dispose();trayWindow.Dispose();HideZoom();zoomWindow.Dispose();}
        base.Dispose(disposing);
      }
    }


    internal void TestVirtual(string report) {
      string root=Path.Combine(Path.GetDirectoryName(report),"live-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(root);
      var measurements=new System.Collections.Generic.List<object>();
      foreach(string path in Firmware.Packages(false)) {
        string folder=Path.Combine(root,Path.GetFileNameWithoutExtension(path));
        Directory.CreateDirectory(folder);
        Navigate("Firmware");
        try {
          var start=Stopwatch.StartNew();
          StartFirmware(path,"none",folder);
          WaitForPortable(()=>firmwareStrip!=null&&firmwareStrip.EngineReady,9000,"Native instrument");
          int launchMs=(int)start.ElapsedMilliseconds;
          var process=firmwareProcess;
          firmwareStrip.FocusEngine();
          PauseVirtual(1900);
          process.Refresh();
          string initialTitle=process.MainWindowTitle;
          bool canUseNative=firmwareStrip.NativeSupported;
          bool? external=canUseNative?firmwareStrip.TestConnectedDisplay():null;
          var screen=firmwareStrip.DisplayBounds;
          var classic=firmwareStrip.InstrumentBounds;
          if(screen.Width!=classic.Width||screen.Bottom!=classic.Bottom||classic.Y<=screen.Y||firmwareStrip.NativeActive)
            throw new InvalidOperationException("Classic fullscreen layout");
          firmwareStrip.TestZoom();
          bool zoomVisible=firmwareStrip.ZoomVisible;
          string zoomDiagnostic=firmwareStrip.ZoomDiagnostic;
          firmwareStrip.TestZoom();
          firmwareStrip.TestNativeMode();
          var instrument=firmwareStrip.InstrumentBounds;
          if(firmwareStrip.NativeActive!=canUseNative||instrument.Bottom+firmwareStrip.TrayHeight!=screen.Bottom)
            throw new InvalidOperationException("Native or Classic fallback layout");
          var cpu=process.TotalProcessorTime;
          TimeSpan wall=start.Elapsed;
          firmwareStrip.Trigger(Keys.F3,60);
          PauseVirtual(350);
          firmwareStrip.Trigger(Keys.A,700);
          PauseVirtual(850);
          firmwareStrip.Trigger(Keys.Space,60);
          PauseVirtual(350);
          process.Refresh();
          string status=process.MainWindowTitle;
          double cpuPercent=(process.TotalProcessorTime-cpu).TotalMilliseconds/(start.Elapsed-wall).TotalMilliseconds/Environment.ProcessorCount*100;
          long memory=process.WorkingSet64;
          firmwareStrip.TestNativeMode();
          if(firmwareStrip.NativeActive||firmwareProcess.Id!=process.Id||firmwareStrip.InstrumentBounds!=classic)
            throw new InvalidOperationException("Mode switch did not retain the engine session");
          firmwareStrip.ReturnHome();
          WaitForPortable(()=>firmwareProcess==null,9000,"Graceful HOME return");
          if(current!="Home")throw new InvalidOperationException("Session Deck Home did not return");
          var bytes=Directory.GetFiles(Path.Combine(folder,"Music","fm1-emu"),"*.wav")
            .Select(File.ReadAllBytes).Single();
          int peak=0;
          for(int i=44;i+1<bytes.Length;i+=2)peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(bytes,i)));
          var dataLength=BitConverter.ToUInt32(bytes,40);
          if(bytes.Length<=44||dataLength!=bytes.Length-44||peak==0)throw new InvalidOperationException("WAV has missing or silent PCM");
          string flash=Path.Combine(folder,Firmware.Hash(path)+".bin");
          if(new FileInfo(flash).Length!=1048576)throw new InvalidOperationException("Expected one MiB of independent flash state");
          string snapshot=Path.Combine(folder,"saved.fm1state");
          File.Copy(flash,snapshot);
          string expected=Firmware.Hash(snapshot);
          ApplyFlashSnapshot(snapshot,flash);
          if(Firmware.Hash(flash)!=expected||!File.Exists(flash+".previous"))throw new InvalidOperationException("State snapshot restore");
          measurements.Add(new {Firmware=Path.GetFileName(path),LaunchMs=launchMs,SnapshotRoundTrip=true,
            InitialTitle=initialTitle,RenderStatus=status,FullscreenWidth=screen.Width,FullscreenHeight=screen.Height,ConnectedDisplayMove=external,Classic=true,Native=canUseNative,LcdZoom=zoomVisible,LcdZoomMethod=zoomDiagnostic,SameEngineAfterModeSwitch=true,CpuPercent=Math.Round(cpuPercent,2),
            WorkingSetMiB=Math.Round(memory/1048576d,2),RecordedFrames=dataLength/4,Peak=peak,HomeReturn=true});
        } catch(Exception error) {
          measurements.Add(new {Firmware=Path.GetFileName(path),Error=error.Message});
        } finally {
          if(firmwareProcess!=null&&!firmwareProcess.HasExited) {
            firmwareProcess.CloseMainWindow();WaitForPortable(()=>firmwareProcess==null,9000,"Engine cleanup");
          }
        }
      }
      File.WriteAllText(report,Core.Json.Serialize(measurements));
    }
    static void PauseVirtual(int milliseconds) {
      var clock=Stopwatch.StartNew();
      while(clock.ElapsedMilliseconds<milliseconds) {Application.DoEvents();System.Threading.Thread.Sleep(15);}
    }

    bool firmwareReturnHome;
    static readonly string FirmwareRecordings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Music","fm1-emu");

    static void ApplyFlashSnapshot(string source,string state) {
      string staging=Path.Combine(Path.GetDirectoryName(state),Guid.NewGuid().ToString("N")+".tmp");
      try {
        File.Copy(source,staging);
        if(File.Exists(state))File.Replace(staging,state,state+".previous");
        else File.Move(staging,state);
      } finally {File.Delete(staging);}
    }
    void FirmwareSnapshot(string path,bool restore) {
      if(path==null)return;
      using(var other=FindApp(Firmware.Live)){
        if(other!=null||switchingFirmware||firmwareProcess!=null) {
          message.Text="Close the FM-1 instrument to manage its saved state.";return;
        }
      }
      string hash=Firmware.Hash(path);
      string state=Path.Combine(Firmware.States,hash+".bin");
      string snapshots=Path.Combine(Firmware.States,"Snapshots",hash);
      Directory.CreateDirectory(snapshots);
      if(restore) {
        using(var picker=new OpenFileDialog {Title="Recall virtual FM-1 snapshot",InitialDirectory=snapshots,
          Filter="FM-1 snapshot (*.fm1state)|*.fm1state",CheckFileExists=true}) {
          if(picker.ShowDialog(this)!=DialogResult.OK)return;
          string full=Path.GetFullPath(picker.FileName);
          if(!String.Equals(Path.GetDirectoryName(full),snapshots,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Select a snapshot saved for this firmware version.");
          if(new FileInfo(full).Length!=1048576)throw new IOException("The snapshot has an invalid flash size.");
          if(!Confirm("Recall this snapshot? Session Deck keeps the previous state as a backup."))return;
          ApplyFlashSnapshot(full,state);
        }
        message.Text="Snapshot recalled. Play this firmware to use it.";
      } else {
        if(!File.Exists(state)){message.Text="Play and close this firmware to create a saved state first.";return;}
        string label=Ask("Save virtual FM-1 snapshot","Snapshot name",DateTime.Now.ToString("yyyy-MM-dd HHmm"));
        if(String.IsNullOrWhiteSpace(label))return;
        if(label.IndexOfAny(Path.GetInvalidFileNameChars())>=0||label.EndsWith(".")||label.Length>60)
          throw new ArgumentException("Use a Windows filename up to 60 characters.");
        File.Copy(state,Path.Combine(snapshots,label+".fm1state"));
        message.Text="Snapshot saved for "+Firmware.DisplayName(path)+".";
      }
    }
  }
}
