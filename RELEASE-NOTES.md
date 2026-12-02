# DegenHub v0.1.2-beta.1

- Browse Rusty's PC Toolkit, LootDrop and RustyLlama in one gold-themed dashboard.
- Check installed versions and releases, with separate Stable and Beta choices.
- Preview themes and save preferences using the fixed settings bar.

## Downloads

- **Installer:** DegenHub-Setup-0.1.2-beta.1-x64.exe - per-user setup, optional desktop shortcut.
- **Portable:** DegenHub-0.1.2-beta.1-win-x64.zip - extract the complete ZIP and run DegenHub.App.exe.
- Both include .NET 10.0.15 for Windows x64. No separate .NET installation is required.
- Windows 11 x64 is the current testing target. Portable program files need no installation; preferences still use the current user's LocalAppData folder.

## Beta status

This is an unsigned manual-testing prerelease. No publisher-signing keys are required to download or run it manually. Windows may display an unknown-publisher/SmartScreen warning; no security protection is disabled or bypassed.

Managed-app installation, launch, repair and uninstall, DegenHub self-update installation, and in-app downloads requiring publisher authentication remain disabled. The signing trust list is empty. Hash files detect byte mismatches; they are not proof of publisher identity.

Automated validation covers isolated logic, signature failure cases, preferences, network fixtures and headless UI. CI builds, audits dependencies, tests, packages and smoke-checks the self-contained app before release. Clean installer/upgrade/uninstall and real-desktop behavior still need testing. This beta is not a security certification.

## Feedback

Please report Windows version, screen scaling, app version, steps to reproduce and expected/actual behavior. Remove personal paths, credentials, chats, model data and webhook URLs from screenshots or logs before sharing. Report issues at https://github.com/remicks/DegenHub/issues.
