# DegenHub v0.2.9-beta.1

- Resume interrupted installer transfers within the active operation when strong validators and exact byte ranges permit it.
- Keep partial bytes exclusively locked, rehash the complete installer and restart safely when a server returns a full response or rejects the range.
- Reject mismatched, weak, encoded or ambiguous partial responses; keep cancellation, retry limits and individual setup confirmation.

## Downloads

- **Installer:** DegenHub-Setup-0.2.9-beta.1-x64.exe - per-user setup, optional desktop shortcut.
- **Portable:** DegenHub-0.2.9-beta.1-win-x64.zip - extract the complete ZIP and run DegenHub.App.exe.
- Release packages include .NET 10.0.15 for Windows 11 x64. No separate .NET installation is required.

## Appearance and checks

Themes provides live preview, Save/Discard, reset, font licenses and layout controls. Existing app icons retain their branding, and chosen fonts preserve navigation glyphs. Scheduled installed-app checks default off and read metadata only; they never download or run a package. Complete font notices are in the licenses folder.

## Testing app management

Choose Beta on RMPCS and LootDrop cards to include their testing releases. RustyLlama currently has stable releases. The hub uses exact official installers and validates GitHub size/SHA-256 metadata. Each execution requires a trust acknowledgment. Native installers and uninstallers own UAC, progress, cancellation, prerequisites and data-removal options. Close the target app first. Repair reinstalls the registered version; it never silently upgrades or downgrades. Portable-copy adoption is not supported.

This is an unsigned testing prerelease. Checksums detect byte changes relative to GitHub release metadata; they do not independently authenticate a publisher. DegenHub's own unattended update execution remains disabled and no signing key is embedded. Windows may display an unknown-publisher warning; protections are not disabled or bypassed.

Automated checks cover isolated management logic, HTTP and process fixtures, invalid signatures/checksums, preferences and rendered UI. They do not execute real installers. Clean Windows VM testing of install, upgrade, launch, repair, cancellation and uninstall remains necessary before stable release.

Report issues at https://github.com/remicks/DegenHub/issues with app version, Windows version, screen scaling and reproduction steps. Remove credentials, private paths, chats, model data and webhook URLs from shared logs/screenshots.
