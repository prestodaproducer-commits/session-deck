// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    TouchKeyboard keyboard;
    static readonly string[] KeyboardShortcutOptions={"LeftStick","RightStick","Off"};
    static readonly string[] KeyboardShortcutLabels={"Left stick click + X","Right stick click + X","Off"};

    internal static bool KeyboardChordDown(int buttons,int previous,string option) {
      int modifier=option=="RightStick"?0x0080:option=="Off"?0:0x0040;
      const int x=0x4000;
      return modifier!=0&&(buttons&(modifier|x))==(modifier|x)&&(previous&x)==0;
    }

    Button KeyboardButton(Form window) {
      var button=(ConsoleButton)MakeButton("Keyboard",()=>{},128);
      button.GlyphKey="Keyboard";
      keyboard.Bind(button,window,()=>Safe(()=>keyboard.Toggle(window)));
      return button;
    }

    void KeyboardSettings() {
      Heading("Keyboard");
      var picker=Picker("Controller keyboard shortcut");
      picker.Items.AddRange(KeyboardShortcutLabels);
      picker.SelectedIndex=Math.Max(0,Array.IndexOf(KeyboardShortcutOptions,prefs.KeyboardShortcut));
      picker.SelectedIndexChanged+=(s,e)=>Safe(()=>{
        prefs.KeyboardShortcut=KeyboardShortcutOptions[picker.SelectedIndex];Core.Save(prefs);
      });
      Actions(Do("Windows On-Screen Keyboard",TouchKeyboard.OpenAccessibility),
        Do("Windows typing settings",()=>Core.Open("ms-settings:typing")));
    }

    void RevealKeyboardField(Control field,Rectangle pane) {
      if(pane.Width<=0||pane.Height<=0)return;
      var area=field.RectangleToScreen(field.ClientRectangle);
      if(!pane.IntersectsWith(area))return;
      int clearance=area.Bottom-pane.Top+Px(12);
      if(body.Contains(field)){
        var viewport=body.RectangleToScreen(body.ClientRectangle);
        int available=Math.Max(0,area.Top-viewport.Top);
        if(available>=clearance)body.ScrollBy(clearance);
        else if(pane.Bottom+area.Height+Px(12)<=viewport.Bottom)
          body.ScrollBy(area.Top-pane.Bottom-Px(12));
        else body.ScrollBy(available);
      }
      else {
        var dialog=field.FindForm();
        if(dialog!=null&&dialog.Owner==this&&dialog.Modal) {
          var screen=Screen.FromControl(dialog).WorkingArea;
          dialog.Top=Math.Max(screen.Top,dialog.Top-clearance);
        }
      }
    }

    DialogResult ShowHandheldDialog(Form dialog) {
      using(var input=new Timer {Interval=controller.Interval}) {
        int previous=0;
        bool ready=false;
        input.Tick+=(s,e)=>Safe(()=>{
          if(!dialog.ContainsFocus){ready=false;return;}
          Gamepad state=new Gamepad();
          bool connected=false;
          for(uint slot=0;slot<4;slot++)if(XInputGetState(slot,out state)==0){connected=true;break;}
          if(!connected){ready=false;return;}
          int buttons=state.Buttons;
          if(state.X< -19000)buttons|=4;
          if(state.X>19000)buttons|=8;
          if(state.Y>19000)buttons|=1;
          if(state.Y< -19000)buttons|=2;
          int down=ready?buttons&~previous:0;
          bool toggle=ready&&KeyboardChordDown(buttons,previous,prefs.KeyboardShortcut);
          previous=buttons;ready=true;
          if(toggle){keyboard.Toggle(dialog);return;}
          if(HandleFieldNavigation(GetFocused(dialog),down))return;
          if((down&0x2000)!=0){dialog.DialogResult=DialogResult.Cancel;return;}
          if((down&5)!=0)dialog.SelectNextControl(GetFocused(dialog),false,true,true,true);
          if((down&10)!=0)dialog.SelectNextControl(GetFocused(dialog),true,true,true,true);
          if((down&0x1000)!=0)SelectHandheld(GetFocused(dialog),dialog);
        });
        input.Start();
        return dialog.ShowDialog(this);
      }
    }

    bool HandleFieldNavigation(Control focused,int down) {
      var picker=focused as ComboBox;
      if(picker!=null&&picker.DroppedDown&&(down&0x2000)!=0) {
        picker.DroppedDown=false;
        return true;
      }
      if((down&3)==0)return false;
      int direction=(down&1)!=0?-1:1;
      if(picker!=null&&picker.DroppedDown&&picker.Items.Count>0) {
        picker.SelectedIndex=Math.Max(0,Math.Min(picker.Items.Count-1,picker.SelectedIndex+direction));
        return true;
      }
      var list=focused as ListBox;
      if(list==null||list.Items.Count==0||list.SelectionMode!=SelectionMode.One)return false;
      list.SelectedIndex=Math.Max(0,Math.Min(list.Items.Count-1,list.SelectedIndex+direction));
      return true;
    }

    void SelectHandheld(Control focused,Form window) {
      var button=focused as IButtonControl;
      var check=focused as CheckBox;
      var items=focused as CheckedListBox;
      var picker=focused as ComboBox;
      if(button!=null)button.PerformClick();
      else if(check!=null&&check.AutoCheck)check.Checked=!check.Checked;
      else if(items!=null&&items.SelectedIndex>=0)items.SetItemChecked(items.SelectedIndex,!items.GetItemChecked(items.SelectedIndex));
      else if(picker!=null)picker.DroppedDown=!picker.DroppedDown;
      else if(focused is TextBoxBase&&!((TextBoxBase)focused).ReadOnly)Safe(()=>keyboard.Toggle(window));
    }
  }
}
