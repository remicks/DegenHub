# Interactive app management

DegenHub 0.2 adds Install, Update, Launch, Repair and Uninstall for the three curated applications. The hub delegates to each app's existing setup rather than replacing program files itself. Existing app repositories and installers are unchanged.

| Application | Install/update | Repair | Uninstall |
| --- | --- | --- | --- |
| Rusty's PC Toolkit | Exact official RMPCS online setup EXE | Exact installed version's setup EXE, which repairs matching MSI | Windows Installer removal of registered ProductCode |
| LootDrop | Exact official setup EXE | Exact installed version's setup EXE | Registered LootDrop.exe --uninstall, interactive (0.8.4 and later); validated uninsNNN.exe in the registered folder for older Inno installs |
| RustyLlama | Exact official setup EXE | Exact installed version's setup EXE | Registered RustyLlama.exe --uninstall, interactive |

RMPCS and LootDrop currently publish prereleases: select Beta on their cards. Beta includes stable releases too. Stable never silently falls back to beta. Repairs require the installed version's available asset; they do not upgrade. Unknown versions, downgrades, multiple registrations, incomplete inventory and a running target app block modifications. Missing program files retain the known registration for repair when a version is available. Portable copies are not adopted.

Downloads must match the curated repository, exact tag and expected installer filename. The GitHub asset must be uploaded and include bounded size and SHA-256 metadata. Downloads accept HTTPS only, with bounded redirects restricted to GitHub release storage, a 20-minute deadline and a 512 MiB cap. Corrupt or partial payloads are removed. No credentials, cookies or executable remote catalog configuration are used.

After downloading, DegenHub shows the operation, installed/target version, executable path, fixed arguments, official source and checksum. The user must explicitly acknowledge trust for each operation. GitHub's checksum establishes download integrity relative to that release, not independent publisher authenticity. This is the owner's unsigned-beta testing policy; it does not enable unattended execution or change the empty self-update signing trust list.

Before execution the service rescans registration and running-app state, rehashes the downloaded installer while holding it against writes/deletion, and rejects linked paths. Executables launch through Windows without a command shell or caller-supplied argument strings. RMPCS launch and MSI maintenance may request UAC. LootDrop 0.8.4 and later register under `HKCU\...\Uninstall\LootDrop`; DegenHub checks that key first and falls back to the old Inno `_is1` key. Inno uninstall commands are parsed into a validated executable path; arbitrary registry command strings are never executed.

One operation runs at a time. Download/preparation can be cancelled from the hub. After native setup starts, cancel in its own window: DegenHub waits and never kills setup or its rollback. The hub cannot close while an operation remains active. Files in app data, chats, models and settings are not directly deleted by the hub. Native uninstallers own any data-removal choices; review those choices, especially RustyLlama's interactive remove-data prompt.

A native zero exit alone is insufficient: the hub verifies expected registered version and program-file presence, or absence after uninstall. MSI restart codes are reported. The resulting status appears in Downloads and the window footer. Downloaded installers are removed at completion where filesystem permissions permit; failed cleanup may leave a non-running cached installer.

Version 0.2.1 adds private operations.json history under LocalAppData/DegenHub. It stores typed app IDs, actions, versions, stage boundaries, timestamps, a validated executable basename, native exit code and restart status. It stores no executable paths, signed URLs, credentials or arbitrary error text. History is capped at 64 entries/128 KiB, retaining unfinished operations when pruning completed history. Unknown/duplicate fields, unsupported records and invalid executable identities fail closed; the original file remains available for diagnosis.

Each operation holds a file lease across preparation, consent and native setup, preventing another hub instance for the same user from running concurrently. The starting-native boundary is flushed before process execution. After a crash, records remain unfinished: startup never replays a command or declares success from an incomplete record. Downloads offers an explicit review dialog. Mark reviewed requires the app/native setup to be closed and inventory to be readable; MSI process checks are deliberately conservative and may require waiting for Windows Installer to exit. Reviewed means acknowledged with an unconfirmed outcome. Any retry is a new plan with fresh validation and consent. The hub does not implement automatic rollback or native process takeover.

Tests use fixture HTTP, temporary non-executable bytes, fake inventory and a fake process runner. They do not prove actual app installation or repair on a clean Windows machine. Exercise install, upgrade, launch, repair, cancelled setup, reboot handling and uninstall in a disposable Windows VM before calling management stable. Dependency advisory auditing stays mandatory in CI.
