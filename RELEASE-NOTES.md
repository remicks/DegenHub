# DegenHub v0.2.19

- DegenHub now recognises LootDrop installed by LootDrop's new setup (0.8.4 and later). Install, update, launch and uninstall all work with it.
- LootDrop installs from the older installer (0.8.3 and earlier) keep working. Updating one through DegenHub moves it over to LootDrop's new setup.
- Uninstalling LootDrop from DegenHub opens LootDrop's own uninstall, which asks before it removes anything and keeps your data.

## Downloads

- **Installer:** DegenHub-Setup-0.2.19-x64.exe - per-user Windows 11 x64 setup, no administrator rights needed.
- **Portable:** DegenHub-0.2.19-win-x64.zip - extract the entire ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15. Checksums, runtime dependency locks and the signed update manifest accompany both downloads.

## Updating

If you're on 0.2.15 or later, choose Install update in the update banner or in Settings, with DegenHub's update channel set to Beta. DegenHub checks the publisher signature and SHA-256, swaps its files and restarts.

DegenHub's programs are still not code-signed, so Windows may show "Unknown publisher".
