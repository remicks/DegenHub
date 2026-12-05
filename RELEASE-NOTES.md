# DegenHub v0.2.13

- Reopen the existing hub window instead of creating another copy, including validated installer-selection handoff.
- Remember window placement, selected page, filters and sorting, with safe recovery when monitors change.
- Keep workspace data separate from unsaved preferences, exclude search text, and add a saved opt-out that clears remembered state.

## Downloads

- **Installer:** DegenHub-Setup-0.2.13-x64.exe - per-user setup with optional app selection.
- **Portable:** DegenHub-0.2.13-win-x64.zip - extract the entire ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15 for Windows 11 x64; no separate .NET installation is required.
- SHA256SUMS.txt and publish-locks.json record hashes and runtime dependency locks.

## Startup and workspace

Single-instance activation is scoped to the current Windows user/session. Startup requests carry only curated app IDs and never run an installer directly. Requests during app work or an existing setup review are retained for later explicit review in Downloads. Use matching Windows account/elevation when reopening the hub. An unavailable or mismatched endpoint reports an error instead of creating another copy or requesting elevation.

Settings offers a saved Remember window/view option, enabled by default. Normal/maximized placement and page/filter/sorting are restored within current monitor work areas. Search text is never stored. Normal exit writes a separate bounded workspace file and cannot commit unsaved themes or channels. Saving the opt-out clears that file. Corrupt state is retained rather than automatically overwritten; turning remembering off and saving clears it explicitly.

## Validation and testing status

The local Release build and isolated/headless workspace checks passed. Local named-pipe access is denied even in a minimal independent .NET probe, so publication requires the complete cross-process checks on GitHub's Windows runner without the local skip option. An isolated smoke using real invisible Win32 fixture windows passed for removed-monitor recovery, normal close/reopen and search exclusion. These checks did not modify real user preferences, app installations or registry entries.

Full visible native UI, DPI/accessibility, elevated/non-elevated launch combinations, installer lifecycle, crash/reboot and live transfer validation remain pending. The publishing workflow audits dependencies, runs all checks, smoke-tests the packaged host and compiles the installer before publishing.

This remains an unsigned testing prerelease. No signing keys or unattended execution were enabled. Existing app verification, individual execution consent, native-operation leases and interrupted-operation safeguards remain intact.
