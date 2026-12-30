// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    sealed partial class FirmwareStrip {
      [StructLayout(LayoutKind.Sequential)]
      struct NativeRect {
        internal int Left,Top,Right,Bottom;
        internal NativeRect(int x,int y,int width,int height){Left=x;Top=y;Right=x+width;Bottom=y+height;}
      }
      [StructLayout(LayoutKind.Sequential)]
      struct Thumbnail {
        internal int Flags;
        internal NativeRect Destination,Source;
        internal byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] internal bool Visible;
        [MarshalAs(UnmanagedType.Bool)] internal bool ClientOnly;
      }
      [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr destination,IntPtr source,out IntPtr handle);
      [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr handle,ref Thumbnail properties);
      [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr handle);
      [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr handle,out NativeRect bounds);
      readonly Form zoomWindow=new InstrumentOverlay();
      IntPtr zoomHandle;
      bool zoom;
      Button zoomButton;
      string zoomDiagnostic;
      bool calibrated;

      void ToggleZoom(){zoom=!zoom;UpdateZoom();}
      void UpdateZoom(bool requireVisible=true){
        if(!zoom||!calibrated||(requireVisible&&!Visible)||target==IntPtr.Zero){HideZoom();return;}
        NativeRect client;
        if(!GetClientRect(target,out client)||client.Right<1||client.Bottom<1)return;
        double scale=Math.Min(client.Right/1280d,client.Bottom/820d);
        int image=(int)(480*scale);
        int size=Math.Min(Math.Min(panelBounds.Width-24,panelBounds.Height-20),(int)(image*1.65));
        if(size<=image){zoomDiagnostic="LCD source is already at the available size. "+client.Right+" × "+client.Bottom;HideZoom();return;}
        int px=(int)((client.Right-1280*scale)/2+370*scale);
        int py=(int)((client.Bottom-820*scale)/2+42*scale);
        HideZoom();
        zoomWindow.Bounds=new Rectangle(panelBounds.Left+(panelBounds.Width-size)/2,panelBounds.Top+5,size,size);
        zoomWindow.Show();
        int registered=DwmRegisterThumbnail(zoomWindow.Handle,target,out zoomHandle);
        if(registered==0) {
          var properties=new Thumbnail {Flags=0x1f,Destination=new NativeRect(0,0,size,size),
            Source=new NativeRect(px,py,image,image),Opacity=255,Visible=true,ClientOnly=true};
          int updated=DwmUpdateThumbnailProperties(zoomHandle,ref properties);
          if(updated==0){
            zoomDiagnostic="DWM";
            zoomButton.Text="Hide LCD zoom";
            return;
          }
          zoomDiagnostic="DWM update "+updated.ToString("X8");
          DwmUnregisterThumbnail(zoomHandle);
        } else zoomDiagnostic="DWM registration "+registered.ToString("X8");
        zoomHandle=IntPtr.Zero;
        HideZoom();
      }
      void HideZoom(){
        if(zoomHandle!=IntPtr.Zero){DwmUnregisterThumbnail(zoomHandle);zoomHandle=IntPtr.Zero;}
        if(zoomWindow.Visible)zoomWindow.Hide();
        if(zoomButton!=null)zoomButton.Text="LCD zoom";
      }
    }
  }
}
