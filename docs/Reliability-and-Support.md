# Reliability fixes and beta support tools (v0.2.12)

Version 0.2.12 follows the December 3 audit and remains an unsigned testing prerelease. No signing keys were added and development checks did not modify real application installations.

## Settings and installation safety

Settings updates now acquire a shared file lease, reload the current document and merge only the caller's explicit edits relative to its saved baseline. Unrelated changes from another hub window survive. Related theme/accent/mode choices and tray dependencies are merged together; app-channel, skipped-version and notification maps merge per app. If two windows deliberately edit the same field, the last successful save wins for that field. Corrupt files are retained and block mutation. Waiting for a writer is bounded and cancellable.

When a saved file can't be read, DegenHub still fails closed: an unreadable `settings.json` blocks saving, an unreadable `operations.json` blocks app management, and an unreadable update checkpoint blocks self-updates. Each case now shows a set-aside button beside its message. It checks that the file really is unreadable, renames it to `name.corrupt-<UTC time>` in the same folder (nothing is deleted) and lets the feature start fresh. History can't be set aside while an operation is running. Resetting the update checkpoint asks first, because it gives up rollback protection until the next check records a new one; signatures, expiry and the newer-version rule still apply.

An error that no handler expected is written to `errors.log` in `%LOCALAPPDATA%\DegenHub` (rolled over to `errors.old.log` at 256 KB) and DegenHub reports it on the status line and keeps running. Only fatal runtime errors still end the process.

Save adopts the merged result. Saving a skip or dismissed notice rebases the local preview onto current saved settings without committing unsaved appearance/channel edits, including an incomplete color entry. This also preserves the dormant Animations preference for compatibility. Multiple windows remain supported; this is not single-instance activation.

Matching installation registrations with malformed, missing, network or linked paths now produce incomplete-inventory warnings rather than silently appearing absent. Ancestors are checked before descendant file probes. Incomplete inventory and ambiguous registrations are explained on app details and block primary/maintenance actions. Native management still refreshes and validates inventory before execution.

Staging cleanup deletes only a file successfully created by that operation. Extreme checkpoint dates cannot overflow clock comparisons. Action handling uses typed state instead of parsing display labels. Unused UI helpers/scaffolding were removed; the legacy persisted schema remains compatible.

## Setup availability and layout

The optional-app chooser checks availability in each selected channel before enabling plan review. It distinguishes a missing Stable installer with a Beta option from a failed/offline metadata check. The user must explicitly choose Beta or deselect an unavailable app. Changing choices cancels the previous check, and stale responses cannot enable review. Installed apps remain in place. Availability is advisory: plan preparation refreshes metadata and inventory again and retains individual execution consent.

The Settings/Themes footer wraps at narrow widths and large text sizes. Short windows hide the descriptive subtitle and shorten header labels while retaining their full accessible names and tooltips, preserving useful scrolling space. Main status text is bounded to three visible lines with the full message available in its tooltip. Compact navigation controls have explicit accessible names. Navigation selection reuses existing controls; tray/scheduling/channel edits no longer rebuild the appearance.

## Support features

### Diagnostic report

Open Settings → Diagnostics → Preview diagnostic report. Review the JSON, then explicitly copy it or save it using the file picker. Nothing is uploaded.

The report is constructed from an allowlist: hub/runtime/Windows versions, process architecture, curated app IDs and canonical versions, registration counts, executable-presence flags, update state, and bounded operation outcomes. It excludes installation paths, usernames, registration evidence, raw errors, notes, native command lines, credentials and settings documents. Counts/outcomes still describe the user's software; sharing remains explicit. This is a snapshot, not a full log archive or a replacement for investigating errors locally.

### Installation health and repair readiness

App details explain missing executable files, unknown versions, duplicate registrations and incomplete inventory. “Check exact-version repair readiness” performs fresh read-only preparation against the installed version's official release. It does not download an installer, write an operation record, request execution consent or launch a program. Cancel stops the check. A newer installer cannot substitute for the exact repair version.

Readiness confirms that a candidate installer is currently available and satisfies package policy. It does not authenticate the unsigned publisher, verify every installed file, guarantee native repair support or replace checks performed when Repair is actually selected.

### Appearance profiles

Themes provides Export and Import appearance profile. Export previews only appearance choices. Import accepts a strict JSON document up to 16 KB, rejects unknown/duplicate fields and invalid schemas/values, and uses only supported palettes and bundled/system font choices. It cannot fetch external assets, run scripts, install fonts or import arbitrary settings.

Review imported choices before applying them to the preview. Save settings persists them; Discard preview restores saved appearance. App channels, skips, notices, scheduling, tray behavior, always-on-top, trust configuration and installation state are excluded.

## Validation

The console/headless suite covers stale-window merging, concurrent independent stores, explicit deletions, writer cancellation, corruption retention, incomplete preview isolation, rejected path fixtures, availability/channel boundaries, footer layout on both sides, retained scrolling space, diagnostic privacy, profile validation, repair readiness/cancellation, and rendered export dialogs. Tests use temporary preferences and fake release/process providers. They do not mutate actual apps, user preferences or registry entries.

Local Release build passed with zero warnings/errors and all **512 checks passed**. Announcement safeguard fixtures also passed without sending a message.

The December 3 baseline allocated 637,610,408 cumulative managed bytes over 180 synthetic page visits. The final comparison allocated 435,086,784 bytes (31.8% less), taking 1,798 ms elapsed and 3,156 ms aggregate process CPU on .NET 10.0.14, with five reused image sources. The generated record is `artifacts/performance/navigation.json`. Allocation improvements are not retained-heap measurements or proof of native startup/idle improvements. Timing varies with host load.

Native installer/DPI/accessibility, file-picker/clipboard integration, live release/transfer behavior and the real install/update/repair/uninstall/crash/reboot matrix still require Windows desktop/VM validation. Local NuGet advisory lookup was blocked by DNS; CI performs a fresh locked restore with audit enabled. No dependency version was changed without a verified restore.

## Remaining suggestion queue

1. Complete the native VM, high-DPI/accessibility and file-picker/clipboard checks for this increment, and review fresh dependency advisories/compatible grouped updates.
2. Add single-instance window activation and validated installer-handoff routing after lifecycle testing. Settings correctness no longer depends on this feature.
3. Design explicit portable adoption and opt-in Windows notifications/quiet hours with their platform-specific validation.
4. Add selective per-app configuration backups only after defining safe file allowlists and restore compatibility. Exclude credentials, provider tokens and large model files.
5. Configure publisher authentication separately when the owner supplies the signing foundation. Unsigned manual beta consent and disabled unattended execution remain intact.
