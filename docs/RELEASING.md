# Publishing a corrective beta

Black Eclipse Software LLC maintains official tags and installations. Community developers can use [the public build guide](../BUILD.md) with their own branding.

1. Start from the last verified revision. Reproduce the issue with a targeted automated test. Keep historical tags, download URLs and checksums intact. Assign a distinct version and install identity for the correction.
2. Update source, product and setup metadata, known limits, documentation, notices and changelog. Run the Windows build, input and Sample Lab checks, then package and verify every embedded resource. Check a fresh public clone without private build inputs.
3. For official setup, verify opening and closing, installation, repair, removal, rollback and existing data preservation in isolated fixtures. Inspect the allowed file list, credential scan, licensing and installer signing status. Keep production updates off. Separate all historical qualification counts from new tests.
4. Follow the [unsigned release policy](../SIGNING.md). Require a reviewed toolchain, verified dependencies, clean build provenance and a complete release inventory. Test the exact package as a standard user in a clean protected Windows VM. Verify package, setup, installed and post-run scans, process behavior, data retention, restart and recovery. A detection, quarantine, unexplained activity, hard block or missing evidence stops distribution. Never weaken protections.
5. Publish the reviewed source and wait for CI. Create a GitHub prerelease against the exact verified commit with an installer ZIP, SHA256SUMS.txt, build-manifest.json, RELEASE-NOTES.md, test scope and limitations. Avoid paid infrastructure. Never publish from an untrusted pull request.
6. Download the public ZIP anonymously, check its digest and the extracted installer, and compare all manifest entries. Then update the official download links, manuals and pinned announcement. Verify Pages, the rendered repository and previous releases after deployment. Record the receipts.

If validation fails, leave the previous verified download in place. If a published artifact needs correction, issue a new version instead of replacing it. This checklist does not enable automatic publishing or an in-app updater.


Keep the per-user desktop name **Return to Session Deck** for every edition. Compile src/ReturnShortcut.cs into both setup and the launcher. Cover upgrade from all prior install paths in tests. Version only Start menu entries. Check foreign shortcuts, repeated creation, repair and removal in a temporary profile.


## Documentation and community

For each authorized release, synchronize the release receipt, download and verification links, version, history, README, release description, manuals, website and pinned welcome. Include Home, DAWs, standalone instruments, plug-ins, FM-1, Install Center, Sample Lab and desktop return. Label capture editions. Prepare the general announcement and a separate version-specific note. Keep historical links intact and never replace release files for promotional edits.

**[Join the Session Deck Facebook group](https://www.facebook.com/groups/1400693771946377)** to share music, setups and tutorials, ask questions or suggest a workflow. Use [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) for technical help, modding and development.
