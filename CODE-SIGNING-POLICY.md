# Code signing policy

**Status: not signed yet.** DegenHub plans to apply to the [SignPath Foundation](https://signpath.org) free code signing program for open-source projects. Until signing starts, beta releases are unsigned and Windows may show "Unknown publisher". When signed releases start, this page will say:

> Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## What gets signed

Only files built from this repository:

- `DegenHub-Setup-<version>-x64.exe`
- DegenHub's own executable and libraries, in the installer and in `DegenHub-<version>-win-x64.zip`

Third-party files are never signed with the DegenHub certificate. Avalonia, CommunityToolkit.Mvvm and the .NET runtime keep their publishers' signatures. RMPCS, LootDrop and RustyLlama are separate projects with their own releases. DegenHub does not re-sign their files.

## How releases are built

- The source is public, licensed under [GPL-3.0](LICENSE).
- Every beta release is built by GitHub Actions ([beta-release.yml](.github/workflows/beta-release.yml)) from a commit on `main`, on a GitHub-hosted Windows runner, after the dependency audit and automated checks pass. It is published with a `SHA256SUMS.txt` list and a record of the locked package versions. A separate manual workflow ([draft-release.yml](.github/workflows/draft-release.yml)) prepares draft releases.
- Once signing is set up, the signing step will run inside the release workflow, and each signing request will need manual approval before the signed files are published.

## Team roles

| Role | Members |
|---|---|
| Committers and reviewers | [remicks](https://github.com/remicks) |
| Approvers | [remicks](https://github.com/remicks) |

Everyone with one of these roles uses two-factor authentication on GitHub and SignPath.

## Privacy policy

DegenHub has no telemetry, analytics or advertising. It connects only to GitHub, in these cases:

- **Release checks:** when you choose to check for DegenHub or app updates. Automatic checks at launch and on a timer are off by default and run only if you turn them on and save. Checks read the public release lists of DegenHub, RMPCS, LootDrop and RustyLlama from GitHub's API.
- **Downloads you start:** release files from those projects' GitHub releases.

Your settings, installed-app list and skipped releases stay on your PC.

## Reporting a problem

If you think a signed DegenHub file was misused or is malicious, open an issue at [github.com/remicks/DegenHub/issues](https://github.com/remicks/DegenHub/issues). Don't attach the suspicious file itself; give its name, version and SHA-256 hash. Confirmed misuse will be reported to SignPath so the signature can be revoked.
