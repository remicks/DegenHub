<div align="center">

![DegenHub — Bad Decisions. Great Software.](docs/presentation/cover.png)

**Windows 11 x64 · Free & open source · GPL-3.0**

[Get DegenHub](https://github.com/remicks/DegenHub/releases/latest) · [Read the docs](docs/App-Management.md) · [Report an issue](https://github.com/remicks/DegenHub/issues)

</div>

# DegenHub

**Bad Decisions. Great Software.**  
A Degenerates Inc. Project.

DegenHub is an optional Windows application hub for Rusty's PC Toolkit, LootDrop, RustyLlama and future applications.

## Your software. One hub.

| Install | Update | Repair |
| --- | --- | --- |
| Find and install the independent apps you want. | See available versions and choose the channel for each app. | Review exact-version repair readiness and manage installed apps. |

## In the app

![DegenHub home with synthetic inventory](docs/presentation/home-synthetic.png)

![DegenHub theme editor with synthetic data](docs/presentation/theme-synthetic.png)

*Actual v1.0.9 Windows build rendered in headless CI using synthetic inventory and preferences. No personal settings, real installation records or live package checks shown.*

## ⬇️ Get started

Download the installer or portable ZIP from the [latest stable release](https://github.com/remicks/DegenHub/releases/latest). Both packages include the .NET runtime for Windows 11 x64. No separate .NET installation is required. Windows Setup is not Authenticode-signed and may report an unknown publisher. The in-app update manifest is separately signed by the publisher; see the [code signing policy](CODE-SIGNING-POLICY.md). Leave antivirus and SmartScreen enabled. Once installed, DegenHub can update itself in one click from signed releases. When updating a freshly extracted portable copy without ownership metadata, DegenHub first verifies the exact current publisher-signed release and checks every existing program file. It never takes ownership of unrelated files. If the exact release cannot be authenticated, or any program file differs or is missing, extract the official new portable ZIP into a new dedicated folder instead. Older portable versions that predate this feature require that one-time manual move.

## Features

- Avalonia/.NET 10 desktop shell and all nine navigation pages.
- Dark/gold, AMOLED, dark and light appearance; custom hexadecimal accent.
- Left/right navigation and compact mode.
- Application cards with official application icons, search, filters, and sorting.
- Detection of known current-user uninstall registrations and RMPCS MSI identity, including broken registered installs.
- Manual official GitHub release checks, per-app stable/beta choices and release notes.
- DegenHub self-update: manual or opt-in launch/six-hour checks, then a one-click install of a release signed with the pinned publisher key, with restart and rollback.
- Atomic per-user preferences with schema validation, bounded reads and corruption recovery.
- Settings edits merged across hub windows, retaining unrelated saved choices and unsaved local previews.
- Single-instance relaunch activation and validated setup-selection handoff for the current Windows user/session.
- Remembered window placement and page/filter/sorting with monitor-aware recovery, search exclusion and a saved opt-out.
- Optional-app channel availability guidance with explicit Beta choices before setup review.
- Previewable diagnostic JSON, read-only exact-version repair readiness and validated appearance-profile sharing.
- Persistent Save Settings footer outside scrolling content.
- Interactive install, update, launch, repair and uninstall with individual confirmation and live download progress.
- Saved operation history, explicit interruption review without replay, and a cross-instance operation lock.
- Optional saved tray/close-to-tray behavior, installed-app launch shortcuts and tray update checks.
- Opt-in installed-app metadata checks at launch and at saved 1/6/12/24-hour intervals; no package download or execution.
- Save or clear an exact skipped update version from app details; newer releases remain eligible and unsaved appearance previews stay separate.
- 39 family palettes, System/Light/Dark modes, RGB/hex accents, 16 approved body/heading font choices, text sizing, spacing, rounded corners and navigation width.
- Family navigation icons, a dedicated gold hub icon, company artwork, responsive cards/header and styled setup.

Manual management uses each application's native installer/uninstaller. Official release assets must match their exact tag, name, size and GitHub SHA-256, and the SHA-256 listed in the publisher's offline-signed checksum list. Each operation requires explicit trust acknowledgment; releases made before an app signed its releases are marked as not publisher-signed. See [interactive app management](docs/App-Management.md). DegenHub installs its own signed updates only after you confirm; nothing installs unattended. See [self-update authentication](docs/Self-Update-Authentication.md).

Portable-copy discovery, authenticated remote catalogs and startup registration remain planned. Every existing app stays independently installed and released.

## Run locally

Requires Windows and .NET 10. The current local build is framework-dependent.

```powershell
dotnet restore DegenHub.slnx
dotnet build DegenHub.slnx -c Debug --no-restore
dotnet run --project src/DegenHub.App --no-build
```

The SDK selection is in global.json. If this environment cannot run parallel MSBuild workers, append `-m:1 -p:BuildInParallel=false -p:UseSharedCompilation=false -nodeReuse:false` when building.

Preferences are stored in `%LOCALAPPDATA%\DegenHub\settings.json`. Appearance previews immediately and persists only when saved. Channel choices are also saved through the settings footer. Update network requests are manual unless the user explicitly saves the automatic DegenHub checking preference. Opening an official repository launches the default browser.

## Validate

```powershell
dotnet build DegenHub.slnx -c Debug
dotnet run --project tests/DegenHub.Tests --no-build -- --screenshots
```

The test runner uses fake inventory, an in-memory preferences store, temporary test files, HTTP fixtures and Avalonia Headless. It does not execute installers or change real settings, startup entries, models or app registrations. Screenshot data is synthetic.

NuGet audit is enabled and warnings are errors. Release builds require a successful current dependency advisory refresh and locked restore; a dependency-audit bypass is not a release-security pass. The v1.0.9 release passed the hosted audited build and native regression checks.

See [foundation design](docs/archive/DegenHub-Foundation-Proposal.md), [implementation notes](docs/archive/Foundation-Implementation.md), [security policy](SECURITY.md) and [asset provenance](docs/Asset-Provenance.md).

The [current implementation status and incremental roadmap](docs/Implementation-Status.md) distinguishes completed beta features from the original proposal and remaining native Windows validation.

## Development boundaries

DegenHub has its own public source repository at https://github.com/remicks/DegenHub. No existing application repositories were changed. Applications remain independently installed and independently released. Stable and beta packages are published with the release channel explicitly selected; Windows Setup remains unsigned, separately from publisher-signed update metadata. The source is licensed under GPL-3.0; see License below.

GitHub Actions builds and tests each main push and pull request with dependency auditing enabled. The release draft workflow runs for version changes on main or manual dispatch. It packages the selected channel as a draft with an unsigned update manifest. The maintainer signs the manifest offline and publishes with `scripts/Sign-Release.ps1`, which triggers the Discord announcement. See [updates and releases](docs/Updates-and-Releases.md). Unattended package installation remains disabled.

## License

Copyright (C) 2026 remicks (Degenerates Inc.)

DegenHub is free, open-source software licensed under the [GNU General Public License v3.0](LICENSE). You may use, study, change and share it. Anyone who distributes a modified version must also make its source available under GPL-3.0. DegenHub is provided without any warranty; see the license for details.

Third-party packages and bundled fonts keep their own licenses; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The license covers the code, not the DegenHub, RMPCS, LootDrop, RustyLlama or Degenerates Inc. names, icons and artwork; see [asset provenance](docs/Asset-Provenance.md). How Windows code signing and publisher-signed manifests differ is described in the [code signing policy](CODE-SIGNING-POLICY.md).
