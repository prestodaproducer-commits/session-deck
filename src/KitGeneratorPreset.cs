// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Linq;

namespace Sonus {
  internal sealed class KitGeneratorPreset {
    internal const int Limit=4096;
    internal static readonly int[] PadCounts={4,8,16,32,64};
    internal string Name {get;private set;}
    internal int PadCount {get;private set;}
    internal int Seed {get;private set;}
    internal string Source {get;private set;}
    internal bool PreferDrums {get;private set;}
    internal bool PeakMatch {get;private set;}
    internal bool TrimEdges {get;private set;}

    internal static KitGeneratorPreset Parse(string json){
      var fields=PortableSettings.Fields(PortableSettings.Document(json,Limit),
        "schemaVersion","name","padCount","seed","source","preferDrums","peakMatch","trimEdges");
      object pads=PortableSettings.Field(fields,"padCount"),seed=PortableSettings.Field(fields,"seed");
      var source=PortableSettings.Field(fields,"source") as string;
      object preferDrums=PortableSettings.Field(fields,"preferDrums"),peakMatch=PortableSettings.Field(fields,"peakMatch"),
        trimEdges=PortableSettings.Field(fields,"trimEdges");
      if(!(pads is int)||!PadCounts.Contains((int)pads)||!(seed is int)||(int)seed<0||
        !new[]{"library","favorites","pinned"}.Contains(source)||!(preferDrums is bool)||!(peakMatch is bool)||!(trimEdges is bool))
        throw new InvalidDataException("Invalid kit generator preset. Use a supported pad count, seed, local library scope and processing flags.");
      return new KitGeneratorPreset{
        Name=PortableSettings.Label(PortableSettings.Field(fields,"name"),80,true).Trim(), PadCount=(int)pads,Seed=(int)seed,
        Source=source,PreferDrums=(bool)preferDrums,PeakMatch=(bool)peakMatch,TrimEdges=(bool)trimEdges
      };
    }
  }
}
