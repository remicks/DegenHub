# Changelog

## 1.0.9

- Verify exact signed portable inventory before initializing ownership; reject modified or ambiguous files.
- Discover interrupted-uninstall recovery evidence without modifying existing paths; preserve historical quarantines and unrelated data.

## 1.0.8

- Enforce manifest-backed file ownership and registered-folder identity before replacement or uninstall; preserve unrelated files, shortcuts and registrations.
- Make rollback preparation and recovery journal validation fail closed; retain uncertain backups and record the exact previous manifest.
- Coordinate Setup, update and uninstall transactions and keep a durable uninstall recovery receipt; report optional cleanup warnings separately.
- Existing installs without a trustworthy ownership manifest require manual recovery or migration rather than automatic replacement.

## 1.0.7

- Keep eligible quiet updates when another app’s release is temporarily unavailable; show skip reasons and keep existing checks for exact supported updates.
- Show how many updates qualify for quiet mode and add a local update receipt without paths or raw errors.
- Document migration rehearsal and signed compatibility-list requirements without changing update trust, catalog identities or the currently supported version pairs.

## 1.0.6

- Use the reviewed LootDrop 1.0.4 quiet updater for existing 1.0.2 installs, not the unpublished 1.0.3 candidate.

## 1.0.5 (unpublished draft)

- Preview any of the 53 shared themes and 26 font choices before saving, including 20 bundled families and four bundled theme backgrounds.

- Review and approve a quiet batch for specifically supported app updates; keep ordinary updates unchanged.
- Record verified RMPCS Launch approval before starting its process, avoiding a duplicate prompt.

## 1.0.4

- Match Setup to the family installer layout with a balanced footer, equal-width centered Back and Next buttons, and pill switches for shortcuts.

## 1.0.3

- Install and update only publisher-signed family releases; never run an unsigned elevated installer, and warn before an unsigned repair.
- Keep verified RMPCS 2.0.0 Launch offline and use the exact publisher-signed runtime checksum for supported newer versions without archive downloads.
- Report a failed restore honestly, save card channels at once and announce status to screen readers.

## 1.0.1

- Avoid a second hub confirmation for the verified RMPCS 2.0.0 machine build; retain other launch and setup controls.

## 1.0.0

- First stable release. Fresh installs default to the current-user Degenerate Apps folder; registered existing installs upgrade in place.

## 0.2.25 (unsigned testing prerelease)

- Show scoped Update Health with session-local timestamps and separate manifest verification.
- Give Setup recovery steps that distinguish committed files, registration, and optional integration.
- Preview and explicitly restore a bounded, view-only workspace backup.

## 0.2.24 (unsigned testing prerelease)

- Stage fresh installs before atomically committing app files and the uninstall file list.
- Preserve in-flight preference edits, confirm dirty exit, and restore local startup state before optional network checks.
- Match cross-app font order while preserving saved choices and legacy Inter.

## 0.2.23 (unsigned testing prerelease)

- Separate settings and appearance drafts, managed-app and hub update checks, and add searchable Help & About with a private diagnostic preview.
- Share accent-only family palettes separately from full DegenHub appearance profiles.

## 0.2.22 (unsigned testing prerelease)

- Add opt-in Windows sign-in startup and an independent Start in tray preference for fresh launches.
- Support a one-off `--tray` shortcut. Add Open/Hide and Settings to the tray menu without interrupting active work.

## 0.2.21 (unsigned testing prerelease)

- Preserve files created by another process if a failed or interrupted update never installed them.

## 0.2.20 (unsigned testing prerelease)

- Require each family-app installer to match a checksum list signed with that app's pinned offline key, and label never-signed older releases in the confirmation.
- Default DegenHub's own updates to the Beta channel, and explain when the Stable channel has only betas.
- Hold an install lock during self-update swaps so startup recovery can't race a live update, and write the update journal once per plan.
- Log unexpected UI errors to `errors.log` and keep running; let unreadable settings, history and update-checkpoint files be set aside from the app.
- Fit Setup to the screen's work area with scrolling, Enter and Esc; declare PerMonitorV2 and long paths in both manifests.

## 0.2.19 (unsigned testing prerelease)

