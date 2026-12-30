// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class TouchKeyboard : IMessageFilter, IDisposable {
    const int MouseDown=0x0201, MouseUp=0x0202;
    static readonly Guid PaneInteropId=new Guid("75CF2C57-9195-4931-8332-F0B409E916AF");
    static readonly Guid Pane2Id=new Guid("8A6B3F26-7090-4793-944C-C3F2CDE26276");
    readonly Form launcher;
    readonly Action<Control,Rectangle> reveal;
    readonly Timer layout=new Timer {Interval=700};
    Control pendingField, preservedField;
    IntPtr pendingManualWindow;

    internal TouchKeyboard(Form launcher,Action<Control,Rectangle> reveal) {
      this.launcher=launcher;this.reveal=reveal;
      layout.Tick+=(s,e)=>{
        layout.Stop();
        var field=pendingField;pendingField=null;
        IntPtr target=pendingManualWindow;pendingManualWindow=IntPtr.Zero;
        Rectangle bounds=PaneBounds();
        if(field!=null&&!field.IsDisposed&&field.Visible)reveal(field,bounds);
        if(target!=IntPtr.Zero&&target==GetForegroundWindow()&&!bounds.IntersectsWith(Screen.FromHandle(target).Bounds))
          OpenFallback(field);
      };
      Application.AddMessageFilter(this);
    }

    internal void Bind(Button button,Form window,Action toggle) {
      button.Tag=this;
      button.Click+=(s,e)=>{
        if(preservedField!=null&&!preservedField.IsDisposed&&preservedField.FindForm()==window)
          preservedField.Focus();
        preservedField=null;
        toggle();
      };
      var options=new SessionMenu();
      options.Items.Add("Windows On-Screen Keyboard",null,(s,e)=>OpenFallback());
      button.ContextMenuStrip=options;
      button.Disposed+=(s,e)=>options.Dispose();
    }

    public bool PreFilterMessage(ref Message message) {
      if(message.Msg!=MouseDown&&message.Msg!=MouseUp)return false;
      Control control=Control.FromChildHandle(message.HWnd);
      if(control==null)return false;
      Form window=control.FindForm();
      if(window!=launcher&&(window==null||window.Owner!=launcher||window.Modal==false))return false;
      if(message.Msg==MouseDown) {
        preservedField=control.Tag==this?Editable(Focused(window)):null;
        return false;
      }
      Control field=Editable(control);
      if(field!=null&&IsTouch(GetMessageExtraInfo().ToInt64())) {
        window.BeginInvoke((Action)(()=>{
          if(!field.IsDisposed&&field.Focused) {
            SetPane(window.Handle,true);
            RevealAfterAnimation(field);
          }
        }));
      }
      return false;
    }

    internal static bool IsTouch(long extra) { return (extra&0xffffff80L)==0xff515780L; }
    static Control Editable(Control field) {
      var edit=field as TextBoxBase;
      return edit!=null&&!edit.ReadOnly&&edit.Enabled&&edit.Visible?edit:null;
    }
    static Control Focused(ContainerControl window) {
      Control focused=window.ActiveControl;
      var nested=focused as ContainerControl;
      return nested!=null&&nested.ActiveControl!=null?Focused(nested):focused;
    }
    void RevealAfterAnimation(Control field,IntPtr manualWindow=default(IntPtr)) {
      pendingField=field;
      pendingManualWindow=manualWindow;
      layout.Stop();layout.Start();
    }

    internal void Toggle(Form window) {
      IntPtr target=GetForegroundWindow();
      if(target!=window.Handle)return;
      Toggle(target,Editable(Focused(window)));
    }
    internal void Toggle(IntPtr target,Control field=null) {
      if(target==IntPtr.Zero||target!=GetForegroundWindow())return;
      if(pendingManualWindow==target){pendingManualWindow=IntPtr.Zero;layout.Stop();SetPane(target,false);return;}
      if(TouchPaneBounds().IntersectsWith(Screen.FromHandle(target).Bounds)) {
        SetPane(target,false);
      } else if(SetPane(target,true))RevealAfterAnimation(field,target);
      else OpenFallback(field);
    }
    void OpenFallback(Control field=null) {
      try {OpenAccessibility();if(field!=null)RevealAfterAnimation(field);}
      catch(System.ComponentModel.Win32Exception error) {Core.Log(error);}
    }
    internal static void OpenAccessibility() {
      Core.Open(Path.Combine(Environment.SystemDirectory,"osk.exe"));
    }

    public void Dispose() {
      Application.RemoveMessageFilter(this);
      layout.Dispose();
    }

    static bool SetPane(IntPtr window,bool show) {
      const string name="Windows.UI.ViewManagement.InputPane";
      IntPtr className=IntPtr.Zero;
      IInputPaneInterop factory=null;
      IInputPane2 pane=null;
      try {
        Marshal.ThrowExceptionForHR(WindowsCreateString(name,name.Length,out className));
        Guid iid=PaneInteropId;
        Marshal.ThrowExceptionForHR(RoGetActivationFactory(className,ref iid,out factory));
        iid=Pane2Id;
        Marshal.ThrowExceptionForHR(factory.GetForWindow(window,ref iid,out pane));
        bool accepted;
        return (show?pane.TryShow(out accepted):pane.TryHide(out accepted))>=0&&accepted;
      } catch(COMException) {return false;}
      catch(InvalidCastException) {return false;}
      finally {
        if(pane!=null)Marshal.ReleaseComObject(pane);
        if(factory!=null)Marshal.ReleaseComObject(factory);
        if(className!=IntPtr.Zero)WindowsDeleteString(className);
      }
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string type,string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRectangle bounds);
    internal static Rectangle PaneBounds() {
      var window=FindWindow("OSKMainClass",null);
      NativeRectangle rect;
      if(window!=IntPtr.Zero&&IsWindowVisible(window)&&!IsIconic(window)&&GetWindowRect(window,out rect))
        return Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
      return TouchPaneBounds();
    }
    static Rectangle TouchPaneBounds() {
      IFrameworkInputPane pane=null;
      try {
        pane=(IFrameworkInputPane)new FrameworkInputPane();
        NativeRectangle bounds;
        return pane.Location(out bounds)>=0?Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom):Rectangle.Empty;
      } catch(COMException) {return Rectangle.Empty;}
      catch(InvalidCastException) {return Rectangle.Empty;}
      finally {if(pane!=null)Marshal.ReleaseComObject(pane);}
    }

    [DllImport("user32.dll")] static extern IntPtr GetMessageExtraInfo();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("combase.dll",CharSet=CharSet.Unicode)]
    static extern int WindowsCreateString(string text,int length,out IntPtr value);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr value);
    [DllImport("combase.dll")]
    static extern int RoGetActivationFactory(IntPtr name,ref Guid iid,out IInputPaneInterop factory);

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRectangle {internal int Left,Top,Right,Bottom;}
    [ComImport,Guid("D5120AA3-46BA-44C5-822D-CA8092C1FC72")]
    class FrameworkInputPane {}
    [ComImport,Guid("5752238B-24F0-495A-82F1-2FD593056796"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFrameworkInputPane {
      void Advise(IntPtr window,IntPtr handler,out uint cookie);
      void AdviseWithHWND(IntPtr window,IntPtr handler,out uint cookie);
      void Unadvise(uint cookie);
      [PreserveSig] int Location(out NativeRectangle bounds);
    }
    [ComImport,Guid("75CF2C57-9195-4931-8332-F0B409E916AF"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInputPaneInterop {
      void GetIids();
      void GetRuntimeClassName();
      void GetTrustLevel();
      [PreserveSig] int GetForWindow(IntPtr window,ref Guid iid,out IInputPane2 pane);
    }
    [ComImport,Guid("8A6B3F26-7090-4793-944C-C3F2CDE26276"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInputPane2 {
      void GetIids();
      void GetRuntimeClassName();
      void GetTrustLevel();
      [PreserveSig] int TryShow([MarshalAs(UnmanagedType.U1)] out bool accepted);
      [PreserveSig] int TryHide([MarshalAs(UnmanagedType.U1)] out bool accepted);
    }
  }
}
