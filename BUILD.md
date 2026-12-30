![Session Deck • Home, plug-in discovery, FM-1 setup and Sample Lab • Black Eclipse Software LLC](https://prestodaproducer-commits.github.io/assets/branding/session-deck-readme.jpg)

# Build and package an unofficial edition

**[Join the Session Deck Facebook group](https://www.facebook.com/groups/1400693771946377)** to share music, setups and tutorials, ask questions or suggest a workflow. Use [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) for technical help, modding and development.

These commands apply to the current **main** branch. The historical source snapshot predates the ZIP script. The launcher includes all ten Sample Lab workspaces. One compiler invocation builds both. The official installers stay separate.

## Start on Windows

Use a licensed Windows 11 x64 system, a standard test account, a short writable directory and [PowerShell 7 x64](https://github.com/PowerShell/PowerShell/releases). Install [Git for Windows](https://git-scm.com/download/win) or extract a [public main ZIP](https://github.com/prestodaproducer-commits/session-deck/archive/refs/heads/main.zip). Use the built-in [Windows .NET Framework 4.8 family](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net481), Windows Forms and Windows SQLite. The verification machine ran Windows build 26300, PowerShell 7.7.0, Git 2.55.0.windows.5 and Framework release key 534296. These are observed versions, not minimums.

A text editor is enough. No Visual Studio, separate .NET SDK, private feed, activation token, signing certificate, DAW, driver package or bundled sample library is required. Read scripts before running them and follow local security policies.

~~~powershell
git clone https://github.com/prestodaproducer-commits/session-deck.git
Set-Location session-deck
.\build\Build.ps1 -DebugSymbols
.\tests\Smoke.ps1
~~~

**Restore is automatic.** The [manifest](build/manifest.json) pins public HTTPS URLs and SHA-256 values. Fetch.ps1 fills the local .cache directory. Build.ps1 verifies the packages and four runtime DLLs, then uses the following dependencies.

| Package | Version | Purpose |
|---|---|---|
| Microsoft.Net.Compilers.Toolset | 4.12.0 | Roslyn C# compiler for the launcher and setup |
| Microsoft.NETFramework.ReferenceAssemblies.net48 | 1.0.3 | Framework compile-time API references |
| NAudio.Core | 2.2.1 | Audio formats and audio processing |
| NAudio.Wasapi | 2.2.1 | Windows audio endpoints and streams |
| NAudio.Asio | 2.2.1 | ASIO integration for independently installed drivers |
| Microsoft.Win32.Registry | 4.7.0 | Windows registry access |

See [licenses](THIRD_PARTY_NOTICES.md) and [offline restore and debugging](docs/DEVELOPMENT.md). Compilers and framework references stay out of the package. Development mode produces portable symbols. The normal build uses optimization.

## First run and empty library

A successful [Smoke.ps1](tests/Smoke.ps1) run prints five PASS lines. The first three run the compiled launcher. The last two check the installer payload and the shared desktop link.

| Check | What it verifies |
| --- | --- |
| Handheld | Touch input, button chords, FM-1 note transitions and saved preferences |
| Sample Lab | Fresh settings, an empty SQLite library, scanning, editing, recovery and export with synthetic data |
| Discovery | Application and plug-in candidates, firmware headers, import, reconnection and rollback |
| Installer | All 15 embedded resources match the build output |
| Return shortcut | Both compiled copies replace a legacy link on a temporary desktop |

The tests run without installing the app. The [shortcut check](tests/ReturnShortcut.ps1) uses Windows PowerShell and WScript.Shell. Keep interactive device and third-party tests separate. For example, `--test-home` can start a DAW and an FM-1 runtime.

To open the interactive app, launch **out/build/DeckMod.exe** in your test profile. Keep its parent directory intact. The initial run uses the Preferences constructor in src/Core.cs. Saving writes out/Data/preferences.json. A minimal configuration example is an empty JSON object ({}). The supplied catalogs live in config. No configuration file is needed to start.

**Sample Lab → Library** opens out/Data/SampleLab/library.sqlite. LibraryIndex.Open in src/LibraryIndex.cs creates schema 1 on a blank database, reuses version 1 and rejects unknown versions. The optional [import from earlier public betas](docs/DISCOVERY.md#import-an-earlier-public-beta) validates the existing schema before replacing the destination data. Select **Library locations → Add folder(s)**, choose your own disposable WAV copies and use **Refresh index**. Never ship Data. Back up projects, audio and personal settings separately before cleanup. Close the launcher before building again.

## Release and distribution

From the checkout root run the following once per clean output directory.

~~~powershell
.\build\Build.ps1
.\tests\Smoke.ps1
.\build\Package.ps1
Get-FileHash .\out\dist\DeckMod-x64.zip, .\out\dist\Unofficial-Setup.exe -Algorithm SHA256
~~~

Compare both values with **out/dist/SHA256SUMS.txt**. The script reads the 15 embedded installer files, writes **out/dist/DeckMod-x64.zip**, reopens the ZIP and compares every file against the local build. Extract it to a new writable folder and launch **build/DeckMod.exe**. For per-user installation, the separate **out/dist/Unofficial-Setup.exe** is unsigned. Keep Windows protections on. Verify your own installer in a disposable profile before offering it. The smoke suite does not perform installation.

If packaging stops, withhold the outputs. Back up user files and move the previous out/dist aside before retrying. A fresh checkout is the simplest clean build. Keep the six verified packages for offline use if needed. Shorten the checkout or temporary path for legacy path errors. For a hash error, obtain a verified fresh archive from the listed upstream. Never weaken a digest check. Check for open executables if output files are locked.

## Make and verify a distinct fork

Try this example once on a fresh, disposable clone **before** creating out/dist. It changes the title, ring badge, accent, setup metadata, ownership marker, install folder and launcher identifiers. Replace example names with your own before sharing. Retain the original copyright and all notices.

~~~powershell
$edits = @{
  'src/BuildIdentity.cs' = @{'Session Deck Beta 4 (Unofficial)'='Studio Test (Unofficial)'; 'Session Deck (Unofficial)'='Studio Test (Unofficial)'}
  'src/ConsoleDesign.cs' = @{'Color.FromArgb(237,96,0)'='Color.FromArgb(0,125,140)'}
  'src/Brand.cs' = @{'DrawRectangle(p,11,11,14,14)'='DrawEllipse(p,11,11,14,14)'}
  'src/Launcher.cs' = @{'SessionDeck.ModBeta4'='StudioTest.ModBeta4'}
  'build/ModPackage.txt' = @{'Session Deck Beta 4'='Studio Test Beta 4'}
  'build/Setup.cs' = @{'SessionDeck.ModBeta4'='StudioTest.ModBeta4'; 'Install Session Deck with'='Install Studio Test with'; 'Session Deck Mod Beta 4'='Studio Test'; 'Unofficial local build'='Studio Test contributors'; 'SessionDeck-Beta4-Mod'='StudioTest-Beta4'}
}
foreach($file in $edits.Keys){
    $code = Get-Content -LiteralPath $file -Raw
    foreach($key in $edits[$file].Keys){
        if(!$code.Contains($key)){throw "Review $file before editing"}
        $code = $code.Replace($key,$edits[$file][$key])
    }
    Set-Content -LiteralPath $file -Value $code -NoNewline -Encoding utf8
}
.\build\Build.ps1
.\tests\Smoke.ps1
.\build\Package.ps1
~~~

Check that the compiled product is Studio Test (Unofficial) and setup identifies Studio Test. The neutral art in src/Brand.cs is MIT licensed. See [modding](docs/MODDING.md) for original icons, themes, shortcut names and wallpaper. Set your version in src/BuildIdentity.cs and build/Setup.cs. Keep AssemblyFileVersion numeric and use AssemblyInformationalVersion for the human-readable version. Product and Channel determine the Start entry. The shared desktop name lives in src/ReturnShortcut.cs. For a separate product, also isolate the migration rules and update tests/ReturnShortcut.ps1 to match your own name and paths. Use a distinct publisher. No official image is read by the build.

Share the verified ZIP or optional installer with its matching checksum, copyright, [MIT terms](LICENSE) and dependency notices. Publish under your own account with accurate version and test scope. Respect [reserved artwork](BRANDING.md). Never upload a working directory, test reports containing local paths or an official signature. The build is independently repeatable. Exact reproduction of official binaries or identical ZIP timestamps is not claimed.


[Discovery, safe migration and automated test notes](docs/DISCOVERY.md)
