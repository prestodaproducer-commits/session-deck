// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class ConsolePicker : ComboBox {
    internal ConsolePicker() {
      DrawMode=DrawMode.OwnerDrawFixed;DropDownStyle=ComboBoxStyle.DropDownList;
      FlatStyle=FlatStyle.Flat;BackColor=Theme.Surface;ForeColor=Theme.Ink;ItemHeight=26;
    }
    protected override void OnDrawItem(DrawItemEventArgs e) {
      var item=e.Index>=0&&e.Index<Items.Count?GetItemText(Items[e.Index]):"";
      var background=(e.State&DrawItemState.Selected)!=0?Theme.Hover:Theme.Surface;
      using(var b=new SolidBrush(background))e.Graphics.FillRectangle(b,e.Bounds);
      Theme.Text(e.Graphics,item,Font,Theme.Ink,new Rectangle(e.Bounds.X+6,e.Bounds.Y,e.Bounds.Width-10,e.Bounds.Height));
      if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
    }
    protected override void WndProc(ref Message msg) {
      base.WndProc(ref msg);
      if(msg.Msg==0x000F&&IsHandleCreated&&Width>28) {
        using(var g=CreateGraphics())
        using(var b=new SolidBrush(Focused?Theme.Hover:Theme.Surface)) {
          g.FillRectangle(b,Width-25,1,24,Height-2);
          using(var pen=new Pen(Theme.Cyan,1.6f))g.DrawLines(pen,new[]{new Point(Width-18,Height/2-2),new Point(Width-13,Height/2+3),new Point(Width-8,Height/2-2)});
        }
      }
    }
  }
  internal sealed class ConsoleResults : ListBox {
    internal int FullHeight;
    readonly Timer hold=new Timer{Interval=550};
    bool touch,moved,consumed;
    Point start,previous;
    int pressedIndex=-1;
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetMessageExtraInfo();
    internal ConsoleResults(){
      hold.Tick+=(s,e)=>{
        hold.Stop();if(!touch||moved||pressedIndex<0||ContextMenuStrip==null)return;
        SelectedIndex=pressedIndex;consumed=true;ContextMenuStrip.Show(this,PointToClient(start));Capture=false;
      };
    }
    protected override void WndProc(ref Message msg) {
      if(msg.Msg==0x0201&&TouchKeyboard.IsTouch(GetMessageExtraInfo().ToInt64())){
        touch=true;moved=false;consumed=false;start=previous=MousePosition;
        pressedIndex=IndexFromPoint(PointToClient(start));Focus();Capture=true;hold.Start();return;
      }
      if(touch&&msg.Msg==0x0200){
        var point=MousePosition;
        if(Math.Max(Math.Abs(point.X-start.X),Math.Abs(point.Y-start.Y))>=10)moved=true;
        if(moved){
          hold.Stop();var flow=Parent as TouchFlow;
          if(flow!=null)flow.ScrollBy(previous.Y-point.Y);previous=point;
        }
        return;
      }
      if(touch&&msg.Msg==0x0202){
        touch=false;Capture=false;hold.Stop();
        if(!moved&&!consumed&&pressedIndex>=0&&pressedIndex<Items.Count)SelectedIndex=pressedIndex;
        return;
      }
      if(touch&&msg.Msg==0x0215){touch=false;hold.Stop();}
      if(msg.Msg==0x0204&&ContextMenuStrip!=null){
        int selected=IndexFromPoint(PointToClient(MousePosition));if(selected>=0)SelectedIndex=selected;
      }
      base.WndProc(ref msg);
      if(msg.Msg==0x000F&&IsHandleCreated&&Items.Count==0)using(var g=CreateGraphics()) {
        Theme.Text(g,"No matching items",Theme.Body,Theme.Muted,new Rectangle(14,1,Width-28,Height-2));
      }
    }
    protected override void Dispose(bool disposing){if(disposing)hold.Dispose();base.Dispose(disposing);}
  }
}
