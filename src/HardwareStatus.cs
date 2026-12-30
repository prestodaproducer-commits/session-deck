// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sonus {
  internal static class HardwareStatus {
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, IntPtr settings);
    [StructLayout(LayoutKind.Sequential)]
    struct XInput { internal uint Packet; internal ushort Buttons; internal byte LT, RT; internal short X, Y, RX, RY; }
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index, out XInput input);

    static string Display(Screen screen) {
      string mode = "Windows mode unavailable";
      const int DevModeSize = 220;
      IntPtr data = Marshal.AllocHGlobal(DevModeSize);
      try {
        Marshal.Copy(new byte[DevModeSize], 0, data, DevModeSize);
        Marshal.WriteInt16(data, 68, DevModeSize);
        if (EnumDisplaySettings(screen.DeviceName, -1, data)) {
          int rotation = Marshal.ReadInt32(data, 84) * 90;
          int refresh = Marshal.ReadInt32(data, 184);
          mode = String.Format("orientation {0} degrees, {1} Hz", rotation, refresh);
        }
      } finally { Marshal.FreeHGlobal(data); }
      return screen.DeviceName + " " + screen.Bounds.Width + "x" + screen.Bounds.Height + ", " + mode +
        (screen.Primary ? " (primary)" : "");
    }
    internal static string Snapshot() {
      int digitizer = GetSystemMetrics(94);
      int[] controllers = Enumerable.Range(0, 4).Where(i => { XInput state; return XInputGetState((uint)i, out state) == 0; }).ToArray();
      return Core.Json.Serialize(new { Screens = Screen.AllScreens.Select(Display).ToArray(),
        TouchDigitizerFlags = digitizer, TouchReady = (digitizer & 128) != 0,
        MaximumTouchContacts = GetSystemMetrics(95), XInputSlots = controllers,
        Evidence = "Windows detection only. Physical touch, controls and display switching require interaction." });
    }
  }
}
