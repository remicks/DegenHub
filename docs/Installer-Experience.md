# Installer

DegenHub-Setup is a custom setup program modelled on RustyLlama's. It replaces the Inno Setup installer used up to 0.2.17. It is one self-contained EXE with the portable ZIP embedded, so it needs no .NET runtime and no download. It installs for the current Windows user and never asks for administrator rights.

Fresh setup defaults to %LOCALAPPDATA%\Degenerate Apps\DegenHub. An already registered copy is updated in place; it never moves its binaries or data. DegenHub’s Start menu link belongs in the current user’s **Degenerate Apps** folder. An existing link moves only if it targets that exact install, and a conflicting link is left untouched. Other apps’ shortcuts, desktop placement, and portable copies are unchanged.

## Look

Setup uses the app's own look. `FamilyStyles.axaml` and `FamilyTheme.cs` are shared with DegenHub.App, so buttons, fields, checkboxes, fonts (Outfit and Source Sans 3) and the Degenerates Gold palette match the app exactly. The window has a brand panel on the left with the DegenHub name, tagline, crown logo and version, and the page on the right with a large heading, a one-line intro, Cancel at the bottom left and Back/Next at the bottom right.

## Pages

1. **Welcome.** What DegenHub does, plus a note when DegenHub is already installed (setup updates it and keeps settings) and when that install came from the old Inno installer.
2. **Where and how.** Install folder with Browse, Start menu shortcut and desktop shortcut. Unsafe or occupied folders are explained on the page instead of in a dialog.
3. **Your apps.** Optional RMPCS, LootDrop and RustyLlama cards, none preselected. Nothing is installed here.
4. **Installing.** Progress bar and a live log.
5. **All set.** Where DegenHub went, any optional part that failed, and "Open DegenHub" (or "Open DegenHub and review my selected apps").

## What setup does

- **Folder checks.** Refuses drive roots, network paths, relative paths, shared folders (Windows, the user profile, Documents, Desktop, Program Files, `%LOCALAPPDATA%` and `%LOCALAPPDATA%\Programs`), DegenHub's settings folder, linked folders, and folders that already hold other files.
- **Running copy.** If DegenHub is open from the target folder, setup asks you to exit it from the tray first.
- **Files.** The embedded ZIP goes through the same inspection as an in-app update: entry count and size limits, no path traversal, no links, no writes into the rollback folders, and `DegenHub.App.exe` must be present. Over an existing install the files are swapped with a journaled backup like an in-app update, so a failure puts the previous version back. Setup records the files it installed in `.degenhub-files.json`.
- **Registration.** One per-user entry under `HKCU\...\Uninstall\DegenHub` with `"DegenHub.App.exe" --uninstall` as the uninstall command.
- **Old Inno installs.** After registering, setup deletes Inno's `unins###` files and its `{AEAF7B1C-4E20-4999-AF36-8982E24C8AA8}_is1` entry, so Windows shows one DegenHub. An old install in a different folder is left alone.
- **Optional parts.** Shortcuts and removing the old Inno entry can fail without failing setup; the finish page lists what didn't work.
- **Your apps.** Picked apps are passed to DegenHub as `--setup-apps` with the curated IDs only. DegenHub then opens its review, where you choose each app's channel and approve each native installer separately. Apps that are already installed are left in place.

## Uninstall

Windows Installed apps runs `DegenHub.App.exe --uninstall`. It refuses while DegenHub is open, asks once, then removes only the files setup recorded plus the `_previous-version` and `_update-trash` update folders, the shortcuts that point into the folder and the Installed apps entry. Files it did not install are kept. Installs from the old Inno installer have no file list, so uninstall removes only the files a DegenHub release contains. Settings and history in `%LOCALAPPDATA%\DegenHub` and every managed app stay. Files in use, such as the running EXE, are moved to a temporary folder on the same drive.

After an in-app update or restore, DegenHub updates the version shown in Installed apps and adds any new program files to its list.

## What setup doesn't do

- **Start with Windows.** DegenHub Setup never enables startup automatically. An installed copy can opt in later under **Settings → Windows startup** for the current Windows account.
- **Start in tray.** This separate setting applies to fresh launches whether or not Windows startup is enabled. Turn on the system tray and save the setting in **Settings → System tray**. If the tray is off or unavailable, DegenHub opens normally. Clicking a normal shortcut while DegenHub is already running reveals the window.
- **Launch to tray on demand.** Add `--tray` after the quoted executable path in your shortcut's **Target** field (for example, `"C:\Program Files\DegenHub\DegenHub.App.exe" --tray`). This does not change your saved options. It also requires the tray to be on, and if DegenHub is already running, it leaves the current window state alone.
- **Theme choice.** Setup always uses the default Degenerates Gold theme, not a theme chosen in the app.
- **Size.** The setup EXE is about 130 MB, against about 56 MB for the old Inno installer, because it carries its own .NET runtime as well as the app's. RustyLlama's setup is built the same way.

## Validation

`HubInstallationChecks` installs a fixture package with redirected registry keys and shortcut folders. It covers fresh install, update over an existing install, moving over from an Inno install, version refresh and uninstall, and walks the setup window headlessly (screenshots with `--screenshots` in `artifacts/previews/Setup-*.png`). `Package-Beta.ps1` smoke-tests the built EXE: it starts, loads Skia, and its embedded package is byte-identical to the released ZIP. None of this is a clean-Windows install, upgrade or uninstall test; those still need the [native validation checklist](Native-Validation-Checklist.md).

## If Setup was interrupted

Setup reports whether it confirmed the file installation, Windows Installed apps registration, or later optional integration. If Setup reports that app files are present but registration could not be confirmed, close DegenHub and run Setup again using the same dedicated folder. If the destination contains unrelated files, leave them in place and choose another empty folder. Do not infer from an error that existing files were removed or that registration completed.
