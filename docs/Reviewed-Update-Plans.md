# Reviewed update plans

After checking releases, Review update all prepares updates for supported installed apps with an available, unskipped newer version. Save or discard channel changes first. Preparation refreshes each app's inventory and official release metadata and validates its exact installer asset and newer target before any execution. A preparation failure stops the entire plan before downloads. A fresh target that was skipped cannot enter the plan.

The review dialog lists each app, installed/target version, channel, repository, installer name and size. Cancel is the default; continuing requires an unchecked acknowledgement. Closing review declines it. This approves proceeding through the list, not unattended installation. Each download and native operation still uses the existing individual trust confirmation, hash checks, fresh inventory/process checks and durable operation journal. Download integrity is not independent publisher authentication.

One operation guard covers preparation, review, native setup and the final inventory/history refresh. Other individual actions, another plan, and scheduled metadata work cannot run through it. The journal's existing cross-instance lease applies to each individual execution. Saved choices are checked again before each step. Installation identity changes are rejected by the native management adapter.

The list runs sequentially. A declined app, cancellation, failure, unconfirmed outcome or required restart stops the remainder. Completed steps stay completed; there is no transaction or shared rollback. No automatic retry or resume runs. Use the native installer's own window to finish/cancel active setup safely. Cancellation never terminates setup.

Downloads shows the latest plan's individual outcomes for this session. Apps whose execution was never requested are marked Not started; an execution exception is Unconfirmed and directs you to saved history. The existing bounded durable history remains the source for interrupted-operation review. No plan is replayed after restart.

Isolated and rendered checks cover aggregate cancellation, preparation failure, serialization, individual decline, restart, execution failure, cancellation, saved channels, skipped/new targets, concurrent-action guards and default-deny review controls. Real installer/upgrade/repair/uninstall VM testing remains outstanding.
