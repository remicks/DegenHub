# Foundation implementation notes

## Scope

Local 0.1.0 development preview; no public release. This implements the first working shell and read-only portions of the design. It is not a completed installer manager.

The code uses separate Core, Infrastructure, Windows and App assemblies. Services are constructor-injected from a small explicit composition root; a DI container is not yet needed. The App uses CommunityToolkit observable view models and asynchronous cancellable commands. Dependencies are pinned and lock files are present.

## What works

All requested navigation pages render. Home/catalog/installed/updates share search, filter and sorting controls. Users can inspect metadata and notes, select apps and choose channels. The initial catalog is compiled from the three approved repositories. No remote catalog is accepted.

Windows inventory reads RMPCS MSI related products and current-user uninstall entries for Inno Setup LootDrop and custom RustyLlama. It requires an existing expected executable and rejects detected links. Results are labeled unverified. It does not scan drives, adopt portable copies, authenticate file contents or execute registry uninstall strings.

Release checks are manual, bounded and cancellable, with a 25-second per-app deadline and 4 MiB JSON limit. The most recent 100 API entries are considered; no result does not prove older history contains no release. Beta allows stable and prerelease releases, while Stable excludes both API-marked and version-tagged prereleases. Channel changes invalidate prior results. Installed versions that cannot be parsed are not guessed for update counting.

Settings use a current-user JSON file, a size/depth bound, strict fields, duplicate rejection, validation and atomic replacement. Invalid files are preserved and defaults loaded. Save failure does not clear dirty state. This file contains appearance and channel preferences, no credentials.

## Validation

Debug build succeeded with zero warnings and errors. The first isolated test run caught a normalized-color dirty-state bug; the first UI run caught reuse of a navigation control attached to an old visual parent. Both were fixed and the complete runner passed 56 checks afterward, including headless rendering of all nine pages, stable/beta boundaries, response-size limits, redirects, repository substitution, settings corruption/cancellation, filtering and fixed footer placement.

Screenshots in artifacts/previews use synthetic inventory and metadata. Home was visually reviewed. These are headless renders, not proof of native Windows, screen-reader, mixed-DPI, physical keyboard/pointer or installer behavior.

A normal audit-enabled NuGet restore failed because api.nuget.org DNS resolution was unavailable. Compile/test restoration used cached local packages with NuGetAudit disabled only on that command line. The project configuration continues to require auditing and warnings as errors. Dependency security is not marked passed.

## Remaining work

- Confirm official crown/master branding and produce native DegenHub icon resources.
- Add signed catalog/release-manifest verification and key lifecycle before package operations.
- Implement installer adapters and portable identity/adoption with data preservation.
- Add actual download queues, safe resume, progress, recovery journals and supported repair/uninstall.
- Add tray, startup, background scheduling, notifications and self-update.
- Expand fonts/themes and responsive/docked behavior; add unsaved-exit handling.
- Test live Windows inventory, actual release API connectivity, accessibility and real desktop interactions.
- Complete VM/security/performance gates and installer/portable release packaging.

No existing application code or installer identity was changed. The independent-app boundary remains intact.
