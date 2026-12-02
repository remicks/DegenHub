# Security policy — foundation preview

Unsigned beta packages are available for manual testing. Do not use this development build as an authenticated software installer. Manual distribution does not require signing keys; it does not weaken the disabled in-app execution policy.

- The process runs asInvoker. There is no elevated worker or background service.
- Read-only inventory uses known MSI/registry identities, never Win32_Product or registry-supplied uninstall command execution.
- Registrations and local executable version resources are untrusted observations. No local launch, repair or uninstall authority is granted by detection.
- Package execution fails closed in the core policy and has no implementation or enabled UI path.
- The runtime catalog is a curated built-in list. Remote catalog trust is not implemented.
- Release discovery reads only the built-in application repositories and remicks/DegenHub for self-updates. No credentials, cookies or automatic redirects are used.
- DegenHub signed-target verification and package staging are experimental; the embedded public-key list is empty. Downloads require a pinned signature, exact hash/size, fresh metadata and a non-regressing checkpoint. No package execution is enabled. See docs/Self-Update-Authentication.md for missing trust-lifecycle controls.
- Responses have an exact byte cap and deadline. Drafts are excluded. Stable cannot accept prereleases even if the API prerelease flag is false.
- Release notes are plain text. They are not executed as HTML or opened as embedded web content.
- Preferences reject unknown/duplicate fields, unsupported versions and invalid channels/colors; use a size/depth bound and atomic same-directory replacement.
- Path links are rejected for settings and detection. This is not protection against a compromised same-user account or administrator.
- No telemetry or stored GitHub credentials are included.

Before enabling package operations: implement and review authenticated catalog/manifest verification, key lifecycle, anti-rollback rules, strict package paths, bounded extraction, publisher policy, protected staging, installer capabilities and recoverable operation journals. Run the VM matrix in the foundation proposal.

Before recommending release: complete current dependency advisory checks, source/security review, real desktop and VM tests, packaging review, official-brand asset verification and performance measurements. Cached/offline compilation is not a substitute for dependency auditing.

Do not put tokens, keys, webhooks, personal paths or private diagnostics in public issues. A private vulnerability-reporting contact has not yet been configured; establish it before public distribution.
