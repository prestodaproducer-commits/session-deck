// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class TouchFlow : FlowLayoutPanel {
    [StructLayout(LayoutKind.Sequential)] struct GestureConfig { internal uint Id,Want,Block; }
    [StructLayout(LayoutKind.Sequential)] struct GestureInfo {
      internal uint Size,Flags,Id;
      internal IntPtr Target;
      internal short X,Y;
      internal uint Instance,Sequence;
      internal ulong Arguments;
      internal uint ExtraBytes;
    }
    [DllImport("user32.dll")] static extern bool SetGestureConfig(IntPtr hwnd,uint reserved,uint count,ref GestureConfig config,uint size);
    [DllImport("user32.dll")] static extern bool GetGestureInfo(IntPtr handle,ref GestureInfo info);
    [DllImport("user32.dll")] static extern bool CloseGestureInfoHandle(IntPtr handle);
    Point? gestureStart;
    Point previous;
    HomeCarousel gestureRow;
    bool axisChosen,horizontal;

    protected override void OnHandleCreated(EventArgs e) {
      base.OnHandleCreated(e);
      var configuration=new GestureConfig{Id=4,Want=1|2|4|8,Block=16};
      SetGestureConfig(Handle,0,1,ref configuration,(uint)Marshal.SizeOf(typeof(GestureConfig)));
    }
    internal event Action ViewportChanged;
    internal int Limit {get{return VerticalScroll.Visible?Math.Max(0,VerticalScroll.Maximum-VerticalScroll.LargeChange+1):0;}}
    internal void ScrollBy(int delta) {
      AutoScrollPosition=new Point(0,Math.Max(0,Math.Min(Limit,-AutoScrollPosition.Y+delta)));
      if(ViewportChanged!=null)ViewportChanged();
    }
    protected override void OnLayout(LayoutEventArgs args){base.OnLayout(args);if(ViewportChanged!=null)ViewportChanged();}
    protected override void OnMouseWheel(MouseEventArgs args){
      base.OnMouseWheel(args);
      if(ViewportChanged!=null)ViewportChanged();
    }
    protected override void OnScroll(ScrollEventArgs args){base.OnScroll(args);if(ViewportChanged!=null)ViewportChanged();}
    protected override void WndProc(ref Message m) {
      if(m.Msg==0x0119&&AutoScroll) {
        var info=new GestureInfo{Size=(uint)Marshal.SizeOf(typeof(GestureInfo))};
        if(GetGestureInfo(m.LParam,ref info)&&info.Id==4) {
          try{HandlePan(new Point(info.X,info.Y),(info.Flags&1)!=0,(info.Flags&4)!=0);}
          finally{CloseGestureInfoHandle(m.LParam);}
          m.Result=IntPtr.Zero;return;
        }
      }
      base.WndProc(ref m);

    }
    internal void HandlePan(Point point,bool begin,bool end) {
      if(begin||!gestureStart.HasValue) {
        if(gestureRow!=null&&!gestureRow.IsDisposed)gestureRow.CancelGesture();
        gestureStart=point;previous=point;gestureRow=null;axisChosen=false;horizontal=false;
      }
      Point start=gestureStart.Value;
      if(!axisChosen && Math.Max(Math.Abs(point.X-start.X),Math.Abs(point.Y-start.Y))>=9) {
        axisChosen=true;
        horizontal=Math.Abs(point.X-start.X)>Math.Abs(point.Y-start.Y);
        if(horizontal) {
          gestureRow=Controls.OfType<HomeCarousel>().FirstOrDefault(row=>row.RectangleToScreen(row.ClientRectangle).Contains(start));
          if(gestureRow!=null&&!gestureRow.BeginGesture(start))gestureRow=null;
        }
      }
      if(axisChosen) {
        if(gestureRow!=null&&!gestureRow.IsDisposed) {
          if(end)gestureRow.FinishGesture(point);
          else gestureRow.MoveGesture(point);
        } else if(!horizontal)ScrollBy(previous.Y-point.Y);
        previous=point;
      }
      if(end){gestureStart=null;gestureRow=null;}
    }  }
}
