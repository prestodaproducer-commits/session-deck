// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sonus {
  // One input surface for rows and rail. No child HWND can forward a wheel or pan to AutoScroll.
  internal sealed class SampleResults : Control, IMessageFilter {
    readonly LibraryIndex index;
    readonly HashSet<string> marked;
    readonly Timer wheelFeedback=new Timer{Interval=240};
    readonly Timer repeat=new Timer(), hold=new Timer{Interval=550};
    readonly int row,rail;
    const int Rows=5, Buffer=192;
    string[] ids=new string[0];
    Dictionary<string,LibraryItem> cache=new Dictionary<string,LibraryItem>();
    int offset,first=-1,end,requested=-1,generation,cursor=-1,wheel;
    string selected;
    int pendingChoice=-1;
    internal Action Changed;
    internal Action<LibraryItem> Chosen;
    internal Action<string> Error;
    internal int TopRow {get{return offset/row;}}
    internal int LastRow {get{return Math.Min(ids.Length,(offset+Height+row-1)/row);}}
    internal int Total {get{return ids.Length;}}
    int Limit {get{return Math.Max(0,ids.Length*row-Height);}}
    int Travel {get{return Math.Max(1,Height-2*rail-ThumbHeight);}}
    int ThumbHeight {get{return Math.Max(rail,(Height-2*rail)*Rows/Math.Max(Rows,Total));}}
    int ThumbTop {get{return rail+(int)Math.Round((double)offset*Travel/Math.Max(1,Limit));}}
    enum Drag { None, Rows, Thumb, Arrow }
    Drag drag;
    Point start;
    int origin,grab,step,pointer=-1;
    bool moved;

    internal SampleResults(LibraryIndex index,HashSet<string> marked,int rowHeight,int railWidth){
      this.index=index;this.marked=marked;
      row=Math.Max(48,rowHeight);rail=Math.Max(52,railWidth);
      Height=Rows*row;Margin=new Padding(0,2,0,8);
      AccessibleName="Indexed samples";AccessibleRole=AccessibleRole.List;TabStop=true;
      BackColor=Theme.Surface;
      SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|
        ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
      wheelFeedback.Tick+=(s,e)=>{wheelFeedback.Stop();Invalidate(new Rectangle(Width-rail,0,rail,Height));};
      repeat.Tick+=(s,e)=>{repeat.Interval=72;ScrollRows(step);};
      hold.Tick+=(s,e)=>{
        hold.Stop();
        if(drag!=Drag.Rows||moved||ContextMenuStrip==null)return;
        Point at=start;Cancel();MenuAt(at);
      };
    }
    internal void Bind(string[] matches,int top,string keep){
      Cancel();wheelFeedback.Stop();ids=matches;selected=keep;cursor=keep==null?-1:Array.IndexOf(ids,keep);
      first=requested=-1;end=0;generation++;cache.Clear();wheel=0;
      SetOffset(top*row);
    }
    internal LibraryItem At(int i){
      LibraryItem item;
      return i>=0&&i<Total&&cache.TryGetValue(ids[i],out item)?item:null;
    }
    // Keep the visible rows while the next window loads. A scroll can invalidate
    // a pending read even when the user scrolls back into the cached range.
    async void EnsureWindow(){
      if(Total==0)return;
      if(first>=0&&(first==0||TopRow>=first+32)&&(end==Total||LastRow<=end-32)){
        if(requested>=0){generation++;requested=-1;}
        return;
      }
      int next=Math.Max(0,Math.Min(Total-Buffer,TopRow-Buffer/2));
      if(requested>=0&&TopRow>=requested&&LastRow<=requested+Buffer)return;
      var keys=ids.Skip(next).Take(Buffer).ToArray();
      requested=next;
      int run=++generation;
      try{
        // Coalesce intermediate thumb positions during large jumps.
        if(drag==Drag.Thumb){
          await Task.Delay(24);
          if(IsDisposed||run!=generation)return;
        }
        var items=index==null
          ? keys.ToDictionary(k=>k,k=>new LibraryItem{Id=k,Path=k,Name=System.IO.Path.GetFileName(k),Format=""})
          : await Task.Run(()=>index.Window(keys));
        if(IsDisposed||run!=generation)return;
        cache=items;
        first=next;
        end=next+keys.Length;
        Invalidate();
        if(pendingChoice>=0)Choose(pendingChoice);
      }catch(Exception ex){if(!IsDisposed&&run==generation)Error(ex.Message);}
      finally{if(run==generation)requested=-1;}
    }
    void SetOffset(int value){
      pendingChoice=-1;offset=Math.Max(0,Math.Min(Limit,value));
      EnsureWindow();Invalidate();Changed();
    }
    internal void ScrollRows(int n){SetOffset(offset+n*row);}
    void Choose(int i){
      var item=At(i);
      pendingChoice=-1;
      if(item==null){
        if(i>=0&&i<Total&&requested>=0)pendingChoice=i;
        return;
      }
      cursor=i;selected=item.Id;Invalidate();Chosen(item);
    }
    internal void Step(int direction){
      if(Total==0)return;
      int next=cursor<TopRow||cursor>=LastRow?(direction>0?TopRow:LastRow-1):cursor+direction;
      cursor=Math.Max(0,Math.Min(Total-1,next));
      if(cursor<TopRow)SetOffset(cursor*row);
      if(cursor>=LastRow)SetOffset((cursor+1)*row-Height);
      Choose(cursor);
    }
    internal void ActivateRow(){Choose(cursor<TopRow||cursor>=LastRow?TopRow:cursor);}
    protected override bool ProcessCmdKey(ref Message m,Keys key){
      switch(key){
        case Keys.Up:Step(-1);return true;
        case Keys.Down:Step(1);return true;
        case Keys.PageUp:ScrollRows(-Rows);return true;
        case Keys.PageDown:ScrollRows(Rows);return true;
        case Keys.Home:SetOffset(0);return true;
        case Keys.End:SetOffset(Limit);return true;
        case Keys.Space:case Keys.Enter:ActivateRow();return true;
      }
      return base.ProcessCmdKey(ref m,key);
    }
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;
      int w=Width-rail;
      maxX=0;
      if(Total==0)Theme.Text(g,"No matching items",Theme.Body,Theme.Muted,new Rectangle(12,0,w-24,row));
      for(int i=TopRow;i<LastRow;i++){
        var item=At(i);bool active=ids[i]==selected;
        int y=i*row-offset;
        using(var b=new SolidBrush(active?Theme.Hover:i%2==0?Theme.Surface:Theme.Rail))g.FillRectangle(b,0,y,w,row);
        string name=item==null?"Loading…":(marked.Contains(item.Id)?"✓ ":"")+(item.Favorite?"★ ":"")+item.Name;
        string detail=item==null?"":index==null?item.Path:item.Detail;
        int width=Math.Max(TextRenderer.MeasureText(detail,Theme.Small).Width,TextRenderer.MeasureText(name,Theme.Body).Width)+12;
        maxX=Math.Max(maxX,width-(w-18));
        int shift=Math.Min(horizontal,Math.Max(0,width-(w-18)));
        Theme.Text(g,name,Theme.Body,active?Theme.Cyan:Theme.Ink,new Rectangle(9-shift,y+1,w-18+shift,row/2+1));
        if(item!=null)Theme.Text(g,index==null?item.Path:item.Detail,Theme.Small,Theme.Muted,new Rectangle(9-shift,y+row/2,w-18+shift,row/2));
      }
      if(Focused)using(var outline=new Pen(Theme.Cyan,2))g.DrawRectangle(outline,1,1,w-2,Height-2);
      using(var b=new SolidBrush(Theme.Canvas))g.FillRectangle(b,w,0,rail,Height);
      using(var b=new SolidBrush(Theme.Stroke))g.FillRectangle(b,w+rail/2-2,rail,4,Height-2*rail);
      if(Limit>0)using(var b=new SolidBrush(drag==Drag.Thumb||wheelFeedback.Enabled?Theme.Cyan:Theme.Amber))
        using(var shape=Theme.Shape(new Rectangle(w+3,ThumbTop,rail-6,ThumbHeight),9))g.FillPath(b,shape);
      Arrow(g,w+rail/2,rail/2,-1,offset>0);
      Arrow(g,w+rail/2,Height-rail/2,1,offset<Limit);
    }
    static void Arrow(Graphics g,int x,int y,int sign,bool enabled){
      using(var pen=new Pen(enabled?Theme.Cyan:Theme.Stroke,3))
        g.DrawLines(pen,new[]{new Point(x-9,y-4*sign),new Point(x,y+5*sign),new Point(x+9,y-4*sign)});
    }
    void MenuAt(Point p){
      int i=(offset+p.Y)/row;
      if(p.X>=Width-rail||At(i)==null)return;
      Choose(i);if(ContextMenuStrip!=null)ContextMenuStrip.Show(this,p);
    }
    int horizontal,baseX,maxX;
    bool sideways;
    void Begin(Point p){
      start=p;origin=offset;moved=false;baseX=horizontal;sideways=false;
      if(p.X<Width-rail){drag=Drag.Rows;hold.Start();return;}
      if(Limit==0)return;
      if(p.Y<rail||p.Y>=Height-rail){
        drag=Drag.Arrow;step=p.Y<rail?-1:1;
        ScrollRows(step);repeat.Interval=380;repeat.Start();return;
      }
      drag=Drag.Thumb;
      bool on=p.Y>=ThumbTop&&p.Y<ThumbTop+ThumbHeight;
      grab=on?p.Y-ThumbTop:ThumbHeight/2;
      if(!on){moved=true;MoveTo(p);}
    }
    void MoveTo(Point p){
      if(drag==Drag.Thumb){
        if(!moved&&p.Y==start.Y)return;
        moved=true;
        int distance=Math.Max(0,Math.Min(Travel,p.Y-grab-rail));
        SetOffset((int)Math.Round((double)distance*Limit/Travel));return;
      }
      if(drag!=Drag.Rows)return;
      int dy=start.Y-p.Y,dx=start.X-p.X;
      if(!moved&&Math.Max(Math.Abs(dx),Math.Abs(dy))<9)return;
      if(!moved)sideways=Math.Abs(dx)>Math.Abs(dy);
      moved=true;hold.Stop();
      if(sideways){horizontal=Math.Max(0,Math.Min(maxX,baseX+dx));Invalidate();return;}
      SetOffset(origin+dy);
    }
    void Finish(Point p){
      if(drag==Drag.Rows||drag==Drag.Thumb&&(moved||p.Y!=start.Y))MoveTo(p);
      bool tap=drag==Drag.Rows&&!moved&&ClientRectangle.Contains(p);
      if(drag==Drag.Rows&&moved&&!sideways&&Math.Abs(start.Y-p.Y)<row/2&&Math.Abs(start.Y-p.Y)>Math.Abs(start.X-p.X))
        SetOffset(origin+Math.Sign(start.Y-p.Y)*row);
      Cancel();
      if(tap){
        if(Parent.ClientRectangle.Contains(Bounds))Focus();
        Choose((offset+p.Y)/row);
      }
    }
    void Cancel(){
      repeat.Stop();hold.Stop();drag=Drag.None;pointer=-1;
      if(Capture)Capture=false;
      if(!Disposing&&!IsDisposed&&offset%row!=0)SetOffset((offset+row/2)/row*row);
      Invalidate();
    }
    void Wheel(int delta){
      wheel+=delta;int ticks=wheel/120;wheel%=120;
      if(ticks==0)return;
      int previous=offset;
      ScrollRows(-ticks*3);
      // Thousands of rows can share 84 pixels of travel. Acknowledge real movement even at the same pixel.
      if(offset!=previous){wheelFeedback.Stop();wheelFeedback.Start();}
    }
    static Point Coordinates(IntPtr l){
      int n=unchecked((int)l.ToInt64());return new Point((short)n,(short)(n>>16));
    }
    static int Delta(IntPtr w){return (short)(w.ToInt64()>>16);}
    public bool PreFilterMessage(ref Message m){
      if(m.Msg!=0x20a||!Visible||!IsHandleCreated||FindForm()!=Form.ActiveForm)return false;
      var target=Control.FromChildHandle(m.HWnd);
      if(target==null||target.FindForm()!=FindForm()||ContextMenuStrip!=null&&ContextMenuStrip.Visible)return false;
      var screen=Coordinates(m.LParam);
      if(target is ComboBox&&((ComboBox)target).DroppedDown)return false;
      bool inPage=Parent.RectangleToScreen(Parent.ClientRectangle).Contains(screen);
      if(inPage){
        // Both lists register filters. Resolve the hovered surface before the focused HWND can scroll the page.
        var hovered=Parent.GetChildAtPoint(Parent.PointToClient(screen),GetChildAtPointSkip.Invisible) as SampleResults;
        if(hovered!=null){
          hovered.Wheel(Delta(m.WParam));return true;
        }
      }
      // A focused results HWND may still receive the wheel when the pointer has left it.
      if(target==this||target is TouchScrollBar||target is ComboBox&&inPage){
        ((TouchFlow)Parent).ScrollBy(-Delta(m.WParam)*row/120);return true;
      }
      return false;
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);Application.AddMessageFilter(this);}
    protected override void OnHandleDestroyed(EventArgs e){Application.RemoveMessageFilter(this);base.OnHandleDestroyed(e);}
    [DllImport("user32.dll")] static extern bool GetPointerType(uint id,out uint type);
    [DllImport("user32.dll")] static extern bool CloseGestureInfoHandle(IntPtr handle);
    protected override void WndProc(ref Message m){
      // Consume the whole touch sequence before Windows promotes it to a mouse click or a parent pan.
      if(m.Msg>=0x245&&m.Msg<=0x247){
        int id=(int)(m.WParam.ToInt64()&65535);uint type;
        if(pointer==id||GetPointerType((uint)id,out type)&&type==2){
          Point at=PointToClient(Coordinates(m.LParam));
          if(m.Msg==0x246&&pointer<0){pointer=id;Begin(at);}
          else if(pointer==id){
            if((m.WParam.ToInt64()&0x80000000L)!=0)Cancel();
            else if(m.Msg==0x247)Finish(at);else MoveTo(at);
          }
          return;
        }
      }
      switch(m.Msg){
        case 0x119:CloseGestureInfoHandle(m.LParam);return;
        case 0x20e:horizontal=Math.Max(0,Math.Min(maxX,horizontal+Delta(m.WParam)));Invalidate();return;
        case 0x20a:Wheel(Delta(m.WParam));return;
        case 0x201:case 0x203:if(pointer<0){Capture=true;Begin(Coordinates(m.LParam));}return;
        case 0x200:if(pointer<0&&drag!=Drag.None){MoveTo(Coordinates(m.LParam));return;}break;
        case 0x202:if(pointer<0)Finish(Coordinates(m.LParam));return;
        case 0x204:MenuAt(Coordinates(m.LParam));return;
        case 0x205:return;
        case 0x024c:case 0x001f:case 0x215:Cancel();break;
      }
      base.WndProc(ref m);
    }
    protected override void Dispose(bool disposing){
      if(disposing){generation++;wheelFeedback.Dispose();hold.Dispose();repeat.Dispose();}
      base.Dispose(disposing);
    }
  }
}
