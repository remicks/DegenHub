# DegenHub v0.2.12

- Fix settings overwrites between hub windows, incomplete installation detection, and narrow layouts with large text.
- Guide optional-app setup with channel availability checks and explicit Beta choices before plan review.
- Add diagnostic report previews, exact-version repair-readiness checks, and appearance-profile sharing.

## Downloads

- **Installer:** DegenHub-Setup-0.2.12-x64.exe - per-user setup with optional app selection.
- **Portable:** DegenHub-0.2.12-win-x64.zip - extract the complete ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15 for Windows 11 x64. No separate .NET installation is required.
- SHA256SUMS.txt records package hashes; publish-locks.json records runtime-specific dependencies.

## Reliability and support

Settings merge explicit edits under a shared writer lease, preserving newer saved choices and unsaved previews. Unsupported or linked installation registrations now block management with incomplete-inventory warnings. Responsive save controls retain usable scrolling space at large text sizes. Reused navigation controls reduce synthetic navigation allocations by approximately 32%; native startup/idle performance has not been measured.

Settings provides a previewable diagnostic JSON report built from allowlisted app/version/outcome fields, excluding paths, usernames, raw errors and credentials. Nothing is uploaded automatically. App details offers a read-only exact-version repair-readiness check. Themes can export or import validated appearance profiles; imports require review and remain a preview until saved. App channels, scheduling and trust settings are excluded.

## Testing app management

Choose Stable or Beta separately for each app. Setup checks availability and explains when an explicit Beta choice is needed; it never silently switches channels. Official installer size/SHA-256 checks, fresh inventory, individual execution consent, native setup ownership and downgrade guards remain intact. Repair requires the exact installed version. Portable-copy adoption is not supported.

This is an **unsigned testing prerelease**, using the exact tag v0.2.12. Checksums verify bytes relative to GitHub metadata; they do not independently authenticate a publisher. DegenHub's unattended self-update execution remains disabled, and no signing key is embedded. Windows may display an unknown-publisher warning; protections are not disabled or bypassed.

The Release build and all 512 isolated/headless checks passed before publication preparation. The publishing workflow repeats the dependency audit, build, tests, packaged-host smoke test and installer compilation. Real installer lifecycle, DPI/accessibility, clipboard and file-picker validation remain pending; automated fixtures do not establish those results.

Report issues at https://github.com/remicks/DegenHub/issues with hub/app versions, Windows version, display scaling and reproduction steps. Preview diagnostic reports before sharing and remove private information from screenshots.
