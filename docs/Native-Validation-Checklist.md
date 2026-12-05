# Native Windows validation: pending

Target hub build: [v0.2.13](https://github.com/remicks/DegenHub/releases/tag/v0.2.13). Automated fixture/UI checks and package smoke checks do not establish real native-installer behavior. None of the cases below is marked passed yet. Desktop-control connection was unavailable on December 2, 2026.

Use an explicitly selected disposable Windows 11 x64 VM with a clean snapshot. Record the Windows build, hub package hash, exact app versions/channels and snapshot name. Keep the host's real installations and personal data outside the test. Obtain installers only through the curated official repositories and check the published package hashes. Signing remains unavailable for these testing betas.

## App matrix

Run these cases separately for Rusty's PC Toolkit, LootDrop and RustyLlama. Start each destructive scenario from an appropriate VM snapshot, and record the actual native windows and resulting inventory rather than inferring success from an exit code.

| Case | Action | Required observation |
| --- | --- | --- |
| N01 | Clean install | Correct app/channel/version/size/hash in hub consent; expected native UI, visible progress and one resulting registration |
| N02 | Decline hub consent | No program launched; staged download removed; cancellation recorded |
| N03 | Cancel native setup | Setup owns cancellation; hub stops the plan and reports the resulting outcome accurately |
| N04 | Update an earlier supported version | Fresh official target; one upgraded registration; old data/preferences retained according to native installer choices |
| N05 | Exact-version repair | Exact official installed-version installer; no unintended upgrade or downgrade; missing files restored when supported |
| N06 | Unavailable exact repair release | Execution blocked; no substitute version launched |
| N07 | Launch | Registered executable only, correct working directory, no installer supplied |
| N08 | App already running | Management blocks until the app exits; no forced process termination |
| N09 | Uninstall | Correct native uninstall UI, data choices left to that UI; removal verified without hub deleting app data |
| N10 | Changed or duplicate registration | A stale/ambiguous plan is rejected before program execution |

## Plans, recovery and lifecycle

| Case | Action | Required observation |
| --- | --- | --- |
| N11 | Review Update All, then cancel | Fresh metadata/plan summary; no installer downloaded or started |
| N12 | Approve a plan and decline its second app | First outcome retained; second stops; later apps remain Not started |
| N13 | Required restart | Accurate per-app restart status; later apps not started; no automatic replay after reboot |
| N14 | Relaunch the hub and pass setup IDs | Existing same-user/session window is activated; handoff is reviewed explicitly; mismatched elevation fails closed. Legacy or separate-session copies still cannot overlap native execution because of the per-user operation lease |
| N15 | Interrupted hub in a disposable snapshot | Native setup is never force-terminated by the hub; unfinished journal blocks new execution after restart |
| N16 | Review unfinished work while setup/app is running | Review blocked; only after setup finishes can acknowledgement close the record, without claiming success or replaying it |
| N17 | Corrupt or unwritable history | Original evidence retained; execution blocked with a recoverable message |
| N18 | Close during app work; close-to-tray on/off | Active work cannot be hidden/exited accidentally; explicit Quit and tray fallback behave as documented |
| N19 | Scheduled checks and saved channels | Off by default; saved opt-in only; skips/notices remain consistent; no automatic download/execution |
| N20 | Real transfers and full desktop performance | Record actual speed/ETA behavior, full-window startup and idle CPU/working set with tray/timer combinations |

Record expected behavior, observed behavior, pass/fail, journal stage/native exit code and a redacted screenshot or log for each case. Redact Windows usernames, paths or personal material before sharing. Do not store provider credentials or sign in to game/store accounts for these installer tests. A failure blocks a stability claim; do not edit the record to make a failed native outcome appear successful.

For interruption scenarios, use the disposable VM and snapshots rather than terminating installers on the host. Do not restart or restore a VM that has unreviewed personal work. A native failure needs investigation and a new explicitly reviewed plan; it must never trigger an unattended replay.
