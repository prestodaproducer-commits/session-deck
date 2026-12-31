![Session Deck • Home, plug-in discovery, FM-1 setup and Sample Lab • Black Eclipse Software LLC](https://prestodaproducer-commits.github.io/assets/branding/session-deck-readme.jpg)

# Build the community edition

**[Join the Session Deck Facebook group](https://www.facebook.com/groups/1400693771946377)** to share music, setups and tutorials, ask questions or suggest a workflow. Use [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) for technical help, modding and development.

[Build, test, rebrand and package from a clean checkout](../BUILD.md)

### What you are building

Session Deck 1.1.0-beta.5 uses C# and Windows Forms on .NET Framework 4.8, with Windows SQLite, Windows APIs and integrated Sample Lab. The source edition produces a working unofficial x64 launcher and a separate per-user installer. The preserved official download uses its original icon, name and help files. Do not use this build to repair an official installation.

Use Windows 11 x64 with .NET Framework 4.8.x and PowerShell 7, plus Git for contributions. Use a standard test account, short writable paths and a trusted, clean checkout. No signing certificate, IDE, API key or private environment variable is needed. Use [Microsoft PowerShell](https://github.com/PowerShell/PowerShell/releases), [Git for Windows](https://git-scm.com/download/win) and the [Session Deck repository](https://github.com/prestodaproducer-commits/session-deck).

### Restore, compile and test

1. Extract the MIT source snapshot into a short folder, or run **git clone https://github.com/prestodaproducer-commits/session-deck.git** and change to the session-deck folder. Use the source repository, not the separate website repository. Open PowerShell in the source folder containing LICENSE, build and src. Read the build scripts and manifest before running them.
2. Run the commands below one at a time. Use only trusted scripts allowed under your local policy. The first build requires NuGet access unless you supply a complete cache. Never disable Windows protections to fix a blocked build.

```powershell
.\build\Build.ps1
.\tests\Smoke.ps1
```

3. Build.ps1 uses Fetch.ps1 to download six pinned NuGet packages into .cache, checks their SHA-256 digests, checks four extracted DLLs and compiles with Roslyn 4.12.0 and the net48 reference assemblies 1.0.3. It embeds NAudio Core, Wasapi and Asio 2.2.1 and Microsoft.Win32.Registry 4.7.0. The original notices accompany them. Verify the package IDs, versions, paths and upstream licenses before changing any pin.
4. To build offline, provide the six original files under the exact File names from build/manifest.json in a trusted directory. Run **.\build\Build.ps1 -Cache C:\sd-cache** with your own directory. A digest mismatch stops the build. Check the upstream version and obtain a fresh trusted package. Never edit a hash merely to pass a failed check.
5. Expect hashes for **out/build/DeckMod.exe** and **out/Unofficial-Setup.exe**. Smoke.ps1 runs the handheld, Sample Lab and discovery fixtures, compares all 15 embedded setup resources against the build output, and invokes ReturnShortcut.ps1 to test the shared shortcut in both binaries. Expect five PASS lines. Run Package.ps1 separately to verify the ZIP and checksums. No physical device or installation is involved. Shorten the checkout and temporary folder if the old framework hits its path limit.
6. Close other launchers before running out/build/DeckMod.exe in your test account. Leave out/config, docs, notices and Guide.html alongside build. Keep personal audio outside the checkout. Use throwaway sample copies. Live controls can affect Windows, files, devices, shortcuts and external applications. The launcher is not a security sandbox.

### Debug and trace changes

Run **.\build\Build.ps1 -DebugSymbols** to create portable symbols. Attach a managed .NET Framework debugger to DeckMod.exe, set a breakpoint in Program.Main for startup or Launcher.Navigate for routing, and reproduce the smallest case. For startup debugging, launch the EXE under the debugger with its build folder as working directory. Inspect the exception and sanitized Data/launcher.log locally. Compare with an unchanged source build and rerun Smoke.ps1 after the fix.

Beta 3 shares the desktop return link across editions. Beta 2 added the native FM-1 keyboard correction and tests to the original public snapshot. That snapshot starts from tag v1.1.0-beta.1, commit 937ad26260012aa4d4e13a477a2259a5cbdd3def. It includes the 67 launcher source units and derives setup from public packaging revision 2. Differences include neutral artwork, unofficial metadata and window identities, local catalog priority, separate installer locations and a community help pointer. Historical identifiers remain for compatibility. The original provisioning wizard, vendor packages, private fixtures, personal data, official artwork and development history are outside the release. No byte-identical reproduction is claimed.


## Discovery and migration development

The partial Core in src/Discovery.cs combines catalog entries with Windows installation evidence. Keep the scan local, shallow and bounded. Plug-in architecture comes from PE headers. Never load a plug-in in the scanner. DiscoveryPage.cs combines results and exposes folder controls. LibraryUpdates.cs uses debounced local notifications as hints for the existing SQLite scanner. Keep Volume + Relative identity separate from the displayed path.

Migration.cs runs before the launcher or its database services open. It accepts supported earlier official public markers with data, verifies installed version metadata, prevents concurrent source launches, stages a separate snapshot and validates the database contract, projects and preferences. Backups use the same parent volume as Data. Never reuse an official marker or enumerate arbitrary forks automatically. When changing schemas, test old, new, corrupt and interrupted states before enabling import. Keep user paths, firmware, inventories, migration records, samples and profiles out of source control.

Run tests/Smoke.ps1 in a clean checkout. DiscoveryTests.cs uses temporary folders, synthetic registry values, a local Start shortcut fixture, PE samples, a mock runtime digest, synthetic .fwsc headers and disposable SQLite databases. It exercises migration, rollback, a failed commit and interrupted-start recovery. The fixture does not certify hardware or real firmware execution.