- Detect LootDrop 0.8.4's new setup under `HKCU\...\Uninstall\LootDrop`, falling back to the old Inno `_is1` registration for LootDrop 0.8.3 and older.
- Uninstall LootDrop through `LootDrop.exe --uninstall` when its new setup installed it, and through its validated `uninsNNN.exe` when Inno did.
- Treat the custom setups' 1602 as a cancel for LootDrop.

## 0.2.18 (unsigned testing prerelease)

- Replace the Inno Setup installer with DegenHub-Setup, a custom setup program in the app's own look, modelled on RustyLlama's: brand panel, Welcome, Where and how, Your apps, live progress and All set. It installs per user with no administrator rights.
- Setup updates an existing install with the same journaled file swap as in-app updates, moves installs from the old Inno installer over to one Installed apps entry, and refuses unsafe or occupied folders on the page.
- Add `DegenHub.App.exe --uninstall`, which removes only the files setup installed plus the update backup folders, shortcuts and the Installed apps entry, and keeps settings, history and managed apps.
- Keep the Installed apps version current after in-app updates and restores, and record new program files after an update.
- Share the app's styles and theme code with setup, and add a quiet button style.

## 0.2.17 (unsigned testing prerelease)

- Update Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter and Avalonia.Headless from 12.1.5 to 12.2.1 together and regenerate the lock files.
- Update the release and CI workflows to actions/checkout 7.0.1, actions/setup-dotnet 6.1.0 and actions/upload-artifact 7.0.2.

## 0.2.16 (unsigned testing prerelease)

- Show a verified DegenHub update in the update banner and tray menu with an Install button; refresh the tray menu and tooltip whenever updates or busy state change.
- Treat a declined UAC prompt (1223) and Inno Setup's early-cancel code (2) as cancels; report download timeouts as failures, not user cancels; record no exit code for launches; never let a failed history write hide the original error.
- Scan only the target app's registration before managing it, read HKCU once per app, and stop forcing an admin prompt when launching RMPCS.
- Keep separate Beta and Stable update checkpoints, record the signed manifest issue time instead of the local clock, remove stale update downloads after a day, and re-check the final request address.
- Refuse only real symbolic links and junctions, so OneDrive Files On-Demand folders work; share the link, bounded-read and atomic-write helpers across stores.
- Cache built pages and rebuild the navigation rail only when compact mode changes; hide the filter on the already-filtered Installed and Updates pages; hide the duplicate Launch button; merge duplicate Settings panels.
- Add keyboard shortcuts (F5, Ctrl+R, Ctrl+F, Ctrl+S, Ctrl+1–9), app-specific screen-reader names on card buttons, a Cancel button that is only enabled while work is running, consistent "— DegenHub" dialog titles and clearer disabled buttons.
- Replace outdated "development preview" and "self-update disabled" wording.
- Release: guard manual Discord runs to main, check the release-notes heading, retire the framework-dependent draft workflow, pin the bundled .NET runtime in one place, clean beta output and time-limit the smoke test. Shrink bundled logos (about 2.5 MB smaller) and stop shipping the unused font provenance file. Archive old audit documents.
## 0.2.15 (unsigned testing prerelease)

- One-click DegenHub self-update, modelled on RustyLlama: Install update asks once, then downloads, checks the publisher signature and SHA-256, swaps the program files, and restarts into the new version. Settings, history and managed apps are untouched.
- Keep the replaced files in `_previous-version` with a journal, add a Restore previous version button, and roll back automatically if a swap fails or the new copy cannot start.
- Rehash the staged package against its signed size and hash right before extraction; refuse unsafe archives, network or linked install folders and development builds.
- Remove the rollback and swap folders on uninstall.
- Pin the DegenHub publisher key (RSA 3072, kept offline) in `update-trust.json`, so signed releases can be installed in one click. Unsigned releases are still shown but never installed.
- The beta workflow now stops at a draft with an unsigned `update-manifest.json`. `scripts/Sign-Release.ps1` checks the draft on the maintainer's PC, signs the manifest, uploads `update-manifest.sig.json` and publishes; Discord announces only signed releases.
- Signed manifests stay installable for 30 days (was 14), and their sequence grows with the version.

## 0.2.14 (unsigned testing prerelease)

- Single-click the tray icon to toggle the hub window: hide when visible, show when hidden, or restore when minimized.
- Preserve maximized state and unsaved previews; keep active app work and owned dialogs visible.
- Keep right-click Open, Check for Updates, Exit and saved close-button behavior intact.

