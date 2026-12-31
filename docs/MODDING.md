![Session Deck • Home, plug-in discovery, FM-1 setup and Sample Lab • Black Eclipse Software LLC](https://prestodaproducer-commits.github.io/assets/branding/session-deck-readme.jpg)

# Modify the interface and Sample Lab

**[Beta 5 is available. Review the security history](https://prestodaproducer-commits.github.io/install.html#suspension).** Keep Betas 1–4 closed. Use isolated test data and a separate unofficial build identity for development. Never reuse withdrawn executables or present a community build as an approved replacement. Preserve the shared ReturnShortcut.cs ownership checks. Test shortcut changes only with redirected fixture folders.

**[Join the Session Deck Facebook group](https://www.facebook.com/groups/1400693771946377)** to share music, setups and tutorials, ask questions or suggest a workflow. Use [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) for technical help, modding and development.

[Build, test, rebrand and package from a clean checkout](../BUILD.md)

### Follow a launch from the first click

- **Launcher.cs** contains Program.Main and the partial Launcher form. Follow Navigate to see section dispatch and Lab routing. Home.cs, HomeCarousel.cs and HomeEditing.cs handle rows, focus, favorites and shortcuts. Sections.cs builds application pages and LaunchApp handles the selected tile.
- **Core.cs** defines Preferences and MusicApp. Core.Discover reads config/applications.json, looks for installed programs, merges supported catalog results and valid registered paths, then returns choices. A missing executable leaves an unavailable entry that can lead to Install Center. SoftwareCatalog.cs handles the separate software-catalog.json metadata and publisher links. No worker or third-party installer ships here.
- **Preferences** live under Data beside build. Fullscreen, ReduceMotion, PollMilliseconds, Vst2, Favorites, Applications, Libraries, LabBackend and PreviewVolume are examples. Prefer the UI to editing preferences.json. Exit before backing up or restoring that file. Never commit personal settings or raw library databases.

### Three verified edits

Use a separate branch and keep a clean copy for comparison. These three edits were built together and passed the fixture checks. The color and title were also read from the compiled assembly. No physical display testing is implied.

1. **Theme.** In src/ConsoleDesign.cs find Theme.Amber and change Color.FromArgb(237,96,0) to Color.FromArgb(0,125,140). Rebuild and check the accent. Review contrast against Canvas and Surface and inspect focused controls. Cyan and Blue also supply text colors.
2. **Title.** In src/BuildIdentity.cs change the Name constant from Session Deck Beta 5 (Unofficial) to Studio Test (Unofficial). Rebuild to change the main window and tray label. For a distributed fork also customize the assembly title, product and About heading there. Keep the version and authorship accurate.
3. **Badge.** In src/Brand.cs change DrawRectangle(p,11,11,14,14) to DrawEllipse(p,11,11,14,14). The neutral MIT symbol becomes a ring inside a circle. Symbol draws in a 36-unit square. Review both compact and wide labels in Draw. The caption layout splits at DAWs, so update the split logic if that word changes.

### Personalize the package

Brand.LoadIcon reads the executable icon. Provide an original multi-size ICO and add an explicit /win32icon argument to each desired compiler invocation in Build.ps1. The default build requires no external logo. Setup.cs controls Product, Channel, assembly metadata, window title, LocalApplicationData subfolder and the Start name. ReturnShortcut.cs defines the shared desktop name and recognizes prior editions. For an independently branded fork isolate those names, paths and tests. Give your fork unique values, package marker, launcher mutex and window messages. Keep Setup and Launcher.cs synchronized. If changing the EXE name update the build, smoke check and Files array together. Confirm installation and removal only in a disposable profile before distributing your own package. Wallpaper stays a user choice under Windows Personalization.

### Add or adjust an application

For one local program choose DAW Mode → Register application or Instrument Mode → Register standalone instrument. Select a trusted EXE and refresh discovery. For a shared catalog change, copy a similar object in config/applications.json. Replace Name, Publisher and Source with verified vendor details, set Extensions to the applicable project extension and leave unused Content and Plugins arrays empty. Use valid JSON and avoid hard-coded account paths. Generic name matching uses the executable stem, ignoring case. A few applications have explicit rules in Core.Matches. Review collisions before changing an existing name. Check behavior when absent as well as present. Catalog links must never supply keys or vendor files.

### Add a control using the existing structure

Start with a related button in Sections.cs. Trace the action to its handler and existing navigation target. Reuse the control factories and focus order. For a new section wire its visible label, selection, Navigate branch and back path together. Preserve scroll position, keyboard focus, compact layouts and cancellation. Update instructions and exercise empty selections and missing files. There is no external plug-in API for launcher UI.

### Inside Sample Lab

LabShell.cs connects Library, Record, Sample Editor, Chop, Warp, Sampler, Kit Generator, Projects, Export and Settings. LibraryIndex.cs and LibrarySql.cs maintain scan and index state. LibraryStorage.cs handles locations. SampleResults.cs owns virtual results. PreviewWaveCache.cs and SamplePreview.cs serve display and audition. Keep list scrolling independent of the outer page. Test empty, long and filtered lists plus reconnect and relink behavior.

Follow RecordPage.cs, LabCapture.cs and TakeRecovery.cs for capture and recovery. SampleRecipes.cs, EditState.cs and SampleDsp.cs describe edits. SamplerPage.cs, SamplerAudio.cs and KitGeneratorPreset.cs manage pads and kits. LabProject.cs and ProjectPageLab.cs handle saved state. SliceExport.cs and KitInterchange.cs cover exchange. Extend SampleValidation.cs with synthetic input for changes to processing. Preserve originals and verify round trips, cancellation, unavailable devices and previous preferences.

### Share a change or return to the official release

Run **.\build\Build.ps1** and **.\tests\Smoke.ps1**. Check the diff, remove personal paths and use original test material. Submit a focused patch through the contribution route, with reproduction steps and test scope. MIT permits commercial and noncommercial forks, closed modifications and redistributed builds. Include the copyright and MIT permission notice with copies or substantial portions. Retain all applicable third-party notices. Keep official artwork separate and identify the independent publisher. Ship only intended outputs, never the entire working folder or caches.

To return, save projects separately and exit the mod. If installed, remove it with its matching unofficial setup. Preserve its Data directory. Start the official edition from Start and choose Create desktop return shortcut in Desktop Mode or reinstall using [chapter F](https://prestodaproducer-commits.github.io/manual.html#install). Restore only a verified, compatible official backup as described in [chapter J](https://prestodaproducer-commits.github.io/manual.html#repair). Avoid overwriting official settings with fork data.


## Discovery and migration development

The partial Core in src/Discovery.cs combines catalog entries with Windows installation evidence. Keep the scan local, shallow and bounded. Plug-in architecture comes from PE headers. Never load a plug-in in the scanner. DiscoveryPage.cs combines results and exposes folder controls. LibraryUpdates.cs uses debounced local notifications as hints for the existing SQLite scanner. Keep Volume + Relative identity separate from the displayed path.

Migration.cs runs before the launcher or its database services open. It accepts supported earlier official public markers with data, verifies installed version metadata, prevents concurrent source launches, stages a separate snapshot and validates the database contract, projects and preferences. Backups use the same parent volume as Data. Never reuse an official marker or enumerate arbitrary forks automatically. When changing schemas, test old, new, corrupt and interrupted states before enabling import. Keep user paths, firmware, inventories, migration records, samples and profiles out of source control.

Run tests/Smoke.ps1 in a clean checkout. DiscoveryTests.cs uses temporary folders, synthetic registry values, a local Start shortcut fixture, PE samples, a mock runtime digest, synthetic .fwsc headers and disposable SQLite databases. It exercises migration, rollback, a failed commit and interrupted-start recovery. The fixture does not certify hardware or real firmware execution.

[Discovery limits and installer recovery](DISCOVERY.md)
