# Single-instance activation and remembered workspace (0.2.13)

Reopening DegenHub activates the existing hub for the same Windows user/session. Setup selections are forwarded to that window for explicit review. Settings now offers a saved “Remember window position, size, page, filters and sorting” option, enabled by default. Search text is never stored.

## Startup boundary

Before initializing Avalonia or opening preferences, the main process claims a persistent first-instance named pipe. Its name derives from the Windows user SID and session ID; it does not contain a username. The handle remains open through all client connections, avoiding an ownership gap during handoffs. A normal relaunch forwards an empty activation; setup forwards only distinct curated app IDs from the existing validated `--setup-apps` grammar. No paths, arbitrary arguments, commands, channel changes or execution privileges can be forwarded.

Both ends use .NET's CurrentUserOnly pipe option. The client checks server ownership, including Windows elevation-related owner differences. A mismatched or unavailable endpoint fails closed with a startup message; no fallback hub instance or forced elevation is attempted. This is an operating-system user boundary, not protection from another malicious process already running with equivalent user privileges. Separate Windows sessions can have separate windows; existing per-user settings merging and native-operation exclusion remain in place.

Requests are limited to 64 UTF-8 bytes with strict decoding and an eight-request pending queue. Reads and forwarding have bounded deadlines. Invalid, duplicated and command-like requests are rejected. Acknowledgement means the request was queued, not that an installer ran or a setup plan succeeded. Routed requests wait for startup readiness. Revealing a hidden window never repeats initialization or discards unsaved previews.

The client confirms receipt of the reply before the server disconnects, so unread acknowledgement bytes are not discarded. Empty activation requests send only their length header, without a zero-byte pipe write. Older hub builds without this protocol cannot participate; close pre-0.2.13 copies before using a new portable copy.

Only one setup review opens at a time. Requests arriving during a review or app work retain their curated selection for later explicit review from Downloads. Existing installed-app skipping, channel availability checks, fresh preparation and individual execution consent are unchanged. Closing the primary releases its pipe; a later process can become primary. Process exit also releases ownership without a stale lock file.

## Workspace data

`workspace.json` is separate from `settings.json`. It contains schema version, normal window position/size/scaling, maximized intent, selected page, filter and sorting. Its parser accepts only known view values, finite bounded geometry, a 4 KB size limit and no unknown/duplicate JSON fields. It contains no search text, theme drafts, app-channel drafts, credentials or installation commands.

Restoration chooses an overlapping display work area, falling back to the primary display when the old monitor is gone. Size and position are clamped using current display scaling and work areas. Minimized state is not restored. Normal geometry is retained for maximized windows. Window/view changes save on normal exit, not on every move, and do not save preference previews. Shutdown/crash recovery is not promised.

The saved preference governs behavior: a checkbox preview does not change it until Save. Saving the opt-out clears remembered workspace data; subsequent exits do not recreate it. Imported appearance profiles cannot change this option. Corrupt workspace data uses defaults and remains preserved even on automatic close; turn remembering off and Save to clear it. A save failure or deadline does not prevent exiting.

Writes are atomic and clean up only successfully created temporary files. Simultaneous windows in separate Windows sessions can last-write their shared workspace, while the main preferences still merge explicit changes under their existing writer lease.

## Validation and limits

The local Release build passes with zero warnings/errors. The local core/headless suite passes with native pipe checks explicitly omitted. A minimal independent .NET named-pipe test also receives Access Denied in this execution environment, so local IPC was not marked passed and its security options were not relaxed. Normal Windows CI invokes the complete suite with no skip flag, including a second-process handoff, ownership exclusion, malformed requests, queue bounds, cancellation and ownership release. Publication requires that full CI run to pass.

An opt-in `dotnet tests/DegenHub.Tests/bin/Release/net10.0-windows/DegenHub.Tests.dll --native-workspace-smoke` passed locally using real invisible Win32 fixture windows and an isolated temporary workspace. It verified removed-monitor recovery, close/reopen state persistence and search exclusion. No real user preferences, registry entries, application installations or startup entries were modified. The ordinary suite additionally renders the Remember Workspace UI and checks preview isolation, opt-out, corruption retention, queued setup review and repeated reveal behavior.

Full visible desktop/accessibility/high-contrast and 100/125/150/200% mixed-monitor validation, elevated-versus-normal launch behavior, live installers and reboot/crash cases remain pending. The native smoke is not evidence that those cases passed. See Native-Validation-Checklist.md.

Saved app-install profiles and desktop notifications are the following feature increment, not part of this release.

## Backup a workspace view

Settings can preview a portable workspace backup or preview restoring one. The format contains only the last non-Settings page, catalog filter and sort. Window geometry, search text, paths, update/security settings and Windows startup are excluded. Restore changes only the current view after explicit Apply; ordinary workspace persistence still follows the separately saved Remember setting.