## 0.2.13 (unsigned testing prerelease)

- Activate the existing hub on relaunch and route validated setup selections through a bounded same-user startup pipe.
- Retain setup selections for later review during active work; prevent overlapping setup dialogs and repeated startup initialization on reveal.
- Remember normal/maximized window placement and page/filter/sorting in a separate bounded state file; recover removed-monitor placement and omit search text.
- Add a saved opt-out that clears workspace data while preserving unsaved theme/channel previews and corrupt-file evidence.
- Add cross-process activation, geometry, persistence and rendered UI regressions plus an opt-in isolated native Win32 workspace smoke.

## 0.2.12 (unsigned testing prerelease)

- Merge explicit settings edits across hub windows under a shared writer lease, preserving newer saved values and unsaved local previews.
- Report rejected installation registrations as incomplete inventory and explain health/repair readiness before management.
- Preflight optional-app channels with explicit Beta guidance, cancellation and stale-result guards.
- Keep the settings footer and content usable at narrow/large-text sizes; improve accessible control names and reuse navigation controls.
- Add previewable allowlisted diagnostic JSON, read-only exact-version repair checks and validated appearance-profile sharing.
- Restrict temporary-file cleanup to owned files, handle extreme checkpoint dates safely and remove unused UI scaffolding.
- Keep current unsigned-beta execution safeguards. Publish with exact tag v0.2.12 while retaining GitHub prerelease status. See docs/Reliability-and-Support.md.

## 0.2.11-beta.1

- Replace partial manual installer recoloring with consistent native dark styling, guarded gold headings, Segoe UI sizing and RMPCS-inspired preference/finish flow.
- Add unchecked RMPCS/LootDrop/RustyLlama setup choices and an explicit post-install review handoff; silent setup never launches it and prior app selections are not restored.
- Validate the CLI handoff against curated IDs only, review channels locally, freshly scan inventory and leave installed apps in place.
- Reuse serialized app planning, per-app integrity/consent/history and stop-on-failure/restart behavior for selected new installs; preserve unsaved hub preferences.
- Correct stale beta-notice text that described interactive management as disabled.

## 0.2.10-beta.1

- Limit failed/cancelled download cleanup to staging files successfully created by the current operation.
- Preserve unknown files and directory contents if exclusive CreateNew fails; retain cleanup and integrity behavior for owned files.

## 0.2.9-beta.1

- Resume transiently interrupted installer downloads within the active operation using strong ETag/If-Range and exact Content-Range validation.
- Hold partial bytes exclusively, rehash the full assembled file and preserve expected size/SHA-256 checks before individual native setup consent.
- Fall back to a fresh transfer on full responses or range rejection; reject changed/weak validators, invalid ranges, encoded/multipart bodies and unsolicited partial responses.
- Preserve the three-attempt/20-minute limits, cancellable backoff and redirect allowlist; no cross-session resume, native retry or automatic execution is introduced.

## 0.2.8-beta.1

- Reuse decoded bundled app/brand images within each window instead of decoding them on every navigation or appearance rebuild.
- Release cached bitmaps when the window closes; close-to-tray retains the live window's assets.
- Add an opt-in synthetic navigation benchmark and a rendered image-reuse regression check; document measured limits without claiming real-desktop startup/idle coverage.

## 0.2.7-beta.1

- Show measured average download throughput and estimated remaining time in app-management progress.
- Retry transient HTTP, connection, request-timeout and interrupted-body failures up to three attempts within the existing overall deadline, with bounded backoff and cancellable waits.
- Honor short Retry-After windows; stop on long rate limits, permanent HTTP errors, TLS errors, size/hash mismatches and unsafe redirects.
- Restart from the original curated URL and byte zero with a new file/hash each time; no partial-file resume or unchecked cached payload is introduced.

## 0.2.6-beta.1

- Add reviewed Update All plans from checked available updates, refreshing official metadata/inventory before aggregate review.
- Execute sequentially through existing per-app confirmation, integrity, history and native inventory checks; stop remaining work on cancellation, failure, unconfirmed outcome or required restart.
- Respect skipped releases and saved channels; block concurrent actions and report individual outcomes in Downloads without claiming cross-installer rollback.
- Include the project license and signing policy in beta packages, show the license notice in About, and preserve the owner's separate licensing commit.

## 0.2.5-beta.1

