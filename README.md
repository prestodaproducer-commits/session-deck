![Session Deck Amber Showcase · reserved promotional artwork](https://prestodaproducer-commits.github.io/assets/branding/session-deck-amber-showcase.jpg)

# Session Deck · Beta 3

**1.1.0-beta.3 · Free public beta · [MIT](LICENSE) · Black Eclipse Software LLC**

> [!TIP]
> **[Session Deck community welcome](https://github.com/prestodaproducer-commits/session-deck/discussions/1)**
> Start with the pinned announcement for first steps, beta limits and community guidelines.

Session Deck is a free, open-source music production interface designed for Steam Deck running Windows, featuring integrated Sample Lab and customizable application management infrastructure.

**What changed in Beta 3** · Install, Repair and Create desktop return shortcut now use one Return to Session Deck shortcut. It opens the edition that last created or repaired it. Recognized older per-user return links are consolidated. Unrelated links stay in place.

Save projects, back up Data and quit earlier versions before installing. Beta 3 has its own Start entry and data folder. It shares one desktop shortcut, Return to Session Deck. Setup leaves previous installations and their data in place. Re-add sample folders and use copies of projects. For rollback, quit Beta 3 and open the earlier version from Start.

[Beta 3 release](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.3) · [Beta 2 archive](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.2) · [Earlier Beta 1 release](https://github.com/prestodaproducer-commits/prestodaproducer-commits.github.io/releases/tag/session-deck-v1.1.0-beta.1)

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

## Install the official version

Target hardware is Steam Deck LCD at 1280 × 800 with Windows 11 x64, working drivers, .NET Framework 4.8.x, desktop components and Windows SQLite. Check Windows eligibility and driver support before switching. The internal display is smaller than Microsoft's published requirement. Setup needs a writable user profile and about 10 MB plus space for downloads, projects, indexes and audio. Windows, licenses and accessories can cost extra.

1. [Review prerequisites and backups](https://prestodaproducer-commits.github.io/install.html). If you already have compatible Windows, keep it. [Restore SteamOS](https://prestodaproducer-commits.github.io/manual.html#steamos) only after a verified backup.
2. From [GitHub Releases](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.3), get the [official ZIP](https://github.com/prestodaproducer-commits/session-deck/releases/download/v1.1.0-beta.3/Session-Deck-Beta-3.zip) and [SHA256SUMS.txt](https://github.com/prestodaproducer-commits/session-deck/releases/download/v1.1.0-beta.3/SHA256SUMS.txt). Verify both the ZIP and extracted setup as described in [chapter F](https://prestodaproducer-commits.github.io/manual.html#install). **Unsigned installer.** Stop for mismatches, unknown publisher warnings or security concerns and contact support. Keep protections enabled.
3. Read the [MIT transition](TRANSITION.md). Run the verified setup from Installer. Start Session Deck Beta 3 (Public) and open Sample Lab → Library → Library locations. Setup supplies the interface, local catalogs, support libraries, documents and shortcuts. Supply your own audio, hosts and licenses.

The interface examples below were captured on Beta 1.

![Official Home showing navigation and shortcuts](https://prestodaproducer-commits.github.io/assets/session-deck-home.png)

![Integrated Sample Lab with a synthetic percussion example](https://prestodaproducer-commits.github.io/assets/session-deck-chop.png)

[User manual](https://prestodaproducer-commits.github.io/manual.html#home) · [Sample Lab](https://prestodaproducer-commits.github.io/manual.html#lab) · [PDF](https://prestodaproducer-commits.github.io/Session-Deck-Manual.pdf) · [Manual in Markdown](https://github.com/prestodaproducer-commits/prestodaproducer-commits.github.io/blob/main/MANUAL.md)

## Build an unofficial edition

Start from a clean checkout on Windows 11 x64 with PowerShell 7. From the repository root run the following. The build restores six pinned packages from NuGet.

```powershell
.\build\Build.ps1
.\tests\Smoke.ps1
```

Run **.\build\Package.ps1** after the tests to generate the portable ZIP, unsigned setup and SHA256SUMS.txt in **out/dist**. Use out/build/DeckMod.exe for local testing. The optional out/Unofficial-Setup.exe uses its own folder and Start entry and shares the desktop return link. Beta 3 retains the Beta 2 single-press correction. Community branding, isolated catalog selection, help and installer identity differ. No official executable is rebuilt by obtaining this source.

[Build and package](BUILD.md) · [Build and debug](docs/DEVELOPMENT.md) · [Modding examples](docs/MODDING.md) · [Branding](BRANDING.md) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md)

## Qualification and community

Historical Beta 1 results only. 223/310 functional and 2/19 physical cases passed. All 17 automated stages passed within scope. Controls, docks, scaling, removable storage, external audio, ASIO, sustained recording, MIDI and host compatibility remain partially verified. Production certification is on HOLD. The updater is disabled. Keep independent backups.

[Known limits](https://prestodaproducer-commits.github.io/manual.html#limits) · [Report a bug](https://github.com/prestodaproducer-commits/session-deck/issues/new?template=bug_report.yml) · [Request a feature](https://github.com/prestodaproducer-commits/session-deck/issues/new?template=feature_request.yml) · [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) · [Browse issues](https://github.com/prestodaproducer-commits/session-deck/issues) · [Roadmap](ROADMAP.md)

Copyright © 2026 Black Eclipse Software LLC. MIT covers eligible first-party software. Official branding is reserved. See [third-party notices](THIRD_PARTY_NOTICES.md) and [community conduct](CODE_OF_CONDUCT.md).
