// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Linq;

namespace Sonus {
  internal static class Theme {
    // Existing controls reference Cyan, Blue and Violet by name. Their values
    // provide the darker accents in the amber palette.
    internal static readonly Color Amber=Color.FromArgb(237,96,0);
    internal static readonly Color Canvas=Color.FromArgb(241,237,231), Rail=Color.FromArgb(231,224,215),
      Surface=Color.FromArgb(255,252,248), Hover=Color.FromArgb(255,222,188), Stroke=Color.FromArgb(195,177,158),
      Ink=Color.FromArgb(40,37,34), Muted=Color.FromArgb(91,80,70), Cyan=Color.FromArgb(155,59,0),
      Blue=Color.FromArgb(171,75,0), Violet=Color.FromArgb(112,65,33);
    internal static readonly Font Small=new Font("Segoe UI",9), Body=new Font("Segoe UI",10.5f),
      Medium=new Font("Segoe UI Semibold",12), Heading=new Font("Segoe UI Semibold",24),
      Hero=new Font("Segoe UI Semibold",32), Mono=new Font("Cascadia Mono",9);
    internal static GraphicsPath Shape(Rectangle r,int radius) {
      int d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
      var p=new GraphicsPath();
      if(d<2){ if(r.Width>0&&r.Height>0)p.AddRectangle(r); return p; }
      p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90);
      p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90);
      p.CloseFigure(); return p;
    }
    internal static void Text(Graphics g,string text,Font font,Color color, Rectangle box,bool center=false) {
      if(box.Width<=0||box.Height<=0)return;
      TextRenderer.DrawText(g,text??"",font,box,color,TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|
        TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }
    internal static bool AppArt(Graphics g,string mark,Rectangle box,Color color) {
      if(mark!="AL"&&mark!="RE"&&mark!="FL"&&mark!="SP"&&mark!="OM"&&mark!="KS"&&mark!="TR"&&mark!="RM")return false;
      var state=g.Save();g.TranslateTransform(box.X,box.Y);g.ScaleTransform(box.Width/32f,box.Height/32f);
      using(var outline=new Pen(color,1.5f))
      using(var fill=new SolidBrush(Color.FromArgb(148,color))) {
        if(mark=="AL") {
          for(int row=0;row<3;row++){
            int y=6+row*8;g.DrawLine(outline,3,y+3,29,y+3);g.FillRectangle(fill,5+row*5,y,13-row*2,6);
          }
        } else if(mark=="RE") {
          g.DrawRectangle(outline,4,4,24,24);g.DrawLine(outline,5,12,27,12);g.DrawLine(outline,5,20,27,20);
          for(int i=0;i<3;i++){g.FillEllipse(fill,8,7+i*8,3,3);g.DrawLine(outline,16,8+i*8,22,8+i*8);}
        } else if(mark=="FL"||mark=="RM") {
          for(int i=0;i<12;i++) {
            int x=4+(i%4)*7,y=6+(i/4)*7;
            if(i%3==0||i==7)g.FillRectangle(fill,x,y,4,4);else g.DrawRectangle(outline,x,y,4,4);
          }
        } else {
          g.DrawRectangle(outline,3,14,26,12);
          for(int i=1;i<5;i++)g.DrawLine(outline,3+i*5,14,3+i*5,26);
          g.DrawLines(outline,new[]{new Point(3,9),new Point(8,9),new Point(12,4),new Point(16,11),new Point(21,7),new Point(28,7)});
        }
      }
      g.Restore(state);return true;
    }
    internal static void Glyph(Graphics g,string key,Rectangle box,Color color) {
      GraphicsState state=g.Save(); g.TranslateTransform(box.X,box.Y); g.ScaleTransform(box.Width/24f,box.Height/24f);
      g.SmoothingMode=SmoothingMode.AntiAlias;
      using(var p=new Pen(color,1.55f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}) {
        switch(key) {
          case "Home": g.DrawLines(p,new[]{new Point(3,11),new Point(12,3),new Point(21,11)}); g.DrawLines(p,new[]{new Point(5,10),new Point(5,20),new Point(19,20),new Point(19,10)}); break;
          case "Studio": for(int i=0;i<3;i++){int x=5+7*i,y=7+(i%2)*8;g.DrawLine(p,x,3,x,21);g.FillEllipse(Brushes.FloralWhite,x-3,y-2,6,5);g.DrawRectangle(p,x-3,y-2,6,5);}break;
          case "Instruments": g.DrawRectangle(p,3,5,18,14);g.DrawLine(p,9,19,9,9);g.DrawLine(p,15,19,15,9);g.DrawLine(p,12,5,12,12);break;
          case "Projects": g.DrawPolygon(p,new[]{new Point(3,5),new Point(9,5),new Point(12,8),new Point(21,8),new Point(21,19),new Point(3,19)});break;
          case "Firmware":g.DrawRectangle(p,3,5,18,14);g.DrawLine(p,8,9,8,15);g.DrawLine(p,12,9,12,15);g.DrawLine(p,16,9,16,15);break;
          case "Sound Library": g.DrawLines(p,new[]{new Point(2,12),new Point(5,12),new Point(8,6),new Point(11,19),new Point(15,4),new Point(18,15),new Point(22,12)});break;
          case "Audio": g.DrawPolygon(p,new[]{new Point(4,9),new Point(8,9),new Point(13,5),new Point(13,19),new Point(8,15),new Point(4,15)});g.DrawArc(p,10,5,11,14,-70,140);break;
          case "Performance": g.DrawLines(p,new[]{new Point(3,18),new Point(7,13),new Point(11,15),new Point(16,6),new Point(21,8)});g.DrawLine(p,3,21,21,21);break;
          case "Settings": g.DrawEllipse(p,8,8,8,8); for(int i=0;i<8;i++){double a=i*Math.PI/4;g.DrawLine(p,12+(float)Math.Cos(a)*7,12+(float)Math.Sin(a)*7,12+(float)Math.Cos(a)*10,12+(float)Math.Sin(a)*10);}break;
          case "Install Center": g.DrawLines(p,new[]{new Point(12,3),new Point(12,15),new Point(8,11)});g.DrawLine(p,12,15,16,11);g.DrawLines(p,new[]{new Point(4,16),new Point(4,21),new Point(20,21),new Point(20,16)});break;
          case "Desktop":g.DrawRectangle(p,3,4,18,12);g.DrawLine(p,12,16,12,21);g.DrawLine(p,7,21,17,21);break;
          case "Workspace":g.DrawRectangle(p,3,5,18,14);g.DrawLine(p,12,5,12,19);break;
          case "Keyboard":
            g.DrawRectangle(p,2,5,20,14);
            for(int x=6;x<=18;x+=4){g.DrawLine(p,x,9,x+1,9);g.DrawLine(p,x,12,x+1,12);}
            g.DrawLine(p,7,16,17,16);break;
          case "Battery":g.DrawRectangle(p,2,7,17,10);g.DrawLine(p,21,10,21,14);g.DrawLine(p,6,12,14,12);break;
          case "Network":g.DrawArc(p,2,5,20,18,220,100);g.DrawArc(p,6,9,12,11,219,102);g.DrawArc(p,10,13,4,4,222,96);g.FillEllipse(Brushes.Black,11,18,2,2);break;
          case "Power":g.DrawArc(p,4,4,16,16,-52,284);g.DrawLine(p,12,2,12,10);break;
          default:g.DrawLine(p,6,12,18,12);g.DrawLines(p,new[]{new Point(13,7),new Point(18,12),new Point(13,17)});break;
        }
      }
      g.Restore(state);
    }
  }
  internal sealed class ConsoleButton : Button {
    internal string GlyphKey, Detail, Mark;
    internal Color Accent=Theme.Cyan;
    internal bool Selected, Tile, Primary;
    // Narrow Lab rails still have room for the full label at the normal font.
    internal bool LabNavigation;
    internal int TextInset {get{return LabNavigation && Width<110?1:8;}}
    bool hover, pressed, touchDown, touchMoved, held;
    Point touchOrigin, touchPrevious;
    TouchFlow touchFlow;
    readonly Timer hold = new Timer { Interval = 550 };
    internal bool SelectBeforeTouchActivation;
    static ConsoleButton touchSelection;
    internal ConsoleButton() {
      SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
      FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; UseVisualStyleBackColor=false; Cursor=Cursors.Hand;
      hold.Tick+=(s,e)=>{
        hold.Stop();
        if(!touchDown||touchMoved||ContextMenuStrip==null)return;
        held=true;ContextMenuStrip.Show(this,new Point(0,Height));
      };
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetMessageExtraInfo();
    internal bool CarouselHandlesTouch;
    internal Action ContactDown,ContactUp;
    internal Action<int,bool> PadContact;
    readonly System.Collections.Generic.HashSet<int> fingers=new System.Collections.Generic.HashSet<int>();
    internal void PadEvent(int id,bool down){
      if(down?fingers.Add(id):fingers.Remove(id))PadContact?.Invoke(id,down);
    }
    // A note is a gate, not a click. Use one down/up pair per key even
    // when two fingers hold it. Keep the engine focused on first contact.
    bool firmwareNote;
    internal void BindFirmwareNote(Action<bool> play) {
      firmwareNote=true;
      PadContact=(id,down)=>{
        if(fingers.Count!=(down?1:0))return;
        pressed=down;Invalidate();play(down);
      };
      VisibleChanged+=(s,e)=>{if(!Visible)CancelContacts();};
    }
    void CancelContacts(){
      foreach(int id in fingers.ToArray())PadEvent(id,false);
    }
    internal static void CheckFirmwareNotes(){
      using(var a=new ConsoleButton())
      using(var b=new ConsoleButton()){
        string log="";
        a.BindFirmwareNote(down=>log+=down?"A":"a");
        b.BindFirmwareNote(down=>log+=down?"B":"b");
        void Send(ConsoleButton button,int msg,int id=0){
          var m=Message.Create(IntPtr.Zero,msg,new IntPtr(id),IntPtr.Zero);
          button.WndProc(ref m);
        }
        Send(a,0x246,1);
        if(log!="A")throw new InvalidOperationException("First contact did not start the note.");
        // Hold across several input frames. Movement must not retrigger or release.
        for(int i=0;i<8;i++){
          System.Threading.Thread.Sleep(25);Send(a,0x245,1);
          if(log!="A")throw new InvalidOperationException("Sustained note interrupted.");
        }
        Send(a,0x246,1);Send(a,0x246,2);Send(b,0x246,3);
        Send(a,0x247,1);Send(b,0x24c,3);Send(a,0x247,2);
        Send(a,0x246,1);Send(a,0x245,unchecked((int)0x80000001));
        Send(a,0x201);Send(a,0x202);Send(a,0x203);Send(a,0x215);
        for(int i=0;i<12;i++){Send(b,0x246,3);Send(b,0x247,3);}
        if(log!="ABbaAaAaAa"+String.Concat(Enumerable.Repeat("Bb",12)))throw new InvalidOperationException("Firmware key sequence: "+log);
      }
    }
    protected override void WndProc(ref Message msg) {
      if(firmwareNote){
        // Accept the activating press. Handle promoted touch before the
        // ordinary button's scroll/selection logic can consume it.
        switch(msg.Msg){
          case 0x21:msg.Result=new IntPtr(3);return; // MA_NOACTIVATE
          case 0x201:case 0x203: // left down, including a fast second strike
            if(IsHandleCreated)Capture=true;
            PadEvent(-1,true);return;
          case 0x202:case 0x215: // left up or capture lost
            PadEvent(-1,false);
            if(msg.Msg==0x202&&IsHandleCreated&&Capture)Capture=false;
            return;
        }
      }
      if(PadContact!=null){
        int id=(int)(msg.WParam.ToInt64()&65535);
        if(msg.Msg==0x246){if(!firmwareNote)Focus();PadEvent(id,true);return;}
        if(msg.Msg==0x247||msg.Msg==0x24c||(msg.Msg==0x245&&(msg.WParam.ToInt64()&0x80000000L)!=0)){PadEvent(id,false);return;}
        if(msg.Msg==0x245&&fingers.Contains(id))return;
        if(msg.Msg==0x1f||msg.Msg==0x2)CancelContacts();
      }
      if(ContactDown!=null&&msg.Msg==0x0201)ContactDown();
      if(ContactUp!=null&&(msg.Msg==0x0202||msg.Msg==0x0215))ContactUp();
      if(!CarouselHandlesTouch&&msg.Msg==0x0201&&TouchKeyboard.IsTouch(GetMessageExtraInfo().ToInt64())) {
        touchDown=true;touchMoved=false;held=false;touchOrigin=touchPrevious=MousePosition;
        touchFlow=null;
        for(Control ancestor=Parent;ancestor!=null;ancestor=ancestor.Parent) {
          touchFlow=ancestor as TouchFlow;if(touchFlow!=null)break;
        }
        Focus();Capture=true;hold.Start();return;
      }
      if(touchDown&&msg.Msg==0x0200) {
        var p=MousePosition;
        if(Math.Max(Math.Abs(p.X-touchOrigin.X),Math.Abs(p.Y-touchOrigin.Y))>=Math.Max(9,(int)(Font.Height*0.6)))touchMoved=true;
        if(touchMoved){hold.Stop();if(!held&&touchFlow!=null)touchFlow.ScrollBy(touchPrevious.Y-p.Y);touchPrevious=p;}
        return;
      }
      if(touchDown&&msg.Msg==0x0202) {
        touchDown=false;hold.Stop();Capture=false;
        if(!held&&!touchMoved&&RectangleToScreen(ClientRectangle).Contains(MousePosition)) ActivateTouch();
        return;
      }
      if(touchDown&&msg.Msg==0x0215){touchDown=false;hold.Stop();}
      base.WndProc(ref msg);
    }
    static long selectedAt;
    internal void ActivateTouch() {
      long now=DateTime.UtcNow.Ticks;
      if(!SelectBeforeTouchActivation||(touchSelection==this&&now-selectedAt<=TimeSpan.TicksPerMillisecond*650)) {
        if(touchSelection!=null)touchSelection.SetTouchSelection(false);
        touchSelection=null;PerformClick();return;
      }
      if(touchSelection!=null)touchSelection.SetTouchSelection(false);
      touchSelection=this;selectedAt=now;SetTouchSelection(true);
    }
    void SetTouchSelection(bool value){Selected=value;Invalidate();}
    protected override void Dispose(bool disposing){if(disposing){hold.Dispose();if(touchSelection==this)touchSelection=null;}base.Dispose(disposing);}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e) {
      var g=e.Graphics;g.Clear(Parent==null?Theme.Canvas:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
      int paintWidth=GlyphKey!=null&&!Tile&&Parent!=null?Math.Min(Width,Parent.ClientSize.Width-Left):Width;
      var r=new Rectangle(1,1,paintWidth-3,Height-3);
      if(r.Width<2||r.Height<2)return;
      Color fill=Primary?Color.FromArgb(255,230,203):GlyphKey!=null&&!Tile?Theme.Rail:Theme.Surface;
      if(Selected||hover)fill=Theme.Hover;
      if(pressed)fill=Color.FromArgb(255,198,141);
      using(var shape=Theme.Shape(r,Tile?15:10))
      using(var brush=new LinearGradientBrush(r,
        Tile||Selected||Primary?Color.FromArgb(255,
          Math.Min(255,fill.R+Accent.R/13),Math.Min(255,fill.G+Accent.G/13),Math.Min(255,fill.B+Accent.B/13)):fill,
        fill,LinearGradientMode.BackwardDiagonal)) {
        g.FillPath(brush,shape);
        if(Focused||Tile||Primary||Selected||GlyphKey==null)
          using(var pen=new Pen(Focused?Theme.Cyan:Selected||Primary?Theme.Amber:Theme.Stroke,Focused?2:1))
            g.DrawPath(pen,shape);
      }
      if(Selected)using(var marker=new Pen(Theme.Amber,3){StartCap=LineCap.Round,EndCap=LineCap.Round})
        g.DrawLine(marker,4,Height/4,4,3*Height/4);
      if(Tile) {
        int inset=13;
        var badge=new Rectangle(inset,11,36,36);
        using(var shape=Theme.Shape(badge,10))
        using(var b=new LinearGradientBrush(badge,Color.FromArgb(76,Accent),Color.FromArgb(18,Accent),45))
        using(var edge=new Pen(Color.FromArgb(105,Accent))) {
          g.FillPath(b,shape);
          g.DrawPath(edge,shape);
        }
        if(Mark=="SessionDeck")Brand.DrawBadge(g,badge);
        else if(Image!=null)g.DrawImage(Image,inset+5,16,26,26);
        else if(GlyphKey!=null)Theme.Glyph(g,GlyphKey,new Rectangle(inset+6,17,24,24),Accent);
        else if(!Theme.AppArt(g,Mark,new Rectangle(inset+6,17,24,24),Accent))
          Theme.Text(g,Mark??"•",Theme.Small,Accent,new Rectangle(inset,11,36,36),true);
        if(Height<90){
          Theme.Text(g,Text,Theme.Body,Theme.Ink,new Rectangle(55,11,Width-60,32));
          Theme.Text(g,Detail,Theme.Small,Theme.Muted,new Rectangle(inset,Height-29,Width-2*inset,21));
        } else {
          Theme.Text(g,Text,Theme.Medium,Theme.Ink,new Rectangle(inset,49,Width-2*inset,23));
          Theme.Text(g,Detail,Theme.Small,Theme.Muted,new Rectangle(inset,Math.Max(70,Height-26),Width-2*inset,20));
        }
      } else if(GlyphKey!=null) {
        int visibleWidth=paintWidth;
        Theme.Glyph(g,GlyphKey,new Rectangle(visibleWidth>107?12:Math.Max(0,(visibleWidth-21)/2),(Height-21)/2,21,21),Selected||Focused?Theme.Cyan:Theme.Muted);
        if(visibleWidth>107)Theme.Text(g,Text,Theme.Body,Enabled?Theme.Ink:Theme.Muted,new Rectangle(43,0,Width-49,Height));
      } else {
        if(Mark=="SessionDeck"&&Width>=86)Brand.DrawBadge(g,new Rectangle((Width-76)/2,(Height-26)/2,26,26));
        int offset=Mark=="SessionDeck"&&Width>=86?30:0;
        int inset=TextInset;
        Theme.Text(g,Text,Theme.Body,Enabled?(Primary?Theme.Cyan:Theme.Ink):Theme.Muted,new Rectangle(inset+offset,0,Width-2*inset-offset,Height),true);
      }
    }
  }
  internal sealed class ConsoleGrid : Panel {
    internal int CellMinimum=224, CellHeight=92, Gap=10;
    internal ConsoleGrid() {BackColor=Theme.Canvas; Margin=new Padding(0,0,0,9);}
    internal void Fit(int width) {
      width=Math.Max(1,width);
      int columns=Math.Max(1,Math.Min(Controls.Count,(width+Gap)/(CellMinimum+Gap)));
      int rows=(Controls.Count+columns-1)/columns;
      int cell=Math.Max(1,(width-Gap*(columns-1))/columns);
      SuspendLayout();
      Size=new Size(width,Math.Max(1,rows*CellHeight+Math.Max(0,rows-1)*Gap));
      for(int i=0;i<Controls.Count;i++)Controls[i].Bounds=new Rectangle((i%columns)*(cell+Gap),(i/columns)*(CellHeight+Gap),cell,CellHeight);
      ResumeLayout(false);
    }
  }
  internal sealed class MetricCard : Control {
    readonly string caption;
    readonly Color accent;
    string value="—";
    double fraction=-1;
    internal MetricCard(string caption,Color accent) {
      this.caption=caption;this.accent=accent;AccessibleName=caption;
      SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    internal void Read(string text,double ratio=-1) {
      if(value==text&&fraction==ratio)return;
      value=text;fraction=ratio;AccessibleDescription=text;Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) {
      var g=e.Graphics;g.Clear(Theme.Canvas); g.SmoothingMode=SmoothingMode.AntiAlias;
      var r=new Rectangle(0,0,Width-1,Height-1);
      if(r.Width<2||r.Height<2)return;
      using(var p=Theme.Shape(r,13))
      using(var background=new LinearGradientBrush(r,Theme.Hover,Theme.Surface,LinearGradientMode.Vertical))
      using(var edge=new Pen(Theme.Stroke)) {
        g.FillPath(background,p);
        g.DrawPath(edge,p);
      }
      Theme.Text(g,caption,Theme.Small,Theme.Muted,new Rectangle(12,6,Width-24,22));
      Theme.Text(g,value,Theme.Medium,Theme.Ink,new Rectangle(12,28,Width-24,25));
      int length=Width-24;
      if(fraction>=0&&length>0){
        using(var b=new SolidBrush(Theme.Stroke))g.FillRectangle(b,12,Height-12,length,3);
        using(var b=new SolidBrush(accent))g.FillRectangle(b,12,Height-12,(int)(length*Math.Min(1,fraction)),3);
      }
    }
  }
  internal sealed class StudioArtwork : Control {
    readonly bool startup;
    internal int Motion;
    internal StudioArtwork(bool startup=false) {
      this.startup=startup;
      SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnPaint(PaintEventArgs e) {
      var g=e.Graphics;g.Clear(Theme.Canvas);g.SmoothingMode=SmoothingMode.AntiAlias;
      if(Width<4||Height<4)return;
      var r=new Rectangle(0,0,Width-1,Height-1);
      using(var p=Theme.Shape(r,18))
      using(var b=new LinearGradientBrush(r,Color.FromArgb(255,252,248),Color.FromArgb(231,224,215),12f)) {
        g.FillPath(b,p);g.SetClip(p);
      }
      using(var grid=new Pen(Color.FromArgb(30,Theme.Blue)))
        if(!startup)for(int x=Width/2;x<Width;x+=22)g.DrawLine(grid,x,0,x,Height);
      int from=startup?Width/8:Width>550?Width/2:Width*2/3;
      int end=startup?Width-from:Width, mid=startup?Height*3/4:Height/2;
      for(int x=from;x<end;x+=startup?7:4) {
        double t=(x-from)/(double)Math.Max(1,end-from);
        float amplitude=(float)(Math.Sin(Math.PI*t)*Math.Abs(Math.Sin(t*23+Motion/5.0))*Math.Min(54,Height/(startup?9:3)));
        using(var p=new Pen(Theme.Amber,startup?3f:1.5f))
          g.DrawLine(p,x,mid-amplitude,x,mid+amplitude);
      }
      if(startup) {
        Brand.Startup(g,ClientSize);
      } else {
        Theme.Text(g,"Music workspace",Theme.Hero,Theme.Ink,new Rectangle(21,21,Width-42,58));
        Theme.Text(g,"Open a DAW or resume a recent project.",Theme.Body,Theme.Muted,new Rectangle(24,84,Width-48,30));
      }
      base.OnPaint(e);
    }
  }
}
