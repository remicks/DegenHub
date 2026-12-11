# Code signing policy

**Status: programs are not code-signed; update manifests are signed.**

DegenHub's programs don't carry a Windows code signing certificate, so Windows may show "Unknown publisher" or a SmartScreen warning. A certificate costs money every year, and the free SignPath Foundation program isn't available to this project, so there are no plans to code-sign for now.

## Signed update manifests

- Every release publishes `update-manifest.json`, which names the portable package, its size and SHA-256, the source commit, the version, the channel and an expiry date, and `update-manifest.sig.json`, an RSA-PSS SHA-256 signature of the manifest's exact bytes.
- The private RSA 3072 signing key is kept offline on the maintainer's PC, encrypted for the maintainer's Windows account. It is never uploaded to GitHub, its secrets or its workflows.
- DegenHub checks the signature against the public key pinned in `src/DegenHub.App/Assets/update-trust.json` before downloading an update, then checks the download against the signed size and hash. Unsigned, expired, rolled-back or mismatched releases are never installed in-app.
- So someone who took over the GitHub account or the release workflow could publish files, but couldn't get them installed through DegenHub's updater.

## Checking a download yourself

1. Download the file and `SHA256SUMS.txt` from the same release.
2. In PowerShell, run `Get-FileHash .\<file>` and compare the hash with the file's line in `SHA256SUMS.txt`.

## How releases are built

- The source is public, licensed under [GPL-3.0](LICENSE).
- Every beta release is built by GitHub Actions ([beta-release.yml](.github/workflows/beta-release.yml)) from a commit on `main`, on a GitHub-hosted Windows runner, after the dependency audit and automated checks pass. The workflow creates a draft with `SHA256SUMS.txt`, a record of the locked package versions and the unsigned manifest.
- The maintainer then runs [scripts/Sign-Release.ps1](scripts/Sign-Release.ps1) on their own PC. It checks that the draft was built from the current `main` commit, that every file matches `SHA256SUMS.txt`, and that the manifest describes exactly this package, version and commit. It signs the manifest, uploads the signature, publishes the release and checks the public signature again. Publishing sends the Discord announcement.
- Third-party files (Avalonia, CommunityToolkit.Mvvm and the .NET runtime) keep their publishers' own signatures. RMPCS, LootDrop and RustyLlama are separate projects with their own releases.

## Team roles

| Role | Members |
|---|---|
| Committers and reviewers | [remicks](https://github.com/remicks) |
| Approvers | [remicks](https://github.com/remicks) |

Everyone with one of these roles uses two-factor authentication on GitHub.

## Privacy policy

DegenHub has no telemetry, analytics or advertising. It connects only to GitHub, in these cases:

- **Release checks:** when you choose to check for DegenHub or app updates. Automatic checks at launch and on a timer are off by default and run only if you turn them on and save. Checks read the public release lists of DegenHub, RMPCS, LootDrop and RustyLlama from GitHub's API.
- **Downloads you start:** release files from those projects' GitHub releases.

Your settings, installed-app list and skipped releases stay on your PC.

## Reporting a problem

If you think a DegenHub file or release was tampered with or is malicious, open an issue at [github.com/remicks/DegenHub/issues](https://github.com/remicks/DegenHub/issues). Don't attach the suspicious file itself; give its name, version and SHA-256 hash.
