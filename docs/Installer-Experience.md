# Installer styling and optional app setup

Version 0.2.11-beta.1 compares the installer with RMPCS's current custom bootstrapper (source commit 5f57a70e54cd988b737e6aaef3956d5dbd6f3b0f). DegenHub retains its per-user Inno engine and gold identity, while adopting the same dark setup direction, Segoe UI typography, roomier preferences/review/progress/finished sequence and clear optional choices. It does not copy RMPCS's admin/MSI or prerequisite behavior.

The previous script forced a light text color on only part of a native light wizard, leaving fields, checkboxes, buttons and other pages inconsistent. Setup now uses Inno's complete dark style and native control/background colors instead. Gold headings override only the font styling and only while dark styling is active. High contrast and /NOSTYLE retain native fallback colors; there is no forced dark canvas under light/system text. Inno's style also applies to the uninstaller and standard dialogs. Branded wizard images are retained.

## Optional app choices

RMPCS, LootDrop and RustyLlama are separate unchecked tasks on Make it yours. Prior tasks are not restored on an upgrade, so no app selection becomes implicit. They are not bundled in the hub package. A selected task offers Review and install my selected apps on the finish page; it can still be unchecked. The handoff runs the installed hub using original-user launch behavior, after DegenHub setup completes. Silent setup skips it. Native post-install handling also withholds the finish action when a restart is required.

The handoff is only `--setup-apps` plus a bounded comma-separated whitelist of curated IDs. Arbitrary repositories, paths, URLs, duplicate IDs, unknown arguments and unsupported channels are rejected. It never grants unattended execution authority.

The hub opens a cancellable selection/channel review. Beta includes stable releases; RMPCS/LootDrop testing releases may require it. These one-off channel choices do not save or overwrite unrelated appearance, channel or scheduling previews. The hub freshly scans complete inventory, leaves installed apps in place, validates official plans for selected missing apps, and shows aggregate review before downloads. Each native installer still has its own trust confirmation, integrity checks and journal record. Apps run sequentially; cancellation, failure, unconfirmed outcome or a required restart stops the remainder. There is no automatic update, repair, reinstall or cross-installer rollback in this setup flow.

## Validation limits

Local Inno compilation validates the real script using a non-installing fixture payload. Headless tests render the hub selection/review controls and exercise argument validation, installed-app skipping, local channels, consent, inventory failures, serialization, stop conditions and preservation of unsaved settings. No real managed app is installed by these checks. Full native wizard screen/DPI/high-contrast and Windows VM checks remain pending desktop access. This release must not be described as having passed live installer/VM validation.

References: [Inno WizardStyle](https://jrsoftware.org/ishelp/topic_setup_wizardstyle.htm), [IsDarkInstallMode](https://jrsoftware.org/ishelp/topic_isxfunc_isdarkinstallmode.htm), and [post-install run flags](https://jrsoftware.org/ishelp/topic_runsection.htm).
