# DegenHub v1.0.9

- **Portable update ownership:** A matching publisher-signed installed-version package can establish ownership of an exact, previously unregistered portable installation. Modified, missing or unrelated files are preserved and uncertain updates are refused.
- **Interrupted uninstall recovery:** Setup checks damaged registered installs for associated, bounded quarantine evidence, reports incomplete recovery and leaves all files untouched. Historic quarantines do not block intact reinstalls.
- Unsupported or malformed recovery evidence is handled conservatively; recovery receipts do not authenticate file bytes.
- Native candidate passed 947 checks, including targeted recovery/portable update cases. A separate disposable process was terminated at the real quarantine commit callback; exact moved bytes and unrelated sentinel survived, and recovery was detected. No actual installed-app changes were involved.
- Windows Setup remains unsigned; the in-app update manifest is separately publisher-signed.

## Downloads

- Installer: DegenHub-Setup-1.0.9-x64.exe
- Portable: DegenHub-1.0.9-win-x64.zip
