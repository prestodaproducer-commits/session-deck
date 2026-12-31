# Session Deck changelog

## 1.1.0-beta.5 · Corrective beta · 31 December 2026

- Verify the optional FM-1 catalog helper against reviewed revisions and hold verified inputs open during refresh. Added two checks for Windows file locking.
- Recognize Beta 4 backup data for optional migration. Keep the original and an independent backup. Never run a withdrawn edition to migrate.
- Align setup and application identity. The publisher build verifies freshly extracted tools. Releases remain unsigned and production updates stay disabled.
- [Beta 5](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.5) restores public downloads. All 95 checks passed. The [security report](SECURITY.md) describes the VM results and limitations. Check the [installation page](https://prestodaproducer-commits.github.io/install.html) for current availability.

## Earlier maintenance

**31 December 2026 · Beta downloads suspended.** Microsoft Defender flagged the Beta 4 launcher on Windows 11. The classifier rationale remains unknown. Betas 1–4 remain withdrawn. Do not run them or follow historical installation or rollback instructions below. Source and support remain available. See the [notice](https://prestodaproducer-commits.github.io/install.html#suspension) and [signing policy](SIGNING.md).

- **Maintenance** · Clarified source comments and formatting in selected support classes and corrected build, smoke-test and migration guidance. No intended application behavior, schema, branding or installer changes.

## 1.1.0-beta.4 · Discovery and optional migration · 30 December 2026

- **Added** · Optional first-run discovery finds supported music apps, plug-in candidates and verified FM-1 runtimes. Choose sample and firmware folders yourself. Import compatible settings, projects and the Library index from an earlier public beta with a recoverable backup.
- **Improved** · Install Center can associate a product with a trusted local executable. Custom instrument and plug-in folders supplement Windows registration records, Start shortcuts and standard paths. The scanner inspects candidates without loading plug-ins or launching discovered apps.
- **Sample Lab** · Explicit folder selection, debounced local file change notifications, unchanged-row handling, volume-aware reconnection and metadata-preserving observed renames. Keep using Relink for missing or ambiguous sources.
- **FM-1** · Choose an engine or runtime folder, reference .fwsc folders, inspect a package and explicitly activate it. The engine hash and Native Mode compatibility requirements remain unchanged.
- **Upgrade** · Save your work, back up Data and quit all editions. Beta 4 has its own folder and Start entry. On first launch choose a verified earlier public installation to import, or skip to start fresh. Import replaces the active Beta 4 data set after retaining the previous destination in MigrationBackups. External audio stays in place. Use Start to return to a prior edition.
- **Preserved** · The single desktop return link, single-press Native Mode controls and prior releases remain available.
- **Limits** · The installer is unsigned. Production certification remains on HOLD and the updater is disabled. Automated checks do not establish physical touch or audio performance. Hardware controls, docking, scaling, external interfaces, ASIO, MIDI, sustained recording, storage and third-party compatibility remain partially qualified.

[Release notes and checksums](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.4) · [Beta 3 archive](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.3) · [Import and recovery guide](docs/DISCOVERY.md)

## 1.1.0-beta.3 · One desktop return shortcut · 30 December 2026

- **Fixed** · Install, Repair and Create desktop return shortcut now use one Return to Session Deck shortcut. It opens the edition that last created or repaired it. Recognized older per-user return links are consolidated. Unrelated links stay in place. The Start menu keeps a separate entry for each version.
- **Upgrade** · Save projects, back up Data and quit earlier versions before installing. Beta 3 has its own Start entry and data folder. It shares one desktop shortcut, Return to Session Deck. Setup leaves previous installations and their data in place. Re-add sample folders and use copies of projects. For rollback, quit Beta 3 and open the earlier version from Start.
- **Compatibility** · Older setup programs can recreate their own links. Run Repair Beta 3 to consolidate them again. A conflicting, unrelated shortcut with the exact shared name must be moved first.
- **Tested** · Isolated Windows shortcut migration, repeated creation, repair, collision handling, data retention and rollback. FM-1 first press, hold, release, repeated notes, chords, cancellation and Sample Lab regression tests passed.
- **Limits** · The installer is unsigned. Production certification remains on HOLD and the updater is disabled. Automated checks do not establish physical touch or audio performance. Hardware controls, docking, scaling, external interfaces, ASIO, MIDI, sustained recording, storage and third-party compatibility remain partially qualified.

[Release and checksums](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.3) · [Previous Beta 2](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.2)

## 1.1.0-beta.2 · FM-1 single-press correction · 30 December 2026

- **Fixed** · FM-1 Native Mode now plays a note on the first press. Hold to sustain and release to stop. The last finger on a key ends its note. Rapid strikes retrigger, and canceled touches release the key. Classic Mode uses the external emulator’s own controls.
- **Installation** · Beta 2 uses a separate folder and shortcuts. Save projects, finish recordings, back up Data and close Beta 1 before launching Beta 2. Setup leaves Beta 1 intact and does not migrate your library or preferences. Use copies of projects and re-add sample folders. To return, close Beta 2 and open the Beta 1 shortcut.
- **Licensing** · The installer includes the MIT license for eligible first-party software and retains dependency notices. Official branding is reserved.
- **Verified in software** · First press, 200 ms hold, release, 12 repeated presses, overlapping contacts, chords, cancellation and mouse capture loss. Synthetic Sample Lab and isolated installer lifecycle checks passed. No new physical qualification.
- **Limits** · The installer is unsigned. Production certification remains on HOLD and the updater is disabled. Automated checks do not establish physical touch or audio performance. Hardware controls, docking, scaling, external interfaces, ASIO, MIDI, sustained recording, storage and third-party compatibility remain partially qualified.

[Release notes and checksums](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.2) · [Previous Beta 1](https://github.com/prestodaproducer-commits/prestodaproducer-commits.github.io/releases/tag/session-deck-v1.1.0-beta.1)

## Community and documentation

- **Community** · Opened six discussion categories and pinned the [Beta 1 welcome announcement](https://github.com/prestodaproducer-commits/session-deck/discussions/1). Added a clean preferences and empty library check, community ZIP packaging and SHA-256 generation.
- **Branding** · Published the approved Session Deck Amber Showcase across the website and guides. The original Beta 1 download is unchanged.

## Open-source transition · 1.1.0-beta.1-source.1 · After the original release

- **Documentation** · Expanded the guide from app setup to Windows prerequisites, verified backups, recovery and a ten-workspace Sample Lab walkthrough. Added printable and offline editions, support forms and the product page.
- **Modding** · Prepared an independent snapshot, community build instructions and regression checks. Eligible first-party software now uses MIT, superseding the earlier evaluation terms for that code. Reserved artwork stays separate. No change to Beta 1 binaries.

## 1.1.0-beta.1 · Public release · 30 December 2026

- **Added** · The per-user installer supplies Session Deck with integrated Sample Lab, offline help, two catalogs, shortcuts, integrity-aware repair and removal. It keeps user data after removal.
- **Changed** · Public packaging revision 2 incorporates the approved Black Eclipse Software LLC attribution, free proprietary evaluation terms and dependency notices. Public GitHub distribution includes a ZIP and separate SHA-256 list.
- **Removed from the public install** · No requirement for an earlier system deployment, account provisioning, automatic startup or wallpaper replacement. Optional third-party runtimes and package workers remain external.
- **Security** · Production updating stays disabled. Setup is unsigned. Verify both hashes and keep Windows protections active.
- **Known limitations** · 223/310 functional and 2/19 physical passes. The 17 automated stages passed within scope. Production certification remains on HOLD. See the full hardware, storage and application limits before relying on the beta.

## Beta 1 integration and qualification · 30 December 2026

- **Added** · Recording and audition controls, input handling, slice sequencing, project and mapping recovery, portable transfers and host exports were brought together for qualification.
- **Changed** · Integrated the checked launcher and retained the frozen Beta 1 source tag. Preserved the earlier installation and separate rollback materials.
- **Known limitations** · External audio, MIDI, sustained use, docks, scaling and controller behavior still need evidence. A public installer test on Windows does not establish fresh-install hardware acceptance.

## Library and Sample Lab · 29 December 2026

- **Fixed** · Separated result scrolling from the outer page. Short-window trials checked the visible row range and independent scrolling. Virtual rows and a separate folder browser support longer indexes.
- **Changed** · A single Home entry opens Sample Lab in Library. Record, Sample Editor, Chop, Warp, Sampler, Kit Generator, Projects, Export and Settings share that workspace.
- **Changed** · Preserved Home layout and navigation while adopting the amber waveform, warm gray panels and approved two-line caption.

## Transition from SONUS · Exact date unconfirmed

- **Changed** · Session Deck became the user-facing name. Preserved launcher discovery, navigation, Home organization, workspace controls and compatibility with legacy data names. Private candidate numbers do not designate separate public releases.

## 1.1.0-preview.4 · Private candidate · Date unconfirmed

- **Added** · Production session restore, favorites and recent ordering, portable references, saved split view and MIDI velocity shaping.
- **Fixed** · Settings scrolling and retry behavior for a private software queue. Historical provisioning and queue features do not describe the public package.

## 1.1.0-preview.3 · 30 November 2026

- **Changed** · Desktop return, tray and shortcut behavior, Windows startup controls, touch-keyboard guidance and deferred discovery.
- **Known limitations** · Managed repair and rollback used an isolated installation. Physical acceptance of fresh installation and post-update behavior remained open.

## 1.1.0-preview.2 · 29 November 2026

- **Added** · Local Beta Feedback & Diagnostics.
- **Fixed** · Empty searches could retain the previous Sound Library selection.

## 1.1.0-preview.1 · 29 November 2026

- **Added** · Central sample index, shared audition, editing recipes, variations, chops, warp, seeded kits, pads, controller profiles, workspace controls and WAV, SFZ and MIDI export.
- **Changed** · Separated selection from activation and widened page scrolling for handheld use.

## SONUS 1.0 · Private development · Date unconfirmed

- **Added** · Fullscreen Windows launcher, Home, application discovery and catalog, Audio & MIDI, installation profiles, rollback and integration with independently supplied FM-1 tools. Later handheld work added touch keyboard and controller bindings.

History follows the archived release ledger and preview changelog, branding and Library trials, Sample Lab integration records, frozen tag, qualification matrix and public packaging records. Private milestones describe development history only.
