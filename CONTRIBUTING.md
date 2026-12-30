# Contribute to Session Deck

**[Join the Session Deck Facebook group](https://www.facebook.com/groups/1400693771946377)** to share music, setups and tutorials, ask questions or suggest a workflow. Use [GitHub Discussions](https://github.com/prestodaproducer-commits/session-deck/discussions) for technical help, modding and development.

Start with [Issues](https://github.com/prestodaproducer-commits/session-deck/issues). Search for the problem, provide reproducible steps for fixes, or describe a user benefit and alternatives for a proposal. Use [private reporting](SECURITY.md) for vulnerabilities.

1. Fork [the project](https://github.com/prestodaproducer-commits/session-deck). In PowerShell run **git clone https://github.com/YOUR-ACCOUNT/session-deck.git**, **cd session-deck**, then **git switch -c fix/library-focus** using your own branch name.
2. Use Windows 11 x64, PowerShell 7 and .NET Framework 4.8.x. Run **.\build\Build.ps1** for pinned NuGet restore and compilation and **.\tests\Smoke.ps1** for the existing fixtures. See [development](docs/DEVELOPMENT.md) and [modding](docs/MODDING.md).
3. C# partial classes are in src. Keep page logic near related controls, use the existing Theme and navigation, preserve serialized settings and file formats, and follow surrounding indentation and naming. Catalog JSON lives in config. Packaging lives in build. Keep fixtures synthetic and preserve legacy migrations, cancellation and recovery.
4. Include a focused regression check and explain its limits. Update docs and the Unreleased section of CHANGELOG.md. Review **git diff** and **git diff --cached**. Stage only intended files. Never include keys, personal paths, logs, samples, third-party programs, installers, firmware, drivers, restricted artwork or unlicensed code.
5. Commit with a clear summary, push the branch to your fork and open a pull request to main. Link the issue, explain the change and include test results. Use sanitized screenshots for UI changes. Maintainers review compatibility, licensing and tests and decide what to merge.

You retain copyright in your contribution. By submitting, you confirm you have the right to contribute it and license it under this project's [MIT License](LICENSE). Preserve prior credits and third-party notices. Follow [community conduct](CODE_OF_CONDUCT.md) and distinguish forks from official builds.
