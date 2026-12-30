// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    sealed partial class FirmwareStrip {
      const string Felucca184="FDC33AF18A8AF69A5C4A490AFE94E116A5B486608EBB0A17ECB6E539EE3C4EBE";
      const string Engine051="4FBC833031A71E1603C97A25C1B212D53767D909F656D45133F893B58A951E5E";
      readonly TableLayoutPanel performance=new TableLayoutPanel {Dock=DockStyle.Fill,RowCount=4,ColumnCount=1};
      readonly bool supportsNative;
      bool native;
      Button mode;
      Rectangle panelBounds;

      internal static bool NativeAvailable(string firmwareHash,string engineHash) {
        return String.Equals(firmwareHash,Felucca184,StringComparison.OrdinalIgnoreCase)&&
          String.Equals(engineHash,Engine051,StringComparison.OrdinalIgnoreCase);
      }

      void BuildPerformance() {
        performance.AccessibleName="Felucca performance controls";
        performance.BackColor=Theme.Rail;
        for(int i=0;i<4;i++)performance.RowStyles.Add(new RowStyle(SizeType.Percent,i==3?34:22));
        AddRow(0,new[]{"Sound −","Sound +","Track −","Track +","Select −","Select +","Octave −","Octave +"},
          new[]{Keys.Down,Keys.Up,Keys.Oemcomma,Keys.OemPeriod,Keys.Left,Keys.Right,Keys.Z,Keys.X},false);
        AddRow(1,new[]{"Edit","Envelope","LFO","Effects","Scale","Song","Instrument Home","Save"}, 
          new[]{Keys.D5,Keys.D3,Keys.D4,Keys.D1,Keys.D2,Keys.D6,Keys.D7,Keys.D8},false);
        AddRow(2,new[]{"Arpeggiator","Sequencer","Play / stop","Firmware record"},
          new[]{Keys.D9,Keys.D0,Keys.Space,Keys.None},false);
        AddRow(3,new[]{"C","C♯","D","D♯","E","F","F♯","G","G♯","A","A♯","B","C"},
          new[]{Keys.A,Keys.W,Keys.S,Keys.E,Keys.D,Keys.F,Keys.T,Keys.G,Keys.Y,Keys.H,Keys.U,Keys.J,Keys.K},true);
      }

      void AddRow(int index,string[] titles,Keys[] keys,bool playable) {
        var row=new TableLayoutPanel {Dock=DockStyle.Fill,Margin=Padding.Empty,ColumnCount=titles.Length,RowCount=1};
        for(int i=0;i<titles.Length;i++) {
          int selected=i;
          Keys key=keys[i];
          row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/titles.Length));
          var button=(ConsoleButton)owner.MakeButton(titles[i],()=>{
            if(playable)return;
            if(key==Keys.None)Trigger(Keys.Space,110,Keys.ShiftKey);
            else Tap(key);
          });
          button.Dock=DockStyle.Fill;
          button.Margin=new Padding(2);
          button.AccessibleName=titles[selected];
          if(playable) {
            button.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left)PlayTouch(key,true);};
            button.MouseUp+=(s,e)=>PlayTouch(key,false);
            button.MouseCaptureChanged+=(s,e)=>{if(!button.Capture)PlayTouch(key,false);};
          }
          row.Controls.Add(button,i,0);
        }
        performance.Controls.Add(row,0,index);
      }

      void SwitchMode() {
        if(!supportsNative)return;
        foreach(var key in touchNotes.ToArray())PlayTouch(key,false);
        native=!native;
        if(rememberMode) {
          owner.prefs.FirmwareNativeMode=native;
          Core.Save(owner.prefs);
        }
        ApplyLayout(layout);
      }

      void ApplyLayout(Rectangle bounds) {
        if(bounds.Width<1||bounds.Height<1)return;
        int top=Math.Max(52,owner.Px(46));
        int tray=native?Math.Min(bounds.Height/3,Math.Max(176,owner.Px(190))):0;
        Bounds=new Rectangle(bounds.Left,bounds.Top,bounds.Width,top);
        panelBounds=new Rectangle(bounds.Left,bounds.Top+top,bounds.Width,bounds.Height-top-tray);
        if(target!=IntPtr.Zero)SetWindowPos(target,IntPtr.Zero,panelBounds.Left,panelBounds.Top,panelBounds.Width,panelBounds.Height,0x0034);
        trayWindow.Bounds=new Rectangle(bounds.Left,bounds.Bottom-tray,bounds.Width,Math.Max(1,tray));
        if(native&&Visible&&!trayWindow.Visible)trayWindow.Show();
        if(!native)trayWindow.Hide();
        UpdateZoom();
        mode.Text=native?"Classic Mode":"Native Mode";
        name.Text=(native?"Native  ·  ":"Classic  ·  ")+instrumentName;
      }
    }
  }
}
