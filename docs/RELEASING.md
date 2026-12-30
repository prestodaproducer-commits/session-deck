# Publishing a corrective beta

Black Eclipse Software LLC maintains official tags and installations. Community developers can use [the public build guide](../BUILD.md) with their own branding.

1. Start from the last verified revision. Reproduce the issue with a targeted automated test. Keep historical tags, download URLs and checksums intact. Assign a distinct version and install identity for the correction.
2. Update source, product and setup metadata, known limits, documentation, notices and changelog. Run the Windows build, input and Sample Lab checks, then package and verify every embedded resource. Check a fresh public clone without private build inputs.
3. For official setup, verify opening and closing, installation, repair, removal, rollback and existing data preservation in isolated fixtures. Inspect the allowed file list, credential scan, licensing and installer signing status. Keep production updates off. Separate all historical qualification counts from new tests.
4. Publish the reviewed source and wait for CI. Create a GitHub prerelease against the exact verified commit with an installer ZIP, SHA256SUMS.txt, test scope and limitations. Avoid paid infrastructure. Never publish from an untrusted pull request.
5. Download the public ZIP anonymously, check its digest and the extracted installer, and compare all manifest entries. Then update the official download links, manuals and pinned announcement. Verify Pages, the rendered repository and previous releases after deployment. Record the receipts.

If validation fails, leave the previous verified download in place. If a published artifact needs correction, issue a new version instead of replacing it. This checklist does not enable automatic publishing or an in-app updater.


Keep the per-user desktop name **Return to Session Deck** for every edition. Compile src/ReturnShortcut.cs into both setup and the launcher. Cover upgrade from all prior install paths in tests. Version only Start menu entries. Check foreign shortcuts, repeated creation, repair and removal in a temporary profile.
