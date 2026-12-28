# DegenHub v1.0.8

- **Safer installation and uninstall:** DegenHub validates its own program-file manifest and registered install folder before changing files. Unrelated files, shortcuts, registrations and retained recovery data are preserved.
- **More reliable rollback:** Update preparation records a durable recovery journal before replacing program files. Invalid or incomplete recovery information stops unsafe changes, and rollback retains the exact previous ownership manifest.
- **Transaction coordination:** Setup, update and uninstall coordinate ownership and install locks. Uninstall retains owned program files in a recovery folder with a receipt and reports optional cleanup issues separately.
- Older installations without a trustworthy ownership manifest are not automatically replaced. Keep the existing files and use the original installer or a reviewed manual migration.
- Windows Setup remains unsigned; the in-app update manifest is separately publisher-signed. Managed app update trust and supported quiet update pairs are unchanged.

## Downloads

- Installer: DegenHub-Setup-1.0.8-x64.exe
- Portable: DegenHub-1.0.8-win-x64.zip
