![Session Deck • Home, plug-in discovery, FM-1 setup and Sample Lab • Black Eclipse Software LLC](https://prestodaproducer-commits.github.io/assets/branding/session-deck-readme.jpg)

# Build the community edition

**[Join the Session Deck Facebook group](https://www.facebook.com/groups/1400693771946377)** to share music, setups and tutorials, ask questions or suggest a workflow. Use [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) for technical help, modding and development.

[Build, test, rebrand and package from a clean checkout](../BUILD.md)

## What you are building

Session Deck 1.1.0-beta.4 uses C# and Windows Forms on .NET Framework 4.8, with Windows SQLite, Windows APIs and integrated Sample Lab. The source edition produces a working unofficial x64 launcher and a separate per-user installer. The preserved official download uses its original icon, name and help files. Do not use this build to repair an official installation.

Use Windows 11 x64 with .NET Framework 4.8.x and PowerShell 7, plus Git for contributions. Use a standard test account, short writable paths and a trusted, clean checkout. No signing certificate, IDE, API key or private environment variable is needed. Use [Microsoft PowerShell](https://github.com/PowerShell/PowerShell/releases), [Git for Windows](https://git-scm.com/download/win) and the [Session Deck repository](https://github.com/prestodaproducer-commits/session-deck).

## Restore, compile and test

1. Extract the MIT source snapshot into a short folder, or run **git clone https://github.com/prestodaproducer-commits/session-deck.git** and change to the session-deck folder. The automatic website archives on GitHub contain the site. Open PowerShell in the source folder containing LICENSE, build and src. Read the build scripts and manifest before running them.
2. Run the following commands one at a time. Use only trusted scripts allowed under your local policy. The first build requires NuGet access unless you supply a complete cache. Never disable Windows protections to fix a blocked build.

```powershell
.\build\Build.ps1
.\tests\Smoke.ps1
```

3. Build.ps1 uses Fetch.ps1 to download six pinned NuGet packages into .cache, checks their SHA-256 digests, checks four extracted DLLs and compiles with Roslyn 4.12.0 and the net48 reference assemblies 1.0.3. It embeds NAudio Core, Wasapi and Asio 2.2.1 and Microsoft.Win32.Registry 4.7.0. The original notices accompany them. Verify the package IDs, versions, paths and upstream licenses before changing any pin.
4. To build offline, provide the six original files under the exact File names from build/manifest.json in a trusted directory. Run **.\build\Build.ps1 -Cache C:\sd-cache** with your own directory. A digest mismatch stops the build. Check the upstream version and obtain a fresh trusted package. Never edit a hash merely to pass a failed check.
5. Check the hashes printed for **out/build/DeckMod.exe** and **out/Unofficial-Setup.exe**. Expect the [five smoke checks](../BUILD.md#first-run-and-empty-library) to pass. If the .NET Framework path limit interrupts a test, shorten the checkout and temporary directory paths.
6. Close other launchers before running out/build/DeckMod.exe in your test account. Leave out/config, docs, notices and Guide.html alongside build. Keep personal audio outside the checkout. Use throwaway sample copies. Live controls can affect Windows, files, devices, shortcuts and external applications. The launcher is not a security sandbox.

## Debug and trace changes

Run **.\build\Build.ps1 -DebugSymbols** to create portable symbols. Attach a managed .NET Framework debugger to DeckMod.exe, set a breakpoint in Program.Main for startup or Launcher.Navigate for routing, and reproduce the smallest case. For startup debugging, launch the EXE under the debugger with its build folder as working directory. Inspect the exception and sanitized Data/launcher.log locally. Compare with an unchanged source build and rerun Smoke.ps1 after the fix.

## Where to start a change

The launcher and Sample Lab compile into one executable. The Launcher, Core and LibraryIndex partial classes span several files. Follow callers across files before changing a method that appears local to a page.

| Area | Entry points | Invariant to check |
| --- | --- | --- |
| Startup and preferences | [Launcher](../src/Launcher.cs), [Core](../src/Core.cs), [Migration](../src/Migration.cs) | Startup recovery finishes before the launcher opens its database. Existing preferences and earlier backups must remain readable. |
| Discovery and FM-1 | [Discovery](../src/Discovery.cs), [Firmware](../src/Firmware.cs), [Discovery tests](../src/DiscoveryTests.cs) | Candidate discovery must avoid loading external binaries. Runtime verification is separate. |
| Sample Lab | [Workspace](../src/LabShell.cs), [Editor](../src/SampleLab.cs), [Validation](../src/SampleValidation.cs) | Check edit recovery, cancellation and export with disposable audio. |
| Library | [Index](../src/LibraryIndex.cs), [Updates](../src/LibraryUpdates.cs), [Results](../src/SampleResults.cs) | Keep annotations across rescans and ignore results for superseded scroll requests. |
| Packaging | [Build](../build/Build.ps1), [Setup](../build/Setup.cs), [Return shortcut](../src/ReturnShortcut.cs) | Preserve resource order and ownership checks. Start entries identify editions. The per-user desktop link is shared. |

## Discovery and migration development

See [discovery limits, import rules and regression fixtures](DISCOVERY.md#discovery-and-migration-development) before changing path handling or database schemas. Keep inventories, samples and migration records out of commits.

## Edition history

The community build uses neutral artwork, separate metadata and install paths, local catalog priority and a community help pointer. Legacy identifiers preserve compatibility. The first source snapshot derived from the frozen Beta 1 code and packaging revision 2. See the [changelog](../CHANGELOG.md) for subsequent fixes and the [MIT transition](../TRANSITION.md) for the licensing history. The community source excludes official artwork, vendor packages, the original provisioning wizard and private fixtures.
