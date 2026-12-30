// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    static readonly string[] LabPages={"Sound Library","Lab Record","Sample Lab","Lab Chop","Lab Warp","Sampler","Kit Generator","Lab Projects","Sample Transfer","Lab Settings"};
    static readonly string[] LabLabels={"Library","Record","Sample Editor","Chop","Warp","Sampler","Kit Generator","Projects","Export","Settings"};
    static bool InLab(string key){return Array.IndexOf(LabPages,key)>=0;}
    static string LabTitle(string key){return LabLabels[Array.IndexOf(LabPages,key)];}
    readonly Stack<string> trail=new Stack<string>();
    readonly Dictionary<string,int> labScroll=new Dictionary<string,int>();
    bool returning,showFolders;
    int folderTop;
    void RailPages(bool lab){
      nav.SuspendLayout();nav.Padding=lab?new Padding(6,3,6,2):new Padding(8,10,0,4);
      try {
        while(nav.Controls.Count>0)nav.Controls[0].Dispose();
        foreach(string key in (lab?LabPages:sections)){
          var b=(ConsoleButton)MakeButton(lab?LabTitle(key):SectionLabel(key),()=>GoTo(key),150);
          b.Height=Px(52);
          b.Tag=key;b.GlyphKey=lab?null:key;
          b.LabNavigation=lab;
          b.Margin=lab?new Padding(0,1,0,1):new Padding(2,0,0,0);
          nav.Controls.Add(b);
        }
        if(lab){
          var back=MakeButton("Back",Back,150);back.Margin=new Padding(0,1,0,1);back.Tag="Back";nav.Controls.Add(back);
          var home=MakeButton("Home",()=>Navigate("Home"),150);home.Margin=new Padding(0,1,0,1);home.Tag="Home";nav.Controls.Add(home);
        }
      } finally {nav.ResumeLayout(true);}
    }
    void GoTo(string key){
      if(key=="Kit Generator"&&current=="Sound Library")kitQuery=prefs.LibraryView.Copy();
      if((key=="Lab Chop"||key=="Lab Warp"||key=="Sample Lab")&&current=="Sound Library"&&librarySelection!=null){
        if(librarySelection.Missing||librarySelection.Format!=".wav"){message.Text="Choose an online PCM WAV to edit.";return;}
        incomingLabRecipe=null;labSelection=librarySelection;
      }
      Navigate(key);
    }
    void SwitchLab(string page){
      if(InLab(current)){
        labScroll[current]=-body.AutoScrollPosition.Y;
        if(page!=current&&!returning&&InLab(page))trail.Push(current);
      }
      if(InLab(page)!=InLab(current)){
        trail.Clear();RailPages(InLab(page));
        BeginInvokeIfReady();
      }
    }
    void BeginInvokeIfReady(){
      if(IsHandleCreated)BeginInvoke(new Action(()=>{if(!IsDisposed)FitNavigation();}));
    }
  }
}
