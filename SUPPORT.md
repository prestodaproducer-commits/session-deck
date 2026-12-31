# Session Deck support

Check [current availability](https://prestodaproducer-commits.github.io/install.html) before using any installer. Keep Betas 1–4 closed. The following maintenance steps apply only to a qualified release.

**[Join the Session Deck Facebook group](https://www.facebook.com/groups/1400693771946377)** to share music, setups and tutorials, ask questions or suggest a workflow. Use [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) for technical help, modding and development.

[Help center](https://prestodaproducer-commits.github.io/support.html) · [Manual](https://prestodaproducer-commits.github.io/manual.html) · [Known issues](https://prestodaproducer-commits.github.io/manual.html#limits) · [Report a bug](https://github.com/prestodaproducer-commits/session-deck/issues/new?template=bug_report.yml) · [Suggest a feature](https://github.com/prestodaproducer-commits/session-deck/issues/new?template=feature_request.yml) · [Community questions](https://github.com/prestodaproducer-commits/session-deck/discussions/categories/help-and-troubleshooting) · [All discussions](https://github.com/prestodaproducer-commits/session-deck/discussions)

## Start with the symptom

### Setup fails or the launcher will not open
Check the checksum, fully extract to a short local path, check space and close all Beta 5 windows. Verify the platform, shortcut folders and .NET Framework. Policy blocks should be respected. Resolve a link conflict by preserving the old shortcut under a different name. If setup identifies an incompatible catalog, keep the existing installation intact. Do not replace system tools to force the install.

Open the public Start entry. Check the tray in case another copy is active. Use Repair for missing files. For persistent failures, back up Data, read launcher.log if present and follow Recovery. A missing program record or changed component calls for a verified reinstall, never an overwrite of your projects.

### Missing app, plug-in or sample
Use DAW Mode → Refresh discovery or register a trusted executable. For a plug-in, verify its format, folder and installed host. Dedicated tool buttons can be unavailable even when the vendor's standalone app works.

In Library, clear search, folder and filters, choose All locations and check exclusions and permissions. Reconnect the original drive. Choose the correct volume in storage preferences if needed. Use Library locations → Relink selected folder after a path change, then Refresh index. Allow indexing to finish. For a stalled scan try a small local PCM WAV folder, review permissions and shorten deep paths. Back up the database before restoration.

### Scrolling or keyboard trouble
Move the pointer or finger inside the results before scrolling. Use the inner thumb for rows and the far-right thumb for the page. Focus the list before directional navigation. Scroll the rail for more commands. Dismiss the touch keyboard or switch to fullscreen to expose a covered control.

### No sound, interrupted audio or missing MIDI
Lower volume before changing devices. Check Windows output, Sample Lab output, mute, master and preview gain. Close competing exclusive clients. Try shared WASAPI and a larger buffer. Confirm input and format in Record. If a port disappears, stop the route, reconnect, refresh devices and reselect both ports and channel. Check pad mappings. Use MIDI panic for stuck notes.

### Recovery, wallpaper and removal
For a failed save, keep the original and try Save As on local storage. Use the recovery file or a snapshot before starting new work. If the wallpaper was changed manually, reselect the previous image in Windows Personalization. If removal is blocked, quit via the tray, reopen the matching setup and choose Remove Beta 5. See Recovery for retained files.

### Windows and external hardware

For boot media, activation or model-specific drivers see [chapters A–E](https://prestodaproducer-commits.github.io/manual.html#start). Stop if Windows eligibility or the target disk is unclear. Never bypass a driver or security block. For scaling or touch trouble compare F11 with a larger window and a mouse. Check focus and mappings with a keyboard before changing controller settings. For external interfaces check USB power, vendor drivers, sample rate and ASIO buffer. Compare shared output with exclusive clients closed. Reconnect storage before relinking samples. These are diagnostic suggestions. Hardware support remains partial.

[Repair and backup](https://prestodaproducer-commits.github.io/manual.html#repair) · [Erase risks and SteamOS recovery](https://prestodaproducer-commits.github.io/manual.html#steamos)

Share sanitized steps only. Quick settings → Beta Feedback & Diagnostics saves a local report. Never upload a full report without review. Contact blackeclipsesoftware@gmail.com for private help. Report vulnerabilities under [SECURITY.md](SECURITY.md).


## Desktop shortcut

Install, Repair and Create desktop return shortcut now use one Return to Session Deck shortcut. It opens the edition that last created or repaired it. Recognized older per-user return links are consolidated. Unrelated links stay in place. Run **Repair Beta 5** if an old installer recreates its own link. Only the current user’s managed shortcuts are affected. Do not run a withdrawn edition, even if a Start entry remains.

## FM-1

FM-1 Native Mode now plays a note on the first press. Hold to sustain and release to stop. The last finger on a key ends its note. Rapid strikes retrigger, and canceled touches release the key. Classic Mode uses the external emulator’s own controls. The Native Mode tray requires a supported firmware and runtime combination.


## Discovery and previous installations

**Settings → Discovery & import** shows detected apps, instruments, plug-in candidates, libraries, storage, FM-1 and previous public installations. Choose Skip / open Home to bypass setup. To import later, choose Import on next start and restart normally. Import is optional and replaces the active destination as a whole. Keep independent backups.

[Import steps and recovery](docs/DISCOVERY.md). Share only sanitized errors. Never upload migration folders or software inventories.
