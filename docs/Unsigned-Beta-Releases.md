# Unsigned beta release process

The owner explicitly authorized unsigned beta prereleases for manual testing with friends. No signing key is required for manual downloads. This does not authorize unsigned automatic installation.

Publish unsigned beta runs on version changes on main or manual dispatch. It accepts a project version of the form major.minor.patch or major.minor.patch-beta.N. Both formats are published as unsigned testing prereleases; a numeric tag does not promote the release to stable. It restores and audits locked solution dependencies, builds, runs the isolated app and Discord-fixture checks, publishes a self-contained Windows x64 app with the .NET runtime set by `BundledRuntimeVersion` in Directory.Build.props, smoke-tests that packaged host, builds the per-user DegenHub-Setup EXE with that ZIP embedded and smoke-tests it, and records asset hashes and runtime-specific dependency locks. See [incremental publication](Beta-Publishing.md).

The workflow uploads every asset to a draft first, then publishes that draft as a GitHub prerelease. Assets are never overwritten. A failed/uncertain creation must be inspected before rerunning.

After publication, a separate reusable Discord workflow reads the published release notes, verifies installer/ZIP/checksum assets are uploaded and nonempty, formats at most three short highlights, disables all mention categories, and requires Discord's created-message acknowledgement. It does not print webhook credentials. The same workflow supports release-published events and manual validation/delivery. GitHub-token-created releases use the explicit reusable-workflow call because they do not trigger another release workflow automatically.

Repository secret: DISCORD_WEBHOOK_URL.
Configuration: https://github.com/remicks/DegenHub/settings/secrets/actions/new

Announcements use the existing RMPCS/RustyLlama family format: release title, installer/portable/checksum links, three concise highlights, full-release link and tagline footer. DegenHub uses gold. The script was adapted from remicks/RustyLlama/scripts/Announce-Release.ps1; no existing repository was changed.

## Beta testing limits

The installer is per-user, never asks for administrator rights, adds optional shortcuts, and keeps settings separate from program files. See [installer](Installer-Experience.md). Startup is not enabled. Uninstalling the hub does not remove managed apps or their data. The portable program files need no installation; preferences still use LocalAppData.

The installer and app are unsigned. Windows can show publisher/SmartScreen warnings. No Windows protection is bypassed. Interactive managed-app installation/update/launch/repair/uninstall requires individual confirmation and the checks in [app management](App-Management.md). Unattended package installation remains disabled. DegenHub installs its own update only after the user confirms, and only from a release whose manifest is signed with the pinned publisher key.

Setup and package-host smoke tests are not clean-install, upgrade or uninstall tests. Those still require the [native Windows/VM checklist](Native-Validation-Checklist.md). Testers should use RELEASE-NOTES.md for the current scope and report reproducible issues without private data.
