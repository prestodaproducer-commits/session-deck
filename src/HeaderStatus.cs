// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class HeaderStatus : Control {
    string date="",battery="",network="",audio="";
    internal HeaderStatus() {
      AccessibleName="Date, battery, network and audio status";
      SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    internal void Read(string date,string battery,string network,string audio) {
      if(this.date==date&&this.battery==battery&&this.network==network&&this.audio==audio)return;
      this.date=date;this.battery=battery;this.network=network;this.audio=audio;
      AccessibleDescription=date+"; "+battery+"; "+network+"; "+audio;Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) {
      var g=e.Graphics;g.Clear(Theme.Rail);
      int y=(Height-20)/2;
      if(Width<110)return;
      if(Width<360) {
        string compactDate=date;
        int gap=date.IndexOf("  ",StringComparison.Ordinal);
        if(Width<200&&gap>=0)compactDate=date.Substring(gap+2);
        if(Width<139)compactDate=compactDate.Split(' ')[0];
        Theme.Text(g,compactDate,Width<200?Theme.Small:Theme.Body,Theme.Ink,new Rectangle(0,0,Width-72,Height));
        Theme.Glyph(g,"Battery",new Rectangle(Width-69,y,20,20),Theme.Cyan);
        Theme.Glyph(g,"Network",new Rectangle(Width-45,y,20,20),Theme.Muted);
        Theme.Glyph(g,"Audio",new Rectangle(Width-21,y,20,20),Theme.Muted);
        return;
      }
      int x=8, dateWidth=Math.Min(145,Width/3);
      Theme.Text(g,date,Theme.Body,Theme.Ink,new Rectangle(x,0,dateWidth-7,Height));
      x+=dateWidth;
      Theme.Glyph(g,"Battery",new Rectangle(x,y,21,21),Theme.Cyan);
      Theme.Text(g,battery,Theme.Body,Theme.Ink,new Rectangle(x+25,0,135,Height));
      x+=155;
      Theme.Glyph(g,"Network",new Rectangle(x,y,20,20),network=="Connected"?Theme.Cyan:Theme.Muted);
      if(Width>660) {
        Theme.Text(g,network,Theme.Small,Theme.Muted,new Rectangle(x+25,0,87,Height));
        x+=111;
      } else x+=31;
      Theme.Glyph(g,"Audio",new Rectangle(x,y,20,20),Theme.Muted);
      Theme.Text(g,audio,Theme.Small,Theme.Muted,new Rectangle(x+24,0,Width-x-24,Height));
    }
  }
}
