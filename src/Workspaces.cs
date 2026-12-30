// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sonus {
  public sealed class WorkspacePreset {
    public int Schema {get;set;}
    public string Left {get;set;}
    public string Right {get;set;}
    public string SonusPage {get;set;}
    public int Percent {get;set;}
    public bool Vertical {get;set;}
    public WorkspacePreset(){Schema=1;Left="@SONUS";Right="";SonusPage="Sound Library";Percent=50;}
  }
  internal sealed class WorkspaceWindow {
    internal IntPtr Handle;
    internal int Pid;
    internal string Name,Key;
    internal bool Current(){
      uint process;return NativeWorkspace.IsWindow(Handle)&&NativeWorkspace.GetWindowThreadProcessId(Handle,out process)!=0&&(int)process==Pid;
    }
  }
  internal static class NativeWorkspace {
    [StructLayout(LayoutKind.Sequential)] internal struct Edges {
      internal int Left,Top,Right,Bottom;
      internal Rectangle Rectangle {get{return Rectangle.FromLTRB(Left,Top,Right,Bottom);}}
    }
    [StructLayout(LayoutKind.Sequential)] struct WindowPlacement {
      internal uint Length,Flags,Show;internal Point Min,Max;internal Edges Normal;
    }
    [StructLayout(LayoutKind.Sequential)] struct MinMax {internal Point Reserved,MaxSize,MaxPosition,MinTrack,MaxTrack;}
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,uint command);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Edges rectangle);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr window,ref WindowPlacement placement);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr window,ref WindowPlacement placement);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr window,uint msg,IntPtr wParam,ref MinMax lParam,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetStyle(IntPtr window,int index);
    internal sealed class Snapshot {
      readonly WorkspaceWindow window;
      WindowPlacement position;
      internal Snapshot(WorkspaceWindow window){
        this.window=window;position.Length=(uint)Marshal.SizeOf(typeof(WindowPlacement));
        if(!GetWindowPlacement(window.Handle,ref position))throw new InvalidOperationException("Cannot read the application's placement.");
      }
      internal void Restore(){if(window.Current()&&!SetWindowPlacement(window.Handle,ref position))throw new InvalidOperationException("Could not restore a workspace window.");}
    }
    internal static bool Eligible(IntPtr handle){return handle!=IntPtr.Zero&&IsWindowVisible(handle)&&IsWindowEnabled(handle)&&GetWindow(handle,4)==IntPtr.Zero;}
    internal static Tuple<Rectangle,Rectangle> Split(Rectangle area,int percent,bool vertical){
      if(percent<25||percent>75)throw new ArgumentOutOfRangeException("percent");
      if(vertical){
        int height=area.Height*percent/100;return Tuple.Create(new Rectangle(area.X,area.Y,area.Width,height),new Rectangle(area.X,area.Y+height,area.Width,area.Height-height));
      }
      int width=area.Width*percent/100;return Tuple.Create(new Rectangle(area.X,area.Y,width,area.Height),new Rectangle(area.X+width,area.Y,area.Width-width,area.Height));
    }
    internal static void CheckWindow(WorkspaceWindow window,Rectangle requested,bool sonus){
      if(!window.Current()||!Eligible(window.Handle))throw new InvalidOperationException("Close modal dialogs and show "+window.Name+" before arranging it.");
      if(sonus)return;
      long style=GetStyle(window.Handle,-16).ToInt64();
      if((style&0x40000)==0)throw new InvalidOperationException(window.Name+" exposes a fixed-size or fullscreen window. Use Quick switch or exit its fullscreen mode.");
      var min=new MinMax();IntPtr result;
      if(SendMessageTimeout(window.Handle,0x24,IntPtr.Zero,ref min,2,120,out result)==IntPtr.Zero)
        throw new InvalidOperationException(window.Name+" did not answer the resize check.");
      if(requested.Width<Math.Max(320,min.MinTrack.X)||requested.Height<Math.Max(250,min.MinTrack.Y))
        throw new InvalidOperationException(window.Name+" needs more space. Increase its share or use Quick switch.");
    }
    internal static void Move(WorkspaceWindow window,Rectangle area){
      ShowWindow(window.Handle,9);
      if(!SetWindowPos(window.Handle,IntPtr.Zero,area.X,area.Y,area.Width,area.Height,0x0014))
        throw new InvalidOperationException("Windows could not arrange "+window.Name+".");
      Edges measured;if(!GetWindowRect(window.Handle,out measured)||!Near(measured.Rectangle,area))
        throw new InvalidOperationException(window.Name+" changed or rejected its allocated size.");
    }
    static bool Near(Rectangle a,Rectangle b){
      return Math.Abs(a.X-b.X)<=8&&Math.Abs(a.Y-b.Y)<=8&&Math.Abs(a.Width-b.Width)<=12&&Math.Abs(a.Height-b.Height)<=12;
    }
    internal static void Focus(WorkspaceWindow window,bool maximize){
      if(!window.Current())throw new InvalidOperationException("This application has closed.");
      ShowWindow(window.Handle,maximize?3:9);
      if(!SetForegroundWindow(window.Handle))throw new InvalidOperationException("Windows kept focus in the current application.");
    }
    internal static bool SameDisplay(IntPtr first,IntPtr second){return MonitorFromWindow(first,2)==MonitorFromWindow(second,2);}
  }
  internal sealed partial class Launcher {
    WorkspacePreset workspace=new WorkspacePreset();
    NativeWorkspace.Snapshot previousExternal,previousSecond;
    Rectangle previousSonus;
    bool workspaceActive,previousFullscreen;
    internal static readonly string[] WorkspacePages={"Sound Library","Sample Lab","Kit Generator","Sampler","Sample Transfer","Home","Firmware"};
    WorkspaceWindow[] WorkspaceWindows(){
      int session=Process.GetCurrentProcess().SessionId;
      var targets=apps.Where(a=>a.Installed).ToDictionarySafe(a=>a.Executable,a=>a.Name);
      if(Core.IsExecutable(Firmware.Live))targets[Firmware.Live]="FM-1 emulator";
      var list=new List<WorkspaceWindow>{new WorkspaceWindow{Name="Session Deck",Key="@SONUS",Handle=Handle,Pid=Process.GetCurrentProcess().Id}};
      foreach(var process in Process.GetProcesses()){
        using(process){
          try{
            if(process.SessionId!=session||!NativeWorkspace.Eligible(process.MainWindowHandle))continue;
            string path=process.MainModule.FileName,name;
            if(!targets.TryGetValue(path,out name))continue;
            list.Add(new WorkspaceWindow{Name=name,Key=path,Handle=process.MainWindowHandle,Pid=process.Id});
          }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
        }
      }
      return list.ToArray();
    }
    void WorkspacePage(){
      var windows=WorkspaceWindows();
      var left=Picker("First workspace window");left.Items.AddRange(windows.Select(w=>w.Name).ToArray());
      var right=Picker("Second workspace window");right.Items.AddRange(windows.Select(w=>w.Name).ToArray());
      left.SelectedIndex=Math.Max(0,Array.FindIndex(windows,w=>String.Equals(w.Key,workspace.Left,StringComparison.OrdinalIgnoreCase)));
      int saved=Array.FindIndex(windows,w=>String.Equals(w.Key,workspace.Right,StringComparison.OrdinalIgnoreCase));
      right.SelectedIndex=saved>=0?saved:windows.Length>1?1:0;
      var layouts=Picker("Workspace layout");
      layouts.Items.AddRange(new[]{"50 / 50 side by side","30 / 70 side by side","70 / 30 side by side","Vertical stack","Adjust divider"});
      layouts.SelectedIndex=workspace.Vertical?3:workspace.Percent==50?0:workspace.Percent==30?1:workspace.Percent==70?2:4;
      var view=Picker("Session Deck workspace mode");view.Items.AddRange(WorkspacePages.Select(SectionLabel).ToArray());view.SelectedIndex=Math.Max(0,Array.IndexOf(WorkspacePages,workspace.SonusPage));
      Line(windows.Length==1?"Launch an installed application from DAW Mode or Instrument Mode, then return here.":"Choose two visible windows. Close their dialogs and leave application fullscreen before splitting.");
      Func<WorkspacePreset> currentLayout=()=>new WorkspacePreset{Left=windows[left.SelectedIndex].Key,Right=windows[right.SelectedIndex].Key,
        SonusPage=WorkspacePages[view.SelectedIndex],Vertical=layouts.SelectedIndex==3||layouts.SelectedIndex==4&&workspace.Vertical,
        Percent=layouts.SelectedIndex==1?30:layouts.SelectedIndex==2?70:layouts.SelectedIndex==4?workspace.Percent:50};
      Actions(Do("Apply split",()=>ApplyWorkspace(currentLayout())),Do("Adjust divider",()=>{
        var percent=Number(25,75,workspace.Percent);var vertical=new CheckBox{Checked=workspace.Vertical};
        FormFields("Workspace divider",()=>{
          workspace.Percent=(int)percent.Value;workspace.Vertical=vertical.Checked;layouts.SelectedIndex=4;
        },FieldOf("First window share %",percent),FieldOf("Stack vertically",vertical));
      }),Do("Swap window positions",()=>{int a=left.SelectedIndex;left.SelectedIndex=right.SelectedIndex;right.SelectedIndex=a;}),
        Do("Maximize first",()=>MaximizeWorkspaceWindow(windows[left.SelectedIndex])),
        Do("Maximize second",()=>MaximizeWorkspaceWindow(windows[right.SelectedIndex])),
        Do("Restore previous",RestoreWorkspace),Do("Quick switch",()=>NativeWorkspace.Focus(windows[right.SelectedIndex],false)),
        Do("Return to Session Deck",()=>{ShowLauncher();Navigate(workspace.SonusPage);}),Do("Refresh open windows",()=>Navigate("Workspace")));
      Actions(Do("Workspace presets",()=>WorkspacePresets(currentLayout())),Do("Open DAW Mode",()=>Navigate("Studio")),Do("Open Sample Lab",()=>Navigate("Sound Library")));
    }
    void MaximizeWorkspaceWindow(WorkspaceWindow window){
      if(workspaceActive)RestoreWorkspace();
      if(window.Key=="@SONUS"){SetFullscreen(true,Screen.FromControl(this));Navigate(workspace.SonusPage);}
      else NativeWorkspace.Focus(window,true);
    }
    void ApplyWorkspace(WorkspacePreset preset){
      if(preset.Schema!=1||!WorkspacePages.Contains(preset.SonusPage))throw new InvalidDataException("Invalid workspace preset.");
      if(preset.SonusPage=="Sample Lab"&&labSelection==null)throw new InvalidOperationException("Open a sample in Sample Lab first.");
      var windows=WorkspaceWindows();
      var first=windows.FirstOrDefault(w=>String.Equals(w.Key,preset.Left,StringComparison.OrdinalIgnoreCase));
      var second=windows.FirstOrDefault(w=>String.Equals(w.Key,preset.Right,StringComparison.OrdinalIgnoreCase));
      if(first==null||second==null||first.Handle==second.Handle)throw new InvalidOperationException("Open and choose two distinct application windows.");
      if(!NativeWorkspace.SameDisplay(Handle,first.Handle)||!NativeWorkspace.SameDisplay(Handle,second.Handle))
        throw new InvalidOperationException("Move both windows to this display before splitting.");
      if(workspaceActive)RestoreWorkspace();
      var screen=Screen.FromControl(this);
      var target=NativeWorkspace.Split(screen.WorkingArea,preset.Percent,preset.Vertical);
      var selection=new[]{first,second};var rectangles=new[]{target.Item1,target.Item2};
      for(int i=0;i<2;i++){
        bool own=selection[i].Key=="@SONUS";
        if(own&&(rectangles[i].Width<MinimumSize.Width||rectangles[i].Height<MinimumSize.Height))
          throw new InvalidOperationException("Session Deck needs more space. Give it the larger side or stack vertically.");
        NativeWorkspace.CheckWindow(selection[i],rectangles[i],own);
      }
      previousSonus=Bounds;previousFullscreen=fullscreen;
      previousExternal=first.Key=="@SONUS"?null:new NativeWorkspace.Snapshot(first);
      previousSecond=second.Key=="@SONUS"?null:new NativeWorkspace.Snapshot(second);
      workspaceActive=true;
      try{
        for(int i=0;i<2;i++){
          if(selection[i].Key=="@SONUS"&&fullscreen)SetFullscreen(false,screen);
          NativeWorkspace.Move(selection[i],rectangles[i]);
        }
        workspace=preset;
        if(first.Key=="@SONUS"||second.Key=="@SONUS")Navigate(preset.SonusPage);
        else WindowState=FormWindowState.Minimized;
      }catch{RestoreWorkspace();throw;}
    }
    void RestoreWorkspace(){
      if(!workspaceActive)return;
      workspaceActive=false;
      Exception failure=null;
      try{if(previousExternal!=null)previousExternal.Restore();}catch(Exception error){failure=error;}
      try{if(previousSecond!=null)previousSecond.Restore();}catch(Exception error){failure=error;}
      previousExternal=previousSecond=null;
      SetFullscreen(previousFullscreen,Screen.FromRectangle(previousSonus));if(!previousFullscreen)Bounds=previousSonus;
      ShowLauncher();
      if(failure!=null)throw failure;
    }
    void WorkspacePresets(WorkspacePreset currentPreset){
      var name=Field("Library workspace");var operation=Options(new[]{"Save preset","Recall preset"},0);
      FormFields("Workspace presets",()=>{
        string path=Path.Combine(SampleStore.Root,"Workspaces",SampleStore.ValidName(name.Text.Trim())+".json");
        if(operation.SelectedIndex==0){
          if(File.Exists(path)&&!Confirm("Replace the saved workspace preset?"))return;
          SampleStore.SaveJson(path,currentPreset);message.Text="Workspace preset saved.";
        }else ApplyWorkspace(SampleStore.ReadJson<WorkspacePreset>(path));
      },FieldOf("Action",operation),FieldOf("Name",name));
    }
  }
  internal static class WorkspaceExtensions {
    internal static Dictionary<string,string> ToDictionarySafe(this IEnumerable<MusicApp> source,Func<MusicApp,string> key,Func<MusicApp,string> value){
      var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
      foreach(var app in source)result[key(app)]=value(app);
      return result;
    }
  }
}
