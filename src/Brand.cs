// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class BrandBanner : Control {
    internal BrandBanner(){
      SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
      AccessibleDescription=Brand.Caption;
    }
    protected override void OnPaint(PaintEventArgs e){
      Graphics g=e.Graphics;
      g.Clear(Theme.Rail);
      Brand.Draw(g,ClientRectangle,Width<260);
    }
  }

  internal static class Brand {
    internal const string Caption="All-in-one production for on the go — DAWs, Standalone, VSTs, FM-1, and more!";
    internal static Icon LoadIcon(){
      return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
    }

    // Neutral community badge. Change the two primitives inside the 36-unit box.
    static void Symbol(Graphics g){
      g.SmoothingMode=SmoothingMode.AntiAlias;
      using(var b=new SolidBrush(Theme.Amber))
      using(var p=new Pen(Theme.Surface,3)){
        g.FillEllipse(b,1,1,34,34);
        g.DrawRectangle(p,11,11,14,14);
      }
    }

    internal static void DrawBadge(Graphics g,Rectangle box){
      var state=g.Save();
      g.TranslateTransform(box.Left,box.Top);
      g.ScaleTransform(box.Width/36f,box.Height/36f);
      Symbol(g);
      g.Restore(state);
    }

    internal static void Draw(Graphics g,Rectangle box,bool compact=false){
      float width=compact?106:300, height=compact?38:54;
      float k=Math.Min(box.Width/width,box.Height/height);
      if(k<=0)return;
      var state=g.Save();
      g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
      g.TranslateTransform(box.Left+(box.Width-width*k)/2,box.Top+(box.Height-height*k)/2);
      g.ScaleTransform(k,k);
      var symbol=g.Save();
      if(compact)g.TranslateTransform(0,1);
      else {g.TranslateTransform(0,5);g.ScaleTransform(1.22f,1.22f);}
      Symbol(g);
      g.Restore(symbol);
      using(var title=new Font("Segoe UI",compact?15:21,FontStyle.Bold,GraphicsUnit.Pixel))
      using(var body=new Font("Segoe UI",12.5f,GraphicsUnit.Pixel))
      using(var ink=new SolidBrush(Theme.Ink)){
        if(compact){
          g.DrawString("Local",title,ink,38,0);
          g.DrawString("Mod",title,ink,38,17);
        } else {
          g.DrawString("UNOFFICIAL",title,ink,50,-3);
          int at=Caption.IndexOf("DAWs",StringComparison.Ordinal);
          g.DrawString(Caption.Substring(0,at),body,ink,52,22);
          g.DrawString(Caption.Substring(at),body,ink,52,37);
        }
      }
      g.Restore(state);
    }

    internal static void Startup(Graphics g,Size size){
      int w=Math.Min(size.Width*4/5,Math.Min(780,size.Height*2));
      Draw(g,new Rectangle((size.Width-w)/2,size.Height*42/100-w*9/100,w,w*18/100));
    }

    // Generate all icon sizes from the same path, without resampling a small icon.
    internal static void Assets(string folder){
      Directory.CreateDirectory(folder);
      foreach(var size in new[]{new Size(1280,800),new Size(2560,1440)}){
        using(var image=new Bitmap(size.Width,size.Height))
        using(var g=Graphics.FromImage(image))
        using(var paper=new LinearGradientBrush(new Rectangle(Point.Empty,size),Theme.Surface,Theme.Rail,68f))
        using(var dark=new SolidBrush(Theme.Ink))
        using(var stripe=new SolidBrush(Theme.Amber)){
          g.FillRectangle(paper,0,0,size.Width,size.Height);
          int left=size.Width*300/1280;
          g.FillRectangle(dark,0,0,left,size.Height);
          g.FillRectangle(stripe,left,0,size.Width*6/1280,size.Height);
          int w=(size.Width-left)*82/100;
          Draw(g,new Rectangle(left+(size.Width-left-w)/2,size.Height*31/100,w,w*18/100));
          g.SmoothingMode=SmoothingMode.AntiAlias;
          g.ScaleTransform(size.Width/1280f,size.Height/800f);
          using(var p=new Pen(Color.FromArgb(110,Theme.Amber),3){StartCap=LineCap.Round,EndCap=LineCap.Round})
            for(int i=0;i<99;i++){
              double t=i/98d;
              float dy=(float)(7+Math.Pow(Math.Sin(t*Math.PI),2)*(44+39*Math.Sin(33*t)+22*Math.Sin(61*t)));
              g.DrawLine(p,350+i*9,637-dy,350+i*9,637+dy);
            }
          image.Save(Path.Combine(folder,"temporary-wallpaper-"+size.Width+"x"+size.Height+".png"),ImageFormat.Png);
          if(size.Width==1280)image.Save(Path.Combine(folder,"sonus-wallpaper.jpg"),ImageFormat.Jpeg);
        }
      }
      int[] sizes={16,20,24,32,40,48,64,96,128,256};
      using(var output=new BinaryWriter(File.Create(Path.Combine(folder,"sonus-temporary.ico")))){
        output.Write((ushort)0);output.Write((ushort)1);output.Write((ushort)sizes.Length);
        int offset=6+16*sizes.Length;
        foreach(int n in sizes){
          using(var image=new Bitmap(n,n))
          using(var g=Graphics.FromImage(image))
          using(var stream=new MemoryStream()){
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.ScaleTransform(n/36f,n/36f);
            Symbol(g);
            image.Save(stream,ImageFormat.Png);
            output.Write((byte)n);output.Write((byte)n);output.Write((ushort)0);
            output.Write((ushort)1);output.Write((ushort)32);
            output.Write((int)stream.Length);output.Write(offset);
            long next=output.BaseStream.Position;
            output.BaseStream.Position=offset;
            output.Write(stream.ToArray());
            offset+=(int)stream.Length;
            output.BaseStream.Position=next;
            if(n==256){
              g.Clear(Theme.Rail);Symbol(g);
              image.Save(Path.Combine(folder,"sonus-account.jpg"),ImageFormat.Jpeg);
            }
          }
        }
      }
    }
  }

  // Scope the palette to the launcher's own menus, including keyboard and tray.
  internal sealed class SessionMenu : ContextMenuStrip {
    internal SessionMenu(){
      BackColor=Theme.Surface;ForeColor=Theme.Ink;
      Renderer=new ToolStripProfessionalRenderer(new MenuPalette()){RoundedEdges=false};
    }
    sealed class MenuPalette : ProfessionalColorTable {
      public override Color ToolStripDropDownBackground {get{return Theme.Surface;}}
      public override Color MenuItemSelected {get{return Theme.Hover;}}
      public override Color MenuItemBorder {get{return Theme.Amber;}}
      public override Color MenuBorder {get{return Theme.Stroke;}}
      public override Color ImageMarginGradientBegin {get{return Theme.Rail;}}
      public override Color ImageMarginGradientMiddle {get{return Theme.Rail;}}
      public override Color ImageMarginGradientEnd {get{return Theme.Rail;}}
      public override Color CheckBackground {get{return Theme.Hover;}}
      public override Color CheckSelectedBackground {get{return Theme.Amber;}}
    }
  }
}
