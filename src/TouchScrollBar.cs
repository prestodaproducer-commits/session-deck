// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class TouchScrollBar : Control {
    readonly TouchFlow source;
    bool tracking;
    int grab;
    internal TouchScrollBar(TouchFlow source){
      this.source=source;AccessibleName="Touch page scrollbar";TabStop=false;
      SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
      source.ViewportChanged+=Invalidate;
    }
    Rectangle Thumb(){
      int total=Math.Max(1,source.ClientSize.Height+source.Limit);
      int h=Math.Min(Height,Math.Max(Width>=52?52:44,(int)((long)Height*source.ClientSize.Height/total)));
      int top=(int)((long)(Height-h)*-source.AutoScrollPosition.Y/Math.Max(1,source.Limit));
      return new Rectangle(3,top,Math.Max(1,Width-6),h);
    }
    protected override void OnPaint(PaintEventArgs args){
      args.Graphics.Clear(Theme.Canvas);if(source.Limit==0)return;
      using(var rail=new SolidBrush(Theme.Surface))args.Graphics.FillRectangle(rail,Width/2-3,0,6,Height);
      using(var handle=new SolidBrush(tracking?Theme.Cyan:Theme.Amber)){
        var bounds=Thumb();using(var shape=Theme.Shape(bounds,9))args.Graphics.FillPath(handle,shape);
      }
    }
    protected override void OnMouseDown(MouseEventArgs e){
      base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||source.Limit==0)return;
      var thumb=Thumb();grab=thumb.Contains(e.Location)?e.Y-thumb.Y:thumb.Height/2;
      tracking=true;Capture=true;MoveThumb(e.Y);
    }
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(tracking)MoveThumb(e.Y);}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);tracking=false;Capture=false;Invalidate();}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){tracking=false;Invalidate();}}
    void MoveThumb(int y){
      int requested=(int)((long)(y-grab)*source.Limit/Math.Max(1,Height-Thumb().Height));
      source.ScrollBy(requested+source.AutoScrollPosition.Y);
    }
    protected override void Dispose(bool disposing){if(disposing)source.ViewportChanged-=Invalidate;base.Dispose(disposing);}
  }
}