- Add an in-app update notice with Review and Dismiss controls for newer installed-app releases.
- Persist dismissed versions so repeated checks and restarts do not reannounce them; keep updates available and newer versions eligible.
- Honor skipped releases, preserve unsaved settings and serialize preference writes; failed dismissal remains unread.
- Add persistence, filtering, concurrent-write, late-arrival and rendered notice checks.

## 0.2.4-beta.1

- Add per-app skip/clear controls for an exact update version, with visible skipped-version status and consistent Updates/tray counts.
- Keep newer releases eligible and continue metadata checks so skipping one version does not hide future updates.
- Persist release preferences separately from unsaved appearance/channel/scheduling previews and serialize settings/skip writes within the hub.
- Add validation, persistence, failure, concurrency and rendered skip/clear regression checks.

## 0.2.3-beta.1

- Sync appearance controls with the current apps: 39 family palettes, System/Light/Dark, custom RGB/hex accents, 16 approved body/heading fonts, text sizing, density, rounded corners, navigation sizing and always-on-top.
- Refresh the branded header and accent-aware navigation icons, reflow cards/header at narrow widths, preserve Save/Discard previews and include full font notices with a built-in viewer.

- Add saved opt-in release checks for installed apps at launch and at reviewed 1/6/12/24-hour intervals.
- Refresh inventory first, use saved channels, pause during active app operations or unsaved channel changes, and serialize manual/scheduled requests.
- Stop/cancel scheduled checks on saved disable or exit and reject late results after preferences change. No package download, execution, startup entry or notification permission is added.
- Add isolated timer, opt-in, channel, inventory, cancellation, concurrency and startup checks.
- Handle invalid-data errors at UI boundaries so malformed settings, history, release metadata and staged bytes are reported while execution stays blocked.

## 0.2.2-beta.1

- Add optional system tray with Open, installed-app launch shortcuts, update count, Check for Updates immediately above Exit, and the hub icon.
- Apply tray and close-to-tray preferences only after Save; default off, recover a hidden window before disabling the tray, and exit normally if tray support is unavailable.
- Preserve explicit Quit/Exit and active-operation guards. Tray launch uses the same validated, confirmed management service.
- Add isolated saved-preference, menu-order, fallback, restore, exit and disposal checks. No startup registration is added.

## 0.2.1-beta.1

- Save bounded, atomic operation history in Downloads, including native exit/restart outcomes.
- Persist native execution boundaries and block further execution until unfinished work is explicitly reviewed; never replay setup automatically.
- Serialize operations across hub windows and fail closed when history cannot be read or saved.
- Add corruption, retention, lease, interruption, recovery-dialog and durable-boundary tests.

## 0.2.0-beta.1

- Add individually confirmed Install, Update, Launch, Repair and Uninstall using each app's native setup, exact official assets and SHA-256 validation.
- Add download activity, stale/running-install safeguards, exact-version repair and post-operation inventory verification.
- Match the app family with shared fonts, rounded dark surfaces, gold accents and navigation icons; add dedicated DegenHub artwork and branded setup.
- Keep unattended self-update execution disabled; existing application sources and installers remain independent.

## 0.1.2-beta.1 — unsigned manual-testing prerelease

- Added per-user installer and self-contained Windows x64 ZIP with .NET 10.0.15.
- Added a manual beta-download link and prerelease-aware running-version detection.
- Added verified-upload Discord announcements matching the other applications, with three highlights and all mentions disabled.
- Kept automatic installation and unauthenticated in-app downloads disabled.

## 0.1.1 — unreleased development

- Added DegenHub self-update discovery and opt-in checks at launch and every six hours while open.
- Added exact-byte publisher-signature verification, expiry/version/sequence checks and atomic high-water state.
- Added authenticated download staging with size/hash verification and failed-download cleanup; execution remains disabled.
- Added offline release metadata/signing tools and unsigned manifest generation in draft releases.
- Kept the production public-key list empty pending publisher key selection.

## 0.1.0 — unreleased foundation

- Added modular Core, Infrastructure, Windows and Avalonia App projects.
- Added dashboard, catalog browsing, all navigation pages, fixed settings footer and basic theme preferences.
- Added read-only known-installation detection and manual GitHub release discovery.
- Added isolated policy, recovery, versioning, network-boundary and headless UI checks.
- Kept package execution and local application launching disabled pending authenticated identity support.
