// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Diagnostics;

namespace Sonus {
  internal static class ConsoleHardware {
    internal static string ThermalZone() {
      try {
        var set=new PerformanceCounterCategory("Thermal Zone Information");
        foreach(string instance in set.GetInstanceNames()) {
          using(var counter=new PerformanceCounter(set.CategoryName,"High Precision Temperature",instance,true)) {
            float value=counter.NextValue()/10f-273.15f;
            if(value>=-20&&value<=120)return String.Format("{0:F0} °C · ACPI zone",value);
          }
        }
      } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {} catch(UnauthorizedAccessException) {}
      return "Unavailable";
    }
  }
}
