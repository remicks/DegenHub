# DegenHub v1.0.3

- **Signed releases only:** Installs and updates now refuse family-app versions published before signing began. Every install or update must match a release signed with the app’s pinned publisher key, and an unsigned installer that runs as administrator (RMPCS before 1.0.9) is never run.
- One-click Launch now works for any RMPCS 2.0.0 or later. The installed files are checked against the signed release of the installed version; anything that can’t be verified still asks first.
- DegenHub no longer claims the previous version was restored when that restore failed. It says how to recover instead.
- Repairing an older LootDrop or RustyLlama version still works, behind a plain warning. Changing an app card’s channel is saved straight away, and screen readers now announce status, save and Setup messages.
- Windows Setup remains unsigned; the in-app update manifest is separately publisher-signed.

## Downloads

- Installer: `DegenHub-Setup-1.0.3-x64.exe`
- Portable: `DegenHub-1.0.3-win-x64.zip`
