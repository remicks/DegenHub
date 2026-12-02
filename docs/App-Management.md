# Interactive app management

DegenHub 0.2 adds Install, Update, Launch, Repair and Uninstall for the three curated applications. The hub delegates to each app's existing setup rather than replacing program files itself. Existing app repositories and installers are unchanged.

| Application | Install/update | Repair | Uninstall |
| --- | --- | --- | --- |
| Rusty's PC Toolkit | Exact official RMPCS online setup EXE | Exact installed version's setup EXE, which repairs matching MSI | Windows Installer removal of registered ProductCode |
| LootDrop | Exact official Inno setup EXE | Exact installed version's setup EXE | Validated uninsNNN.exe in registered install directory |
| RustyLlama | Exact official setup EXE | Exact installed version's setup EXE | Registered RustyLlama.exe --uninstall, interactive |

RMPCS and LootDrop currently publish prereleases: select Beta on their cards. Beta includes stable releases too. Stable never silently falls back to beta. Repairs require the installed version's available asset; they do not upgrade. Unknown versions, downgrades, multiple registrations, incomplete inventory and a running target app block modifications. Missing program files retain the known registration for repair when a version is available. Portable copies are not adopted.

Downloads must match the curated repository, exact tag and expected installer filename. The GitHub asset must be uploaded and include bounded size and SHA-256 metadata. Downloads accept HTTPS only, with bounded redirects restricted to GitHub release storage, a 20-minute deadline and a 512 MiB cap. Corrupt or partial payloads are removed. No credentials, cookies or executable remote catalog configuration are used.

After downloading, DegenHub shows the operation, installed/target version, executable path, fixed arguments, official source and checksum. The user must explicitly acknowledge trust for each operation. GitHub's checksum establishes download integrity relative to that release, not independent publisher authenticity. This is the owner's unsigned-beta testing policy; it does not enable unattended execution or change the empty self-update signing trust list.

Before execution the service rescans registration and running-app state, rehashes the downloaded installer while holding it against writes/deletion, and rejects linked paths. Executables launch through Windows without a command shell or caller-supplied argument strings. RMPCS launch and MSI maintenance may request UAC. Inno uninstall commands are parsed into a validated executable path; arbitrary registry command strings are never executed.

One operation runs at a time. Download/preparation can be cancelled from the hub. After native setup starts, cancel in its own window: DegenHub waits and never kills setup or its rollback. The hub cannot close while an operation remains active. Files in app data, chats, models and settings are not directly deleted by the hub. Native uninstallers own any data-removal choices; review those choices, especially RustyLlama's interactive remove-data prompt.

A native zero exit alone is insufficient: the hub verifies expected registered version and program-file presence, or absence after uninstall. MSI restart codes are reported. The resulting status appears in Downloads and the window footer. Downloaded installers are removed at completion where filesystem permissions permit; failed cleanup may leave a non-running cached installer.

Tests use fixture HTTP, temporary non-executable bytes, fake inventory and a fake process runner. They do not prove actual app installation or repair on a clean Windows machine. Exercise install, upgrade, launch, repair, cancelled setup, reboot handling and uninstall in a disposable Windows VM before calling management stable. Dependency advisory auditing stays mandatory in CI.
