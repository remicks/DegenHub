# DegenHub v0.2.16

- DegenHub's own update now shows in the update banner and the tray menu, with an Install button, instead of only on the Settings page.
- Saying No at the Windows permission prompt, or cancelling LootDrop's setup early, now counts as a cancel rather than an operation that needs review.
- A registry problem with one app no longer blocks managing the others, and RMPCS launches without a forced admin prompt (it still asks for one itself).
- Beta and Stable keep separate update checkpoints, so trying Beta never blocks a later Stable update. A clock that once ran fast can no longer lock out updates.
- Settings in a OneDrive-synced folder work again. Only real symbolic links and junctions are refused.
- Faster page switching and theme previews, keyboard shortcuts, clearer screen-reader labels, and tidier dialogs and wording.

## Downloads

- **Installer:** DegenHub-Setup-0.2.16-x64.exe - per-user Windows 11 x64 setup.
- **Portable:** DegenHub-0.2.16-win-x64.zip - extract the entire ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15. Checksums, runtime dependency locks and the signed update manifest accompany both downloads.

## Updating

If you're on 0.2.15, open Settings or the update banner and choose Install update. DegenHub checks the publisher signature and SHA-256, swaps its files and restarts. Restore previous version puts 0.2.15 back if you need it.

## Keyboard shortcuts

F5 checks for updates, Ctrl+R refreshes inventory, Ctrl+F searches applications, Ctrl+S saves settings, and Ctrl+1 to Ctrl+9 open pages in navigation order.

DegenHub's programs are still not code-signed, so Windows may show "Unknown publisher".
