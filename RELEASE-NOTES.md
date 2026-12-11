# DegenHub v0.2.15

- Install updates in one click: DegenHub downloads the update, checks its publisher signature and SHA-256, swaps its files and restarts.
- Restore previous version puts the last version back, and a failed update rolls back on its own.
- Updates are signed offline: DegenHub only installs releases signed with the DegenHub publisher key.

## Downloads

- **Installer:** DegenHub-Setup-0.2.15-x64.exe - per-user Windows 11 x64 setup.
- **Portable:** DegenHub-0.2.15-win-x64.zip - extract the entire ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15. Checksums, runtime dependency locks and the signed update manifest accompany both downloads.

## One-click updates

When Check for updates finds a newer signed release in your channel, Install update asks once, then downloads the portable package, checks it against the signed manifest, replaces DegenHub's program files and restarts into the new version. Settings, history and managed apps are untouched. The replaced files are kept in `_previous-version`, so Restore previous version can put them back, and DegenHub rolls back on its own if the swap fails or the new copy can't start. Updates install only into a local, writable installed or portable folder.

## Signed updates

Each release's `update-manifest.json` names the exact package, its size and SHA-256, the source commit and an expiry date. It is signed with an RSA 3072 key kept offline on the maintainer's PC and never uploaded to GitHub; the signature is `update-manifest.sig.json`. DegenHub checks that signature against the key built into the app before downloading anything. Versions before 0.2.15 don't have the key, so the first update that can be installed this way is 0.2.15 to the next release.

DegenHub's programs are still not code-signed, so Windows may show "Unknown publisher".
