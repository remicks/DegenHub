# DegenHub v0.2.18

- New installer: DegenHub-Setup is now a custom setup program in DegenHub's own look, like RustyLlama's. It walks you through Welcome, folder and shortcuts, and optional apps, then shows a live progress log. It installs for your Windows user only and never asks for administrator rights.
- Pick RMPCS, LootDrop or RustyLlama during setup, and DegenHub opens its usual review when setup finishes. Nothing installs until you approve each app.
- Running the new setup over an older DegenHub updates it in place and keeps your settings. If the update fails, your previous version is put back. Installs from the old installer move over automatically, so Windows lists only one DegenHub.
- Uninstall from Windows Installed apps removes only DegenHub's own files and shortcuts. Your settings, history and other apps stay.
- After an in-app update, Windows Installed apps now shows the new version.

## Downloads

- **Installer:** DegenHub-Setup-0.2.18-x64.exe - per-user Windows 11 x64 setup. It's bigger than before (about 130 MB) because it carries its own .NET runtime.
- **Portable:** DegenHub-0.2.18-win-x64.zip - extract the entire ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15. Checksums, runtime dependency locks and the signed update manifest accompany both downloads.

## Updating

If you're on 0.2.15 or later, choose Install update in the update banner or in Settings, with DegenHub's update channel set to Beta. DegenHub checks the publisher signature and SHA-256, swaps its files and restarts. To switch to the new installer's Installed apps entry and uninstaller, run DegenHub-Setup-0.2.18-x64.exe once.

DegenHub's programs are still not code-signed, so Windows may show "Unknown publisher".
