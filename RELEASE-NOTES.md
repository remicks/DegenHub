# DegenHub v0.2.17

- Updated the Avalonia UI framework from 12.1.5 to 12.2.1, so DegenHub picks up its latest fixes. Everything should look and work the same.
- Updated the GitHub Actions used to build and publish releases (checkout, setup-dotnet and upload-artifact). There's no change in the app itself.

## Downloads

- **Installer:** DegenHub-Setup-0.2.17-x64.exe - per-user Windows 11 x64 setup.
- **Portable:** DegenHub-0.2.17-win-x64.zip - extract the entire ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15. Checksums, runtime dependency locks and the signed update manifest accompany both downloads.

## Updating

If you're on 0.2.15 or 0.2.16, choose Install update in the update banner or in Settings, with DegenHub's update channel set to Beta. DegenHub checks the publisher signature and SHA-256, swaps its files and restarts. Restore previous version puts your earlier version back if you need it.

DegenHub's programs are still not code-signed, so Windows may show "Unknown publisher".
