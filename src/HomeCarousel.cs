// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class HomeCarousel : Panel {
    readonly Panel viewport=new Panel {Dock=DockStyle.Fill};
    readonly Panel row=new Panel();
    readonly Button previous, next;
    readonly Timer hold=new Timer {Interval=560};
    readonly Timer motion=new Timer {Interval=16};
    readonly int step;
    ConsoleButton starting;
    Point origin,latest,applied;
    int offset, initial, destination, pointer;
    bool dragging, consume, reorder, vertical, panning;
    internal Action<int,int> Reorder;
    internal Action<int> VerticalPan;

    internal HomeCarousel(string label,int width,int height,bool animation) {
      step=width+8;
      Height=height+10;
      AccessibleName=label;
      Margin=new Padding(0,0,0,9);
      previous=Arrow("‹","Scroll "+label+" left",-1);
      next=Arrow("›","Scroll "+label+" right",1);
      Controls.Add(viewport);
      Controls.Add(previous);
      Controls.Add(next);
      viewport.Controls.Add(row);
      new TouchWindow(viewport,this);
      new TouchWindow(row,this);
      SizeChanged+=(s,e)=>FitTiles();
      viewport.SizeChanged+=(s,e)=>FitTiles();
      hold.Tick+=(s,e)=> {
        hold.Stop();
        if(starting==null||dragging||starting.ContextMenuStrip==null)return;
        consume=true;
        var tile=starting;
        if(pointer==0)CancelPan();
        ShowMenu(tile);
      };
      motion.Tick+=(s,e)=>{
        if(panning){motion.Stop();ApplyPan();return;}
        int delta=destination-offset;
        if(Math.Abs(delta)<3){SetOffset(destination);motion.Stop();}
        else SetOffset(offset+(int)Math.Ceiling(Math.Abs(delta)*0.28)*Math.Sign(delta));
      };
      Animate=animation;
    }
    bool Animate {get;set;}
    internal void EnableReordering(bool enabled) {reorder=enabled;}
    Button Arrow(string glyph,string label,int direction){
      var result=new ConsoleButton {Text=glyph,AccessibleName=label,Dock=direction<0?DockStyle.Left:DockStyle.Right,Width=38};
      result.Click+=(s,e)=>ScrollTiles(direction);
      return result;
    }
    internal void AddTile(ConsoleButton tile,Action open) {
      tile.Margin=Padding.Empty;tile.CarouselHandlesTouch=true;
      tile.KeyDown+=(s,e)=>{
        if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right){StepFocus(tile,e.KeyCode==Keys.Right?1:-1);e.Handled=true;e.SuppressKeyPress=true;}
        if(e.KeyCode==Keys.Apps||(e.Shift&&e.KeyCode==Keys.F10)){ShowMenu(tile);e.Handled=true;}
      };
      new TouchWindow(tile,this);
      tile.MouseDown+=(s,e)=>{
        if(e.Button==MouseButtons.Left&&pointer==0&&!panning)BeginPan(tile,tile.PointToScreen(e.Location));
      };
      tile.MouseMove+=(s,e)=>{
        if(pointer==0&&panning&&starting==tile&&tile.Capture)MovePan(tile.PointToScreen(e.Location));
      };
      tile.MouseUp+=(s,e)=>{
        if(e.Button==MouseButtons.Left&&pointer==0&&panning&&starting==tile)EndPan(tile.PointToScreen(e.Location));
      };
      tile.MouseCaptureChanged+=(s,e)=>{
        if(pointer!=0||starting!=tile||tile.Capture||!tile.IsHandleCreated||tile.Disposing)return;
        tile.BeginInvoke((Action)(()=>{if(!IsDisposed&&pointer==0&&starting==tile&&!tile.Capture)CancelPan();}));
      };
      tile.MouseWheel+=(s,e)=>ScrollTiles(e.Delta>0?-1:1);
      tile.GotFocus+=(s,e)=>ShowTile(tile);
      tile.Click+=(s,e)=>{if(consume){consume=false;return;}open();};
      row.Controls.Add(tile);
      FitTile(tile,row.Controls.Count-1);
      row.Width=row.Controls.Count*step+1;
      SetOffset(offset);
    }
    internal bool Interacting {get{return panning||row.Controls.Cast<Control>().Any(tile=>tile.ContextMenuStrip!=null&&tile.ContextMenuStrip.Visible);}}
    internal bool BeginGesture(Point point) {
      if(pointer!=0)return false;
      BeginPan(null,point);
      return true;
    }
    internal void MoveGesture(Point point){if(pointer==0&&panning)MovePan(point);}
    internal void FinishGesture(Point point){if(pointer==0&&panning){EndPan(point);consume=false;}}
    internal void CancelGesture(){if(pointer==0&&panning)CancelPan();}
    void BeginPan(ConsoleButton tile,Point point) {
      motion.Stop();
      starting=tile;origin=latest=applied=point;initial=offset;
      dragging=false;consume=false;vertical=false;panning=true;
      if(tile!=null)hold.Start();
    }
    void MovePan(Point point) {
      latest=point;
      int dx=latest.X-origin.X,dy=latest.Y-origin.Y;
      if(!dragging) {
        if(Math.Max(Math.Abs(dx),Math.Abs(dy))<9)return;
        vertical=Math.Abs(dy)>Math.Abs(dx);
        dragging=true;consume=true;hold.Stop();
      }
      if(!motion.Enabled)motion.Start();
    }
    void ApplyPan() {
      if(vertical) {
        if(latest.Y!=applied.Y&&VerticalPan!=null)VerticalPan(applied.Y-latest.Y);
      } else if(!reorder||starting==null||Reorder==null) SetOffset(initial+origin.X-latest.X);
      applied=latest;
    }
    void EndPan(Point point) {
      MovePan(point);
      if(dragging)ApplyPan();
      hold.Stop();motion.Stop();panning=false;
      var tile=starting;
      starting=null;
      if(!dragging||vertical||!reorder||tile==null||Reorder==null)return;
      int start=row.Controls.GetChildIndex(tile);
      int end=Math.Max(0,Math.Min(row.Controls.Count-1,row.PointToClient(point).X/step));
      if(end!=start)BeginInvoke((Action)(()=>{if(!IsDisposed)Reorder(start,end);}));
    }
    void CancelPan() {
      hold.Stop();motion.Stop();panning=false;starting=null;pointer=0;
    }

    // Claim a Windows touch contact directly. Regular mouse and keyboard input still use the button.
    sealed class TouchWindow : NativeWindow {
      const int Update=0x0245,Down=0x0246,Up=0x0247,CaptureChanged=0x024C;
      [DllImport("user32.dll")] static extern bool GetPointerType(uint id,out uint type);
      readonly Control target;
      int contact;
      readonly HomeCarousel owner;
      internal TouchWindow(Control target,HomeCarousel owner) {
        this.target=target;this.owner=owner;
        target.HandleCreated+=(s,e)=>AssignHandle(target.Handle);
        target.HandleDestroyed+=(s,e)=>{if(Handle!=IntPtr.Zero)ReleaseHandle();};
        if(target.IsHandleCreated)AssignHandle(target.Handle);
      }
      protected override void WndProc(ref Message message) {
        int id=(int)(message.WParam.ToInt64()&0xffff);
        var tile=target as ConsoleButton;
        int location=unchecked((int)message.LParam.ToInt64());
        var point=new Point(unchecked((short)location),unchecked((short)(location>>16)));
        uint type;
        if(message.Msg==Down&&GetPointerType((uint)id,out type)&&type==2) {
          contact=id;
          if(owner.pointer==0&&(message.WParam.ToInt64()&0x20000000L)!=0) {
            owner.pointer=id;
            owner.BeginPan(tile,point);
          }
          return;
        }
        bool thisContact=contact!=0&&contact==id;
        if(thisContact&&(message.Msg==CaptureChanged||message.Msg==Up))contact=0;
        if(owner.pointer!=0&&owner.pointer==id){
          if(message.Msg==CaptureChanged||(message.WParam.ToInt64()&0x80000000L)!=0){owner.CancelPan();return;}
          if(message.Msg==Update){owner.MovePan(point);return;}
          if(message.Msg==Up) {
            owner.EndPan(point);
            owner.pointer=0;
            if(!owner.consume&&tile!=null&&tile.ClientRectangle.Contains(tile.PointToClient(point)))tile.ActivateTouch();
            owner.consume=false;
            return;
          }

        }
        if(thisContact&&(message.Msg==Update||message.Msg==Up||message.Msg==CaptureChanged))return;
        base.WndProc(ref message);
      }
    }

    protected override bool ProcessCmdKey(ref Message message,Keys key){
      var tile=row.Controls.Cast<Control>().FirstOrDefault(control=>control.Focused);
      if(tile!=null&&(key==Keys.Left||key==Keys.Right)){StepFocus(tile,key==Keys.Left?-1:1);return true;}
      if(tile!=null&&(key==Keys.Apps||key==(Keys.Shift|Keys.F10))){ShowMenu(tile);return true;}
      return base.ProcessCmdKey(ref message,key);
    }
    internal bool VerifyDragDoesNotClick(){
      var tile=new ConsoleButton{Name="Drag verification"};
      int invoked=0;
      AddTile(tile,()=>invoked++);
      consume=true;
      tile.PerformClick();
      if(consume){row.Controls.Remove(tile);tile.Dispose();return false;}
      tile.PerformClick();
      row.Controls.Remove(tile);tile.Dispose();FitTiles();
      return invoked==1;
    }
    protected override void WndProc(ref Message message) {
      if(message.Msg==0x020E){ScrollTiles(unchecked((short)(message.WParam.ToInt64()>>16))>0?1:-1);return;}
      base.WndProc(ref message);
    }
    internal ContextMenuStrip OpenFocusedMenu(Control child){
      var tile=child as ConsoleButton;
      if(tile==null)return null;
      ShowMenu(tile);return tile.ContextMenuStrip;
    }
    static void ShowMenu(Control child){
      if(child.ContextMenuStrip!=null)child.ContextMenuStrip.Show(child,new Point(0,child.Height));
    }
    internal void StepFocus(Control child,int direction) {
      var index=row.Controls.IndexOf(child);
      if(index<0)return;
      int nextIndex=Math.Max(0,Math.Min(row.Controls.Count-1,index+direction));
      row.Controls[nextIndex].Focus();
      ShowTile(row.Controls[nextIndex]);
    }
    void ShowTile(Control tile){
      if(panning)return;
      if(tile.Left<offset)SetOffset(tile.Left);
      else if(tile.Right>offset+viewport.Width)SetOffset(tile.Right-viewport.Width);
    }
    int Maximum {get{return Math.Max(0,row.Width-viewport.Width);}}
    internal int Position {get{return offset;}}
    internal void ScrollTiles(int direction){
      AnimateTo(offset+step*direction);
    }
    void AnimateTo(int position) {
      destination=Math.Max(0,Math.Min(Maximum,position));
      if(!Animate){SetOffset(destination);return;}
      if(offset!=destination)motion.Start();
    }
    void SetOffset(int position){
      int clamped=Math.Max(0,Math.Min(Maximum,position));
      offset=clamped;
      if(row.Left!=-offset)row.Left=-offset;
      previous.Enabled=offset>0;next.Enabled=offset<Maximum;
    }
    void FitTiles(){
      if(viewport==null||row==null||previous==null||next==null)return;
      row.Size=new Size(row.Controls.Count*step+1,Math.Max(1,Height));
      for(int index=0;index<row.Controls.Count;index++)FitTile(row.Controls[index],index);
      SetOffset(offset);
    }
    void FitTile(Control tile,int index) {
      tile.Bounds=new Rectangle(index*step+4,3,step-8,Math.Max(1,Height-10));
    }
    internal void RestorePosition(int position){SetOffset(position);}
    protected override void Dispose(bool disposing){
      if(disposing){hold.Dispose();motion.Dispose();}
      base.Dispose(disposing);
    }
  }
}
