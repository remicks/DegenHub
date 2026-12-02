# Implementation status and incremental roadmap

Updated December 1, 2026 (America/Chicago).

The original foundation proposal remains a design snapshot. The owner subsequently selected a public remicks/DegenHub repository, unsigned testing betas without signing keys, and release announcements to an existing Discord webhook. These decisions authorize manual beta testing, not silent installation or authenticated publisher claims. Existing application repositories remain independent.

| Proposal area | Implemented | Remaining |
| --- | --- | --- |
| Foundation | Public repository, curated app identities, independent adapters, provenance | Owner license decision; full authenticated catalog trust |
| UI and inventory | Nine pages, themes, fonts, icons, saved preferences, registry/MSI detection | Real desktop/DPI/accessibility matrix; richer theme choices |
| App management | Individually confirmed native install/update/launch/repair/uninstall; size/SHA-256 validation; downgrade/running-app guards | Portable adoption/staging, reviewed batch operations, native VM matrix |
| Interruption handling | Bounded atomic history, cross-instance operation lease, durable execution boundary, explicit review without replay | Native crash/reboot/installer-child VM tests; no automatic rollback claimed |
| Updates and tray | Per-app channels, manual checks, opt-in DegenHub metadata polling | Tray, managed-app scheduling, skipped versions, notifications, Update All |
| Packaging and automation | Self-contained Windows x64 ZIP and per-user setup; CI/auditing; checksums; concise Discord announcements | Signed publishing, full trust lifecycle, reproducibility measurements |
| Hardening | Isolated policy/HTTP/process/storage/UI checks | Real installer/upgrade/repair/uninstall tests, performance measurements and independent review |

## Current increment: 0.2.1-beta.1

Save up to 64 operation records locally, preserve unfinished records during retention, and persist the execution boundary before launching native setup. Unfinished records block new execution until explicitly reviewed. Review checks current inventory and running processes, but never claims the old operation succeeded, replays setup or changes installed files. An unavailable/corrupt journal blocks execution and retains evidence. One file lease serializes operations across hub windows for the current user.

## Following increments

1. Optional tray with Open, installed-app shortcuts, Check for Updates directly above Exit, and saved close-to-tray preferences. Default background behavior remains off.
2. Opt-in managed-app update checks, skipped releases, bounded scheduling and deduplicated notification state. Checks never silently install packages.
3. Reviewed multi-app plans with serialized native setup, fresh per-app confirmation and individual outcomes. No cross-installer transaction claim.
4. Download speed/ETA and bounded transient retries, with safe resume only after validators and Content-Range are implemented and tested.
5. Explicit Windows VM validation and measured startup/idle/download performance. Use findings to select subsequent hardening work.

Publish each completed increment as a versioned unsigned beta after local checks, CI dependency audit/build/tests and packaging validation. Verify uploaded assets and Discord delivery. Keep unresolved native validation clearly documented; do not label these betas production-authenticated software distribution.
