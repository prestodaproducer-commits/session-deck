**[Session Deck Beta 5 is available](https://prestodaproducer-commits.github.io/install.html#download)** · [Release and checksums](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.5) · [Qualification](SECURITY.md)

After a Defender detection in Beta 4, we suspended Betas 1–4. Keep them closed. The classifier rationale is unknown. Beta 5 passed 95 checks and protected VM installation and recovery tests. The test recorded no malware detection or quarantine. SmartScreen displayed an unknown-publisher warning. Both executables are unsigned. SHA-256 checks file integrity and cannot authenticate publisher identity. Stop at any block, detection, quarantine or uncertainty. Keep protections enabled. [Security history](https://prestodaproducer-commits.github.io/install.html#suspension)

[Unsigned release policy](https://github.com/prestodaproducer-commits/session-deck/blob/main/SIGNING.md) · [Privacy policy](https://github.com/prestodaproducer-commits/session-deck/blob/main/SIGNING.md#privacy-policy)

---

![Session Deck • Home, plug-in discovery, FM-1 setup and Sample Lab • Black Eclipse Software LLC](https://prestodaproducer-commits.github.io/assets/branding/session-deck-readme.jpg)

# Session Deck · Beta 5

**1.1.0-beta.5 · Unsigned public beta · [MIT](LICENSE) · Black Eclipse Software LLC**

> [!TIP]
> **[Session Deck community welcome](https://github.com/prestodaproducer-commits/session-deck/discussions/1)**
> Start with the pinned announcement for first steps, beta limits and community guidelines.

Session Deck is a free, open-source, unified music production interface designed for Steam Deck running Windows 11.

**All-in-one production for on the go — DAWs, Standalone, VSTs, FM-1, and more!**

Open an installed DAW from Home, or choose a standalone instrument in Instrument Mode. Pin a project, arrange windows in Workspace and switch to Windows with Desktop Mode. Use **Return to Session Deck** to come back.

- **Installation Center** • Browse Install Center for publisher links, locate a trusted program and refresh discovery.
- **Plug-ins** • Add search folders for VST2, VST3 and CLAP candidates. Load them in a compatible host.
- **FM-1** • Select a matching runtime and authorized firmware. Native Mode offers touchscreen keys for supported combinations. Classic Mode uses the external emulator.
- **Integrated Sample Lab** • Preview, record, edit, chop and warp audio. Map slices to pads, create kits and export your work.

Keep your own DAW. Windows, third-party apps, plug-ins, runtimes and firmware are separate. Discovery cannot guarantee compatibility.

[Download and verify Beta 5](https://prestodaproducer-commits.github.io/install.html#download) · [Tour the workspaces](https://prestodaproducer-commits.github.io/session-deck.html#screenshots) · [Read the manual](https://prestodaproducer-commits.github.io/manual.html)

**[Join the Session Deck Facebook group](https://www.facebook.com/groups/1400693771946377)** to share music, setups and tutorials, ask questions or suggest a workflow. Use [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) for technical help, modding and development.

**Introduced in Beta 4** · Optional first-run discovery finds supported music apps, plug-in candidates and verified FM-1 runtimes. Choose sample and firmware folders yourself. Import compatible settings, projects and the Library index from an earlier public beta with a recoverable backup.

[Discovery, import and rollback](docs/DISCOVERY.md)

Keep Betas 1–4 closed. Preserve the Data folder, MigrationBackups, personal projects and external audio. Use only a trusted backup for optional migration. Do not use a withdrawn build for rollback.

**Betas 1–4 are on hold. Do not install or run these versions.**

Launch your independently installed tools, pin favorite projects and switch windows. In Sample Lab, index your own samples, audition PCM WAVs, record, edit, chop and warp. Assign slices to pads, generate kits, save projects and snapshots, then export WAV, SFZ or MIDI.

[Website](https://prestodaproducer-commits.github.io/) · [Product](https://prestodaproducer-commits.github.io/session-deck.html) · [Release notes](https://prestodaproducer-commits.github.io/changelog.html) · [History](CHANGELOG.md) · [Support](SUPPORT.md)

> IMPORTANT — READ BEFORE INSTALLING
> 
> Session Deck requires a separately installed copy of Windows.
> 
> Replacing SteamOS with Windows through a clean installation can erase your Steam Deck's existing operating system, installed games, settings, local game saves and personal files.
> 
> Back up all important data before continuing.
> 
> Windows, SteamOS, drivers, firmware, DAWs, plugins and other third-party software are not included with Session Deck.
> 
> Session Deck itself does not format drives or install operating systems.
> 
> You can restore SteamOS using Valve's official recovery tools, but restoring SteamOS may also erase your Windows installation and associated data.

## Install Beta 5

Target hardware is Steam Deck LCD at 1280 × 800 with Windows 11 x64, working drivers, .NET Framework 4.8.x, desktop components and Windows SQLite. Check Windows eligibility and driver support before switching. The internal display is smaller than Microsoft's published requirement. Setup needs a writable user profile and about 10 MB plus space for downloads, projects, indexes and audio. Windows, licenses and accessories can cost extra.

1. [Review prerequisites and backups](https://prestodaproducer-commits.github.io/install.html). If you already have compatible Windows, keep it. [Restore SteamOS](https://prestodaproducer-commits.github.io/manual.html#steamos) only after a verified backup.
2. [Download the ZIP](https://github.com/prestodaproducer-commits/session-deck/releases/download/v1.1.0-beta.5/Session-Deck-Beta-5.zip) and [SHA256SUMS.txt](https://github.com/prestodaproducer-commits/session-deck/releases/download/v1.1.0-beta.5/SHA256SUMS.txt). Compare the ZIP and extracted setup hashes. Review the [build manifest](https://github.com/prestodaproducer-commits/session-deck/releases/download/v1.1.0-beta.5/build-manifest.json).
3. [Review licensing](TRANSITION.md) and read START-HERE.html. Use Installer/Session-Deck-Beta-5-Setup.exe, then open Session Deck Beta 5 (Public) from Start. Keep the installer for repair and removal.

## Inside Session Deck

These cropped views show the launcher on Steam Deck running Beta 1. Installed products vary. No hardware qualification or firmware execution is implied.

![DAW Mode on Steam Deck](https://prestodaproducer-commits.github.io/assets/deck-daws.jpg)

![Standalone selection on Steam Deck](https://prestodaproducer-commits.github.io/assets/deck-standalone.jpg)

![FM-1 package list on Steam Deck](https://prestodaproducer-commits.github.io/assets/deck-fm1.jpg)

Beta 4 on Windows shows the distinction between a standalone program and candidates for a host.

![Instrument Mode showing VST3 and CLAP candidates](https://prestodaproducer-commits.github.io/assets/session-deck-formats.png)

![Install Center showing location, launch and refresh controls](https://prestodaproducer-commits.github.io/assets/session-deck-installed.png)

[Explore Home, Workspace, Desktop Mode and Sample Lab](https://prestodaproducer-commits.github.io/session-deck.html#screenshots)

Sample Lab in a Beta 1 Windows test session

![Integrated Sample Lab with a synthetic percussion example](https://prestodaproducer-commits.github.io/assets/session-deck-chop.png)

[User manual](https://prestodaproducer-commits.github.io/manual.html#home) · [Sample Lab](https://prestodaproducer-commits.github.io/manual.html#lab) · [PDF](https://prestodaproducer-commits.github.io/Session-Deck-Manual.pdf) · [Manual in Markdown](https://github.com/prestodaproducer-commits/prestodaproducer-commits.github.io/blob/main/MANUAL.md)

## Build an unofficial edition

Start from a clean checkout on Windows 11 x64 with PowerShell 7. From the repository root run the following. The build restores six pinned packages from NuGet.

```powershell
.\build\Build.ps1
.\tests\Smoke.ps1
```

Run **.\build\Package.ps1** after the tests to generate the portable ZIP, unsigned setup and SHA256SUMS.txt in **out/dist**. Use out/build/DeckMod.exe for local testing. The optional out/Unofficial-Setup.exe uses its own folder and Start entry and shares the desktop return link. Beta 4 retains the Beta 2 single-press correction. Community branding, isolated catalog selection, help and installer identity differ. No official executable is rebuilt by obtaining this source.

[Build and package](BUILD.md) · [Build and debug](docs/DEVELOPMENT.md) · [Modding examples](docs/MODDING.md) · [Branding](BRANDING.md) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md)

## Qualification and community

Historical Beta 1 results only. 223/310 functional and 2/19 physical cases passed. All 17 automated stages passed within scope. Controls, docks, scaling, removable storage, external audio, ASIO, sustained recording, MIDI and host compatibility remain partially verified. Production certification is on HOLD. The updater is disabled. Keep independent backups.

[Known limits](https://prestodaproducer-commits.github.io/manual.html#limits) · [Report a bug](https://github.com/prestodaproducer-commits/session-deck/issues/new?template=bug_report.yml) · [Request a feature](https://github.com/prestodaproducer-commits/session-deck/issues/new?template=feature_request.yml) · [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) · [Browse issues](https://github.com/prestodaproducer-commits/session-deck/issues) · [Roadmap](ROADMAP.md)

Copyright © 2026 Black Eclipse Software LLC. MIT covers eligible first-party software. Official branding is reserved. See [third-party notices](THIRD_PARTY_NOTICES.md) and [community conduct](CODE_OF_CONDUCT.md).
