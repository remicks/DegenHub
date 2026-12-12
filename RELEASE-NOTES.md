# DegenHub v0.2.20

- **Signed app installers.** Before DegenHub runs the installer for Rusty's PC Toolkit, LootDrop or RustyLlama, it now checks that installer against a checksum list signed with that app's own release key. Older releases that were never signed are labelled as not publisher-signed when DegenHub asks you to confirm.
- **Updates arrive by default.** New installs check the Beta channel for DegenHub updates, which is where every release goes. If you chose Stable, DegenHub now tells you that only betas exist so far.
- **No more surprise closes.** An unexpected error is logged to `errors.log` and DegenHub keeps running.
- **Recover from a damaged file.** If your settings, history or update record can't be read, a button sets that file aside (renamed and kept) so the feature can start fresh.
- **Safer updates.** Opening DegenHub while an update is being applied no longer interferes with it.
- **Setup fits your screen.** The setup window fits small or scaled screens, can be resized and scrolls, and Enter and Esc work.

## Downloads

- **Installer:** DegenHub-Setup-0.2.20-x64.exe - per-user Windows 11 x64 setup, no administrator rights needed.
- **Portable:** DegenHub-0.2.20-win-x64.zip - extract the entire ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15. Checksums, runtime dependency locks and the signed update manifest accompany both downloads.
