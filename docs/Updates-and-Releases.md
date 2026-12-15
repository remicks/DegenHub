# Updates and releases

The **Updates** page separates **Installed app updates** from **DegenHub updates**. F5 and the main toolbar check managed apps only; use **Check DegenHub updates** for the hub itself. The tray check covers both. **Settings → Update preferences** controls channels and schedules. Reviewing an update plan does not skip consent or package verification.

Source repository: https://github.com/remicks/DegenHub

## Automation in this repository

Build and checks runs on main pushes and pull requests. It restores locked dependencies with NuGet vulnerability auditing enabled, builds Release, runs isolated checks and uploads synthetic UI previews. Its default token has read-only repository access. Actions are pinned to full commit IDs.

Dependabot proposes weekly NuGet and Actions updates. Pull requests still require review; they are not automatically merged.

Prepare DegenHub release draft runs on version changes on main or manual dispatch, using audited checks and self-contained installer/portable packages. The explicit publication channel in Directory.Build.props controls both GitHub prerelease status and signed manifest channel. Beta subscribers can receive a stable release. All assets and the unsigned update manifest upload to a draft; the maintainer signs the manifest offline and publishes with `scripts/Sign-Release.ps1`. The reusable Discord workflow follows successful publication and requires delivery acknowledgement. See [incremental beta publication](Beta-Publishing.md).

## Auto-update foundation

A public repository supplies a stable release endpoint:
https://api.github.com/repos/remicks/DegenHub/releases

The hub now also discovers its own releases. Manual and opt-in scheduled checks, a signed-manifest verifier, and a one-click user-confirmed install with restart and rollback are implemented. From 0.2.15 a publisher key is pinned, and each beta ships a manifest for the self-contained ZIP that is signed offline, so signed releases can be installed in one click. The full trust lifecycle (key rotation, revocation, thresholds) is not implemented. See [self-update authentication](Self-Update-Authentication.md).

Before enabling executable self-updates, establish signed catalog/manifest trust, key management, downgrade protection, package and publisher policy, and an independently running verified update helper. Adjacent hashes do not establish authenticity.

No signing secret, GitHub user credential or Discord webhook belongs in source. No additional secret is needed for the current CI or draft workflow. Release manifests are signed offline with `scripts/Sign-Release.ps1` and the maintainer's key, which never leaves the maintainer's PC. Do not place private signing keys in issues or chat.

The owner explicitly authorized incremental public unsigned testing betas and the configured Discord announcements. That authorization does not enable unattended app installation, pin signing keys or bypass the self-update trust requirements above.

## Update Health

Updates shows separate status and retry controls for managed-app release metadata, DegenHub update checks, and DegenHub manifest verification. The last-success labels are session-local and do not advance on rate limits or failed checks. Metadata lookup does not verify a managed installer; a signed update manifest and matching package hash are separate from Windows publisher signing. The downloadable DegenHub beta installer is not Windows code-signed. Opening this page does not start a check.
