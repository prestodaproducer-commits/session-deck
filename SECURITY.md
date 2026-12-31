# Security policy

**Do not install or run Betas 1–4.** Microsoft Defender detected Trojan:Win32/Wacatac.C!ml in the Beta 4 launcher. We have not established the cause. Keep protections enabled and do not restore quarantined files. See the [suspension notice](https://prestodaproducer-commits.github.io/install.html#suspension) and [unsigned release policy](SIGNING.md).

Beta 5 source, official releases 1.1.0-beta.4, 1.1.0-beta.3, 1.1.0-beta.2 and 1.1.0-beta.1 and current first-party source are in scope for reports. Historical previews are archived. Independent forks have their own maintainers. Report shared code issues here privately.

Use [Report a vulnerability](https://github.com/prestodaproducer-commits/session-deck/security) under Security. Otherwise email **blackeclipsesoftware@gmail.com** with the subject Session Deck security. Include the affected version or revision, official or fork status, environment, impact and a short safe reproduction using synthetic files. Remove keys, credentials, names, personal paths, licensed content and private projects. Do not open a public issue, upload a full diagnostic bundle or disclose details before coordinated review.

Maintainers assess impact, agree on safe reproduction and coordinate a fix and disclosure with the reporter. Keep Windows protections active. The withdrawn installers were unsigned. No replacement has been cleared. Stop for unexpected publisher information, blocked files or suspicious behavior. Automatic production updates remain disabled.


## Beta 5 qualification scope

On 31 December 2026 we tested the unsigned 1.1.0-beta.5 candidate in a clean Windows 11 x64 VM. [Beta 5](https://github.com/prestodaproducer-commits/session-deck/releases/tag/v1.1.0-beta.5) is available. Check the [official status page](https://prestodaproducer-commits.github.io/install.html) before installing. Keep Betas 1–4 closed.

We reproduced the affected Beta 4 launcher and installer from retained inputs. We found no specific compromised component. The reason for the Defender classification remains unknown. We reviewed six dependency packages, the compiler and reference inputs, embedded libraries, setup, the FM-1 helper and process behavior. There has been no false-positive determination.

The Beta 5 publisher revision is `7da1a5ccba6045a7832da2863966b25b86b43bdc`. That private build includes approved artwork and help. The corresponding public MIT source builds the unofficial edition with separate branding. Neither edition authenticates the publisher with a certificate. See [build instructions](BUILD.md) and [release integrity](SIGNING.md).

Windows 11 build 26300 with Defender engine 1.1.26110.12 and intelligence 1.469.53.0 recorded no threats or quarantine during the test. Scans covered the ZIP, extraction, setup, installation and execution. SmartScreen showed an unknown-publisher reputation prompt. A one-time decision was authorized only in the isolated lab. We left protections enabled. Stop at a block, detection, quarantine or doubt about origin.

The standard user installed, launched, repaired, removed, reinstalled and relaunched after reboot. All 95 checks passed. Synthetic data survived import, removal and reinstall. We found no unexplained process, startup, file or network behavior within the sampled windows. External apps and plug-in discovery used fixtures. FM-1 tests covered discovery, input handling and refusal without a verified engine. Real firmware playback, physical controls and audio quality were outside this run. These findings are specific to the reviewed files and environment.
