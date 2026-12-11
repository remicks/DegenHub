# DegenHub

**Bad Decisions. Great Software.**  
A Degenerates Inc. Project.

DegenHub is an optional Windows application hub for Rusty's PC Toolkit, LootDrop, RustyLlama and future applications.

## Unsigned testing beta - 0.2.15

Download the installer or portable ZIP from [GitHub prereleases](https://github.com/remicks/DegenHub/releases). Both beta packages include the .NET 10.0.15 runtime for Windows 11 x64. No signing key or separate .NET installation is required for manual testing. Windows may report an unknown publisher. Automatic package execution remains disabled.

Implemented:

- Avalonia/.NET 10 desktop shell and all nine navigation pages.
- Dark/gold, AMOLED, dark and light appearance; custom hexadecimal accent.
- Left/right navigation and compact mode.
- Application cards with official application icons, search, filters, and sorting.
- Detection of known current-user uninstall registrations and RMPCS MSI identity, including broken registered installs.
- Manual official GitHub release checks, per-app stable/beta choices and release notes.
- DegenHub self-update checks, opt-in launch/six-hour polling and experimental signed package staging (inactive until a publisher public key is pinned).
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

Manual management uses each application's native installer/uninstaller. Official release assets must match their exact tag, name, size and GitHub SHA-256. Each operation requires explicit trust acknowledgment; GitHub checksums do not independently authenticate an unsigned publisher. See [interactive app management](docs/App-Management.md). DegenHub's unattended self-updater remains disabled with an empty pinned-key list; see [self-update authentication](docs/Self-Update-Authentication.md).

Portable-copy discovery, authenticated remote catalogs, startup registration and the self-update installation helper remain planned. Every existing app stays independently installed and released.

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

NuGet audit is enabled and warnings are errors. In this environment, DNS access to api.nuget.org failed, so the normal restore/security audit is blocked. Cached packages were used for compile/test checks through a command-line-only `-p:NuGetAudit=false` restore. This is not a release-security pass. A successful current advisory refresh remains required before release.

See [foundation design](docs/DegenHub-Foundation-Proposal.md), [implementation notes](docs/Foundation-Implementation.md), [security policy](SECURITY.md) and [asset provenance](docs/Asset-Provenance.md).

The [current implementation status and incremental roadmap](docs/Implementation-Status.md) distinguishes completed beta features from the original proposal and remaining native Windows validation.

## Development boundaries

DegenHub has its own public source repository at https://github.com/remicks/DegenHub. No existing application repositories were changed. Applications remain independently installed and independently released. Unsigned beta packages are published for manual testing. The source is licensed under GPL-3.0; see License below.

GitHub Actions builds and tests each main push and pull request with dependency auditing enabled. The Publish unsigned beta workflow runs for version changes on main or manual dispatch. It packages and publishes prereleases and announces them through DISCORD_WEBHOOK_URL after upload verification. A separate draft-only signing workflow remains available. See [updates and releases](docs/Updates-and-Releases.md). Automatic package installation and DegenHub self-updating remain under development.

## License

Copyright (C) 2026 remicks (Degenerates Inc.)

DegenHub is free, open-source software licensed under the [GNU General Public License v3.0](LICENSE). You may use, study, change and share it. Anyone who distributes a modified version must also make its source available under GPL-3.0. DegenHub is provided without any warranty; see the license for details.

Third-party packages and bundled fonts keep their own licenses; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The license covers the code, not the DegenHub, RMPCS, LootDrop, RustyLlama or Degenerates Inc. names, icons and artwork; see [asset provenance](docs/Asset-Provenance.md). How releases will be signed is described in the [code signing policy](CODE-SIGNING-POLICY.md).
