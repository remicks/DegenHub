# Scheduled installed-app checks

Settings offers an explicit opt-in to check installed applications at launch and periodically while DegenHub remains open. It defaults off. Save applies the option and a reviewed 1, 6, 12 or 24-hour interval. Merely previewing an option cannot enable requests; invalid intervals cannot be saved. Existing preferences without these fields load with automatic app checking off and a six-hour interval.

At launch, a previously saved opt-in checks once after inventory/preferences load. Enabling the option during a running session starts its interval timer; use the normal Check for updates button for an immediate check. Unrelated appearance saves do not reset the interval. Closing/exiting stops the timer. Remaining in the tray requires the separate saved tray/close-to-tray opt-in. This feature does not register startup tasks or run while DegenHub is closed.

Each scheduled attempt refreshes read-only Windows inventory and requests metadata only for supported detected apps. Incomplete inventory or no installed apps means no release requests. Checks pause during app operations, concurrent release checks, or unsaved channel changes. A skipped busy tick waits for the next saved interval; it does not create a retry/polling loop. Saved disable cancels in-flight work and rejects late results even if a transport ignores cancellation.

Manual and scheduled app-release checks share a gate to prevent overlapping requests. Scheduled requests use saved per-app channels; an unsaved beta preview cannot redirect them. Drafts, beta/stable rules, API deadlines/size bounds and rate-limit handling remain enforced by the existing discovery service. Failures are reported and retried only at the next normal interval. Checks neither download packages nor grant native execution authority.

The UI and tray expose current available-update counts. Skipped releases, deduplicated notifications and batch update plans remain separate future increments. DegenHub self-update polling remains its own opt-in and its package execution stays disabled.

Automated tests use fake inventory, release discovery, preferences and timer events. They cover saved opt-in, reviewed intervals, installed-only requests, changed-channel guards, incomplete inventory, overlapping manual/automatic work, saved disable, ignored-cancellation late responses, startup and disposal without real network or Windows setting changes. Long-running real desktop/VM timer behavior still needs validation.
