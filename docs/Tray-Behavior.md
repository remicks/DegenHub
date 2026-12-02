# Optional tray behavior

The tray is off by default. Settings offers Show DegenHub in the system tray and Keep DegenHub running in the tray when I close its window. Save applies these choices; editing a checkbox alone does not start background behavior. Choosing close-to-tray also selects tray support. Disabling tray clears the dependent close option. Existing settings without the new properties load with both off.

The menu contains Open DegenHub, an update/activity summary, launch shortcuts for uniquely detected installations with their executable present, then Check for Updates directly above Exit. Clicking the tray icon restores the hub. Native menus use Windows styling and the hub's gold icon; custom menu theming is not claimed.

Launch restores the window and goes through the same inventory, history, process checks and explicit confirmation as a card launch. An unfinished operation still blocks launch. Check for Updates manually checks managed-app metadata and DegenHub's own release metadata; it never enables an installation or changes saved channels. No new polling timer, startup entry or unattended install is added.

With saved close-to-tray and an available tray host, closing the window hides it. Explicit sidebar Quit and tray Exit close it fully, dispose the icon and stop existing app timers. Active work blocks exit and window hiding; native installers must finish or be cancelled through their own window. OS shutdown can close the hub, leaving its durable operation record for later review rather than blocking Windows shutdown.

Disabling tray support restores a hidden window before disposing the icon. If a tray host cannot be created or the platform does not expose tray-menu support, closing exits normally. This availability check cannot guarantee visibility under every Windows shell policy or shell failure. Real Explorer restart, overflow-area, remote-session, DPI and shutdown behavior still need native desktop/VM testing. Automated lifecycle checks inject a fake host and do not add a real icon or modify user settings.
