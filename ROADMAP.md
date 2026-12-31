# Maintenance priorities

[Session Deck 1.1.0-beta.5](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.5) is available for [manual installation on Windows 11 x64](https://prestodaproducer-commits.github.io/install.html#download). Keep Betas 1–4 closed following the [earlier Defender detection](SECURITY.md). The current installer and launcher are unsigned. Keep Windows protections enabled and stop on a detection or block.

Session Deck brings independently installed DAWs, standalone apps, VST discovery, FM-1 emulation and integrated Sample Lab together on Steam Deck. [Manual](https://prestodaproducer-commits.github.io/manual.html) · [Modding guide](https://prestodaproducer-commits.github.io/modding.html) · [Report a bug](https://github.com/prestodaproducer-commits/session-deck/issues) · [Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions)

Production updates and unattended publication remain disabled. Work in progress includes authenticated release metadata, recovery after interrupted installation and independent qualification of the exact bytes being released. A passing community build alone cannot authorize official distribution.

Keep historical releases archived. Maintain the discovery and migration safeguards in Beta 4 and the shared desktop shortcut from Beta 3. Maintain the Beta 2 keyboard fix and integrated Sample Lab. Prioritize reproducible reports on controls, display scaling, removable media, external hosts, MIDI, ASIO and sustained recording. Improve documentation and synthetic regression coverage. No dates or hardware certification are promised.

## Maintainer release procedure

Triage issues, review rights and changes, test the affected workflow and run the clean build and smoke checks. Record results and unresolved limitations. Inspect resources, dependencies, notices, privacy and package contents. Assign a new semantic version or numbered prerelease, update changelog and release notes, and tag the reviewed commit. Keep official branding and publishing with Black Eclipse Software LLC.

Generate SHA-256 values with Get-FileHash for the final installer and archive. Publish uniquely named assets and SHA256SUMS.txt on a new GitHub release. Preserve historical tags, withdrawn drafts and rollback records. Check metadata first. Use the tracked downloader for necessary anonymous transfers, reconcile all attempts and compare hashes before updating links. Keep the previous qualified edition accessible unless containment is necessary. Never publish from untrusted pull requests. Keep production updating disabled.

The [release monitor](.github/workflows/hold-session-deck.yml) checks the source tag and release assets. It flags replacement IDs and size changes even when digests match. The repository owner can also use the workflow to withdraw the affected release after confirming a malware incident. An unsigned-publisher warning alone does not establish malware. Report suspected security incidents through the [security policy](SECURITY.md).
