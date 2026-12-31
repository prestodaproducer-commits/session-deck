# Code signing policy

**Public beta downloads are suspended.** Microsoft Defender flagged the Beta 4 launcher during clean Windows 11 testing. The cause remains under investigation. Do not install or run Betas 1–4. We submitted an application to SignPath Foundation. Approval is pending. No trusted signing arrangement has been approved.

Black Eclipse Software LLC maintains Session Deck. The repository owner [prestodaproducer-commits](https://github.com/prestodaproducer-commits) is responsible for release sources and review of outside contributions. A designated human signing approver and an independent security reviewer must be recorded before release. No signing authority is active. All contributors to the signing process must use multi-factor authentication for source control and signing.

## Release requirements

Only reviewed first-party launcher and setup builds from a recorded revision may be submitted for signing. No third-party applications, libraries, firmware or community builds may be signed under this policy. We retain third-party licenses and verify package hashes. A human must approve every signing request. The signing provider may appear as publisher, while Black Eclipse Software LLC remains the developer.

We verify the signature, expected signer, time stamp, certificate chain and product version on each executable. We then check that the installer contains the exact signed launcher. The final package must pass clean Windows security scans, runtime monitoring and installation, migration, repair and removal tests. A signature alone cannot establish safety. Keep security protections on and stop if Windows blocks or flags a file.

## Privacy policy

Session Deck stores settings, library indexes, projects and diagnostics locally. Discovery can inspect installed programs, shortcuts and configured folders. Sample Lab works with files you choose. The reviewed launcher has no built-in telemetry or automatic application download service. Do not post private paths, projects, credentials or samples in public support channels.

User-requested links, network locations, external programs and optional firmware catalog refreshes can use the network. Those services receive connection information and apply their own policies. The optional firmware helper can request catalog data and files from The Firmware Hub and upstream hosts. Windows security services follow your system settings. GitHub hosts the project and serves its documentation under the [GitHub privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement). Community participation is optional. [Discord](https://discord.com/privacy) and [Facebook](https://www.facebook.com/privacy/policy/) have their own privacy policies.

See the [security notice](https://prestodaproducer-commits.github.io/install.html#suspension) and [security reporting instructions](SECURITY.md).
