# Security policy — unsigned testing beta

DegenHub supports individually confirmed app management for the owner's unsigned-beta testing. Family-app installers must match their publisher's offline-signed checksum list (keys pinned in DegenHub); releases made before an app signed its releases are covered only by GitHub's checksum and are labelled that way. Do not treat this beta as an authenticated unattended installer.

- The hub runs asInvoker. There is no elevated worker or background service. Windows UAC may approve native RMPCS launch/setup or MSI maintenance.
- Inventory reads known MSI/registry identities, never Win32_Product. Registered paths and executable versions remain untrusted observations.
- Install, update and repair use exact official repository/tag/asset names, bounded downloads, GitHub SHA-256 and, for signed-era releases, the publisher's signature on the checksum list. Repair uses the installed release; downgrades are blocked. No shell or caller-supplied command strings are executed.
- Every launch or installation change requires individual trust acknowledgment. Confirmation shows the actual executable, arguments, versions and, for downloads, source/checksum. A caller-supplied verified flag cannot bypass policy.
- Execution rescans registration and running-app state; multiple registrations, incomplete inventory, stale plans, linked paths and missing files block unsafe actions. Downloaded bytes are rehashed while held against writes/deletion.
- Native setup owns cancellation, rollback, prerequisites and data-removal choices. The hub never force-closes apps or deletes their installed files/data. Success requires matching post-operation inventory; an exit code alone is insufficient.
- Operation stages are atomically recorded before native execution. A per-user file lease serializes hub instances. Unfinished records block new execution until reviewed, never replay commands, and never become successful merely through acknowledgment. Corrupt/unwritable history blocks execution and is retained. Logs store typed, bounded state without full paths or URLs.
- MSI uninstall uses System32 msiexec and a validated ProductCode. LootDrop 0.8.4 and later and RustyLlama use their own interactive --uninstall entrypoint. An older LootDrop install from Inno Setup accepts only uninsNNN.exe in the registered install directory. Raw registry command strings are never executed.
- Unattended execution stays disabled. DegenHub self-update installs only after the user confirms, and only a release whose manifest is signed by the pinned publisher key (kept offline), with exact hash/size, fresh metadata and a non-regressing checkpoint. See docs/Self-Update-Authentication.md.
- The runtime catalog is a curated built-in list. Remote executable catalog trust is not implemented.
- GitHub metadata requests use fixed official repositories, no credentials/cookies, bounded response size and deadlines. Download redirects accept only approved HTTPS GitHub storage, with hop/size/time limits. Drafts are excluded; stable excludes prerelease tags even if misflagged.
- Release notes render as plain text, without HTML execution or embedded web content.
- Preferences reject unknown/duplicate fields, unsupported versions and invalid channels/colors; writes are atomic and reads size/depth bounded.
- Path links are rejected for settings, cache and detection. These checks do not defend against a compromised same-user account or administrator.
- No telemetry, embedded credentials or stored GitHub tokens are included.
- Tray and close-to-tray behavior default off and apply only after saving. Tray launches use the same validated operation/consent path. Explicit Exit is blocked during active setup; no startup entry or unattended installation is enabled by tray settings.
- Scheduled installed-app checks are a separate saved opt-in. They refresh inventory, use saved channels, serialize requests, reject late results after disable/preferences changes and read metadata only. No automatic package download or execution is authorized.

See docs/App-Management.md for the operation model and limitations. Real clean-Windows install/upgrade/repair/cancellation/uninstall tests remain required before stable distribution. Native installer behavior, prerequisites and data prompts must be reviewed separately; fixture checks do not certify them.

Before enabling unattended package operations, implement authenticated metadata, publisher trust/key lifecycle, anti-rollback, protected staging and a recoverable update helper. Current dependency auditing, source review, real desktop/VM tests and packaging checks remain release gates. Offline compilation is not a substitute for advisory checks; CI auditing remains enabled.

Do not put tokens, keys, webhooks, personal paths or private diagnostics in public issues. A private vulnerability-reporting contact has not yet been configured.
