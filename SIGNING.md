# Release integrity and unsigned builds

**Public beta downloads remain suspended. Do not install or run Betas 1–4.** Microsoft Defender flagged the Beta 4 launcher during Windows 11 testing. The cause remains unresolved. Follow the [current status](https://prestodaproducer-commits.github.io/install.html) and keep security protections enabled.

Black Eclipse Software LLC maintains Session Deck, including Sample Lab. Session Deck is free and MIT-licensed. Our releases are unsigned. We do not claim a trusted Authenticode publisher identity. SignPath Foundation declined the application. Signing and Microsoft Store certification are not prerequisites for direct distribution.

## Checking a release

Use only a qualified release linked by the official site and [GitHub](https://github.com/prestodaproducer-commits/session-deck/releases). Compare the ZIP and extracted installer with the published SHA-256 values. Check the source revision, build manifest, component versions and documented test scope. A matching digest checks file integrity against that reference. Neither a checksum nor public source authenticates the publisher. The [community build](BUILD.md) has a distinct identity and excludes official artwork.

Windows may report an unknown publisher or a SmartScreen reputation warning. Neither establishes a malware finding. An installation error can also reflect unsupported system requirements. Stop if Windows blocks a file, Defender reports a threat, a file is quarantined, hashes differ or origin is uncertain. Never disable security, override a block, add exclusions or restore quarantined files. [Report concerns privately](SECURITY.md).

## Release requirements

Review source, build tools, pinned dependencies, licenses, embedded resources and changes from the affected build. Freeze the package and verify the same bytes on a clean protected Windows 11 system. Require scans before and after execution, runtime review, standard-user installation, repair, migration, recovery, removal, data preservation and regression checks. A clean scan alone cannot resolve a detection. Withhold affected binaries on detection, quarantine, unexplained suspicious behavior, a security block or incomplete evidence. Keep earlier affected builds restricted. Automatic production updates remain disabled.

## Privacy policy

Session Deck stores settings, library indexes, projects and diagnostics locally. Discovery can inspect installed programs, shortcuts and configured folders. Sample Lab works with files you choose. The reviewed launcher has no built-in telemetry or automatic application download service. Do not post private paths, projects, credentials or samples in public support channels.

User-requested links, network locations, external programs and optional firmware catalog refreshes can use the network. Those services receive connection information and apply their own policies. The optional firmware helper can request catalog data and files from The Firmware Hub and upstream hosts. Windows security services follow your system settings. GitHub hosts the project and serves its documentation under the [GitHub privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement). Community participation is optional. [Discord](https://discord.com/privacy) and [Facebook](https://www.facebook.com/privacy/policy/) have their own privacy policies.

See the [security notice](https://prestodaproducer-commits.github.io/install.html#suspension) and [security reporting instructions](SECURITY.md).
