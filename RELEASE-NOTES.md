# DegenHub v0.2.14

- Single-click the tray icon to show or hide the existing hub window.
- Restore minimized/maximized windows and preserve unsaved preferences when toggling.
- Keep active app operations and open dialogs visible, with existing right-click and Exit behavior preserved.

## Downloads

- **Installer:** DegenHub-Setup-0.2.14-x64.exe - per-user Windows 11 x64 setup.
- **Portable:** DegenHub-0.2.14-win-x64.zip - extract the entire ZIP and run DegenHub.App.exe.
- Packages include .NET 10.0.15. Checksums and runtime dependency locks accompany both downloads.

## Tray behavior

Enable the system tray in Settings and Save. A single left click hides a visible hub, shows a hidden hub, or restores a minimized hub with its previous maximized state. Hiding keeps the hub running and does not commit unsaved settings. The close-button preference remains separate; tray Exit and sidebar Quit still exit the application.

During an active app operation or while an owned dialog is open, the click keeps the hub/dialog accessible rather than hiding it. Right-click Open DegenHub always shows the hub; Check for Updates remains directly above Exit.

The local build and isolated tray checks passed. Full Windows CI repeats the dependency audit, build and tests before publication, followed by packaged-host smoke and installer compilation. Tray tests use an injected host; actual Explorer click delivery, overflow-area behavior and the full native installer/DPI/accessibility matrix remain pending. The pinned Avalonia Windows adapter was inspected and maps a single left-button release to its Clicked callback.

This is an unsigned testing prerelease. No signing keys, startup registrations or unattended installation were added, and real user settings or app installations were not modified during checks.
