// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System.Reflection;

[assembly: AssemblyTitle("Session Deck (Unofficial)")]
[assembly: AssemblyProduct("Session Deck (Unofficial)")]
[assembly: AssemblyFileVersion("1.1.0.14")]
[assembly: AssemblyInformationalVersion("1.1.0-beta.5")]


namespace Sonus {
  internal static class BuildIdentity {
    internal const string Version="1.1.0-beta.5";
    internal const string Name="Session Deck Beta 5 (Unofficial)";

  }
  internal sealed partial class Launcher {
    void AboutPage(){
      Heading("Session Deck (Unofficial)");
      Line(Brand.Caption,true);
      Line(BuildIdentity.Version+" · "+BuildIdentity.Name);
      Line("Unofficial development build for Steam Deck LCD. Custom Windows music-production environment with software FM-1 emulation.");
      Line("Independent project. Valve and M-VAVE do not sponsor or endorse Session Deck.");
      Actions(Do("User manual",()=>Core.Open(System.IO.Path.Combine(Core.BetaRoot,"Guide.html"))),Do("Sample Lab",()=>Navigate("Sound Library")));
    }
  }
}
