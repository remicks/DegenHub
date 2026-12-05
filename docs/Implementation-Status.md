# Implementation status and incremental roadmap

Updated December 2, 2026 (America/Chicago).

The original foundation proposal remains a design snapshot. The owner subsequently selected a public remicks/DegenHub repository, unsigned testing betas without signing keys, and release announcements to an existing Discord webhook. These decisions authorize manual beta testing, not silent installation or authenticated publisher claims. Existing application repositories remain independent.

| Proposal area | Implemented | Remaining |
| --- | --- | --- |
| Foundation | Public GPL-3.0 repository, curated app identities, independent adapters, provenance | Full authenticated catalog trust |
| UI and inventory | Nine pages, 39 palettes, 16 approved fonts, RGB/hex accents, text/layout choices, icons, saved preferences, registry/MSI detection | Real desktop/DPI/accessibility matrix |
| App management | Individually confirmed native install/update/launch/repair/uninstall; reviewed sequential Update All; size/SHA-256 validation; downgrade/running-app guards | Portable adoption/staging, native VM matrix |
| Interruption handling | Bounded atomic history, cross-instance operation lease, durable execution boundary, explicit review without replay | Native crash/reboot/installer-child VM tests; no automatic rollback claimed |
| Updates and tray | Per-app channels/skipped versions, deduplicated in-app notices, reviewed Update All, manual checks, opt-in DegenHub/installed-app metadata polling, optional tray/close-to-tray, validated tray launches | Optional desktop notifications |
| Packaging and automation | Self-contained Windows x64 ZIP and per-user setup; CI/auditing; checksums; concise Discord announcements | Signed publishing, full trust lifecycle, reproducibility measurements |
| Hardening | Isolated policy/HTTP/process/storage/UI checks | Real installer/upgrade/repair/uninstall tests, performance measurements and independent review |

## Completed increment: 0.2.1-beta.1

Save up to 64 operation records locally, preserve unfinished records during retention, and persist the execution boundary before launching native setup. Unfinished records block new execution until explicitly reviewed. Review checks current inventory and running processes, but never claims the old operation succeeded, replays setup or changes installed files. An unavailable/corrupt journal blocks execution and retains evidence. One file lease serializes operations across hub windows for the current user.

## Completed increment: 0.2.2-beta.1

Optional saved tray and close-to-tray settings, installed-app launch shortcuts through the existing confirmation flow, update/activity status, Check for Updates directly above Exit, explicit Quit and safe fallback when the tray is unavailable. No startup registration or new automatic checks are enabled. See [tray behavior and validation limits](Tray-Behavior.md).

## Completed increment: 0.2.3-beta.1

Saved opt-in installed-app metadata checks at launch and at 1/6/12/24-hour intervals; fresh inventory, saved-channel guards, serialized manual/scheduled requests and cancellation/late-result handling. Invalid-data errors at UI boundaries now produce recoverable messages with unsafe actions blocked. See [scheduled check behavior](Scheduled-App-Checks.md).

The owner also requested appearance parity in this same next beta. It includes 39 family palettes, System/Light/Dark modes, RGB/hex accents, 16 approved fonts with separate body/heading choices, text sizing, spacing, rounded corners, navigation width, always-on-top, branded header/icons and responsive layout. Font assets and full notices are verified. See [appearance sync and validation](Appearance-Sync.md). The earlier scheduled-check commit was not published separately.

## Completed increment: 0.2.4-beta.1

Exact per-app update-version skipping and clearing, consistent update counts/filtering, preservation of unsaved appearance/channel previews and serialized settings/skip writes. Newer versions remain eligible. See [skipped release behavior](Skipped-Releases.md).

## Completed increment: 0.2.5-beta.1

Deduplicated in-app update notices with direct review, durable dismissal, new-version detection and serialized preferences. Dismissal keeps update recommendations available and never commits an unrelated preview. See [update notice behavior](Update-Notices.md).

## Completed increment: 0.2.6-beta.1

Reviewed Update All with preparation before aggregate review, individual confirmation, serialized native setup, explicit stop policy and per-app outcomes. See [reviewed update plans](Reviewed-Update-Plans.md). Beta packages also include the separately added project license/signing policy.

## Completed increment: 0.2.7-beta.1

Measured average download speed/ETA and bounded transient retries that restart from zero, preserve integrity checks and stop for cancellation/permanent failures. See [download transfer behavior](Download-Transfers.md).

## Completed increment: 0.2.8-beta.1

Measure synthetic navigation and diagnostic host startup, reuse decoded app/brand bitmaps per window and dispose on close. See [measurements and limits](Performance-Measurements.md). Full native desktop/idle measurements remain outstanding.

## Completed increment: 0.2.9-beta.1

In-operation partial installer resume with strong validators, strict Content-Range/representation checks, exclusive file ownership and full rehash. See [resume behavior and validation](Partial-Download-Resume.md). Native desktop tools remained unavailable; the VM matrix is still pending.

## Completed increment: 0.2.10-beta.1

Restrict failure cleanup to staging files successfully created by this operation. A failed exclusive CreateNew does not authorize deleting unknown file/directory contents. Owned partial cleanup and final integrity checks remain in place. Native UI tools and direct DNS/network access remain unavailable for live validation.

## Completed increment: 0.2.11-beta.1

Fix partial installer theme overrides using consistent native dark styling and an RMPCS-inspired preferences/finish flow. Add unchecked optional app choices with curated startup handoff, local channel review, complete inventory checks, installed-app skipping and individually confirmed sequential installs. See [installer experience](Installer-Experience.md). Native UI/DPI/VM validation remains pending.

## Following increments

Version 0.2.13 adds same-user/session single-instance activation, validated setup handoff and separate remembered window/view state. See [single-instance and workspace behavior](Single-Instance-and-Workspace.md). An isolated real Win32 workspace smoke passed; the full native installer/DPI/elevation matrix remains pending. The next feature increment is saved app-install profiles and opt-in desktop notifications.

Version 0.2.12 reliability/support work addresses the December 3 audit and adds diagnostic previews, read-only repair readiness and appearance-profile sharing. See [reliability and support](Reliability-and-Support.md) for behavior, validation limits and the remaining suggestion queue. The exact v0.2.12 tag retains unsigned testing prerelease status.

1. Explicit Windows VM validation of install/update/repair/uninstall, crash/reboot handling and native installer-child behavior; full desktop/idle measurements.
2. Live network validation of server resume/fallback behavior; use findings to choose further transfer or lifecycle hardening.

Publish each completed increment as a versioned unsigned beta after local checks, CI dependency audit/build/tests and packaging validation. Verify uploaded assets and Discord delivery. Keep unresolved native validation clearly documented; do not label these betas production-authenticated software distribution.
