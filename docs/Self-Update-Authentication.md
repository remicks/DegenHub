# DegenHub self-update authentication - development stage

DegenHub discovers its own releases (manually, or at launch and every six hours when opted in) and installs a signed update with one confirmation, the same way RustyLlama does. Nothing installs without the user's click.

## Install flow

1. **Check DegenHub updates** finds the newest release in the chosen channel and verifies its signed manifest. Only then does **Install update** appear.
2. **Install update** asks once. On confirmation DegenHub re-verifies the manifest, downloads the package, and checks its exact size and SHA-256 against the signed values.
3. The package is hashed again immediately before extraction, then inspected: no path traversal, links, reserved folder names, oversized entries, or missing `DegenHub.App.exe`.
4. Each file the package replaces moves to `_previous-version` in the app folder. A journal records each step before it happens (written atomically) and is marked complete only after the last file, with `DegenHub.App.dll` and `DegenHub.App.exe` swapped last. Files outside the package are never touched. Any failure restores the backup, and restoring can safely be repeated after a partial failure. If an install is cut off (crash, power loss), the next start restores the previous files before any UI loads.
5. DegenHub starts the new executable with `--after-update <pid> --previous-version <version>` and exits. The new copy waits for the old process, clears `_update-trash`, and shows "Updated from X to Y". If the new copy cannot start, the previous files are restored.
6. **Restore previous version** puts the journaled files back and restarts. Uninstalling removes both update folders.

Installation is refused for network or linked app folders, development build output, and folders the user cannot write. `ExecutionPolicy.CanExecutePackage` stays false: there is still no unattended installation. After an update or restore, DegenHub updates its version in Windows Installed apps. An install from the old Inno installer keeps its original version there until DegenHub-Setup is run once.

The rest of this document describes the trust boundary that gates the flow above.

## Implemented boundary

- Official DegenHub release metadata is discovered without GitHub credentials.
- Stable excludes prereleases. Selecting Beta permits stable and prerelease entries.
- Checks are off by default. Saving the checkbox enables launch/periodic checks; merely previewing it does not. Unsaved channel changes suspend periodic checks.
- The DegenHub update channel defaults to Beta, because every release so far is published as a signed beta. A settings file that already names Stable keeps it. A Stable check that finds only beta releases says so and suggests choosing Beta, instead of reporting that no release exists.
- Exact manifest bytes are verified using RSA-PSS/SHA-256 against embedded SPKI public-key fingerprints.
- The signed manifest binds app, repository, version/tag, channel, Windows x64 architecture, asset name, byte count, SHA-256, source commit, monotonically increasing sequence and issuance/expiry.
- Unknown keys, invalid signatures, expired metadata, wrong identities, non-newer versions, sequence rollback/reuse, and a backward clock beyond five minutes are rejected.
- A separate atomic checkpoint per channel remembers the highest authenticated sequence and manifest hash, so checking Beta never blocks a lower-numbered Stable release. Beta continues from the shared checkpoint used before 0.2.16; Stable starts its own, and the "newer than installed" version check still refuses downgrades. The checkpoint records the manifest's signed issue time rather than the local clock, so a clock that once ran fast cannot lock out later updates. Invalid state blocks checks instead of silently resetting it.
- Only a verified manifest enables a download. Sources and each redirect are allowlisted, response sizes/deadlines bounded, and bytes streamed to a unique partial file with cancellation.
- Completed downloads must match signed size/hash. Metadata freshness and checkpoint are checked again after download before committing a uniquely named cache ZIP.
- Extraction and self-replacement happen only after the user confirms an authenticated update, as described above. There is no installer launch, elevation or unattended execution.

Since 0.2.15, Assets/update-trust.json pins one publisher key: RSA 3072, id `48a26a072af16da63b609634e664547dd7b80f48045e93887fcd92d6cbd00d81` (SHA-256 of its SubjectPublicKeyInfo). Its private half is kept offline on the maintainer's PC, encrypted with DPAPI for the maintainer's Windows account, with a backup kept off the PC. Automated tests use throwaway in-memory keys and synthetic bytes, and check that their signatures are refused by the shipped key.

## Offline signing workflow

1. Bump `Directory.Build.props` on `main` (through a reviewed pull request). "Publish unsigned beta" audits, builds and tests that exact commit, packages the installer and the self-contained portable ZIP, and attaches an UNSIGNED `update-manifest.json` for the ZIP (beta channel, 30-day expiry). Its sequence is derived from the version (major×10⁹ + minor×10⁶ + patch×10³ + beta number, or 999 for a final version), so it only grows. The workflow stops at a draft prerelease.
2. On the maintainer's PC, from a clean checkout of that `main` commit, run `./scripts/Sign-Release.ps1 -Version <version>`. It checks that the draft was built from this commit, that the installer, ZIP and lock record match `SHA256SUMS.txt`, and that the manifest names exactly this version, package size and hash, source commit and channel, with at least two days left before it expires.
3. The script signs the exact manifest bytes with RSA-PSS SHA-256, verifies the signature, uploads `update-manifest.sig.json` and publishes the release (it stays a prerelease). Publishing starts the Discord announcement, which waits for both manifest files. It then downloads the public manifest and signature without credentials and verifies them again.
4. A signed manifest can be checked independently: `dotnet tests/DegenHub.Tests/bin/Release/net10.0-windows/DegenHub.Tests.dll --verify-release <tag> update-manifest.json update-manifest.sig.json` verifies it against the shipped trust list.

`./scripts/Sign-Release.ps1 -NewKey` creates the key once and refuses to replace an existing one; `-Restore <backup.pem>` loads the backup on a rebuilt PC and refuses a key that doesn't match the pinned id. Never copy the private key into the repository, GitHub secrets, logs or chat. Replacing the key needs a reviewed release that pins both the old and new keys first.

ReleaseTools still offers `key-id` and PEM-based `sign` for manual use; the script signs from the DPAPI-protected key without writing a PEM to disk.

## Known limits

This is an exact-byte signed-target verifier, NOT a TUF client or a complete update trust system. It does not implement root thresholds, delegated roles, authenticated snapshot/timestamp metadata, key rotation/revocation, protected bootstrap, an execution helper, or recovery/rollback installation transactions. The original TUF-based trust-lifecycle design remains required before executing update packages.

The offline signature means the maintainer approved the exact package; it does not prove the package was built only from the reviewed source. `Sign-Release.ps1` compares the draft with its own `SHA256SUMS.txt` and manifest, which the same CI job produced, so a compromised workflow, runner or build-time dependency could produce a package that passes those checks and is then signed. Rebuilding the commit locally and comparing the ZIP hash before signing closes that gap; the script does not do it yet.

Same-user attackers can alter per-user state/cache/assemblies, and administrator compromise is outside this boundary. Local clocks and per-user checkpoints are not tamperproof. A signature does not certify source safety or reproducibility. Staged cache files must never be trusted for future execution without re-authentication.

State: %LOCALAPPDATA%/DegenHub/update-checkpoint-stable.json and update-checkpoint-beta.json (update-checkpoint.json is the pre-0.2.16 file Beta continues from). Cache: %LOCALAPPDATA%/DegenHub/Updates; downloads left over from a closed session are removed after a day. Symbolic links and junctions in these paths are refused; other reparse points such as OneDrive Files On-Demand folders are allowed. No private signing key is stored by the application.

A production key is pinned from 0.2.15. Releases published before 0.2.15 carry no signed manifest and are never installed in-app.

Local validation: the complete isolated runner passed 96 checks, including the existing foundation tests and new signature, freshness, identity, rollback, package-tampering, checkpoint and opt-in preference cases. Test keys were generated in memory and discarded. Headless Settings rendering was reviewed. Cached-package compilation passed with no warnings; current advisory auditing is performed again by CI because local network access remains unavailable.


## Portable copies without an ownership record

After the user confirms an incoming update, an untouched portable copy without a program-file manifest may download the exact publisher-signed archive for the running version to establish inventory. This separate historical proof is never an installable update: it has an exact-version requirement and distinct inventory result type, does not reset or advance checkpoints, and an expired historical manifest identifies only the already-present matching bytes. The incoming update must still be newer, signature-verified, unexpired and non-regressing under the normal policy. All existing program paths must be ordinary contained files and their lengths and SHA-256 digests must match the verified archive. No arbitrary extension, name or directory implies ownership. Unrelated extras remain unowned; a new-package collision with one of them refuses the update. Missing, changed, linked or unreadable program files, unreadable metadata, and pre-existing rollback/ownership evidence stop adoption. Under the install lease, ownership metadata is first written to a new, flushed temp file and published with a no-overwrite move; no program file is changed by inventory comparison. If the user cancels before the update or the historical package cannot be obtained, no ownership is inferred. Use a new dedicated folder for a manually extracted official package.

## Interrupted own-app removal

Setup now checks the current-user registration even when its executable is missing and looks only for bounded sibling quarantine receipts with exact registered-folder identity. It reports remaining quarantined files, occupied destination paths and missing/unaccounted paths. Receipts are local move plans, not authenticated backups. Setup stops for review instead of silently overwriting a partially removed install or deleting a stale registration. An empty old receipt from a fully compensated transaction is not treated as an active removal. An intact registered copy with all manifest-owned files present is not blocked by older retained quarantines for the same location. The check is repeated under registration and install leases immediately before copying files. No files, shortcuts or registry keys are modified by discovery.

If an ordinary receipt is unreadable, truncated, or beyond the metadata limit, Setup cannot associate it with a registered folder by parsing it. Only when the current registered copy has a missing path from its validated ownership manifest and that exact ordinary relative file is present in the exact-shaped physical sibling does the unresolved receipt corroborate an incomplete review. Setup stops without naming that sibling as an associated recovery candidate. It does not open those program files, follow linked paths, or infer ownership. A clearly valid receipt for another folder, an unassociated sibling without a receipt or without matching missing-file evidence, and a complete current install do not trigger this additional hold.

For an interrupted removal, preserve the original folder, receipt and quarantine, and review the precise candidate paths before restoring. Independently compare the source bytes and owned paths with the exact publisher-signed package or a known-good verified backup before moving any file. Preserve a verified backup copy elsewhere before moving reviewed files back into the original folder. Do not execute binaries from a quarantine or overwrite a new occupant. Associated or specifically corroborated ambiguous evidence is a reason to stop, not to infer ownership; no automatic restore or registration cleanup is offered. Once reviewed recovery has restored all moved program files, rerun Setup; it may proceed only when the recovery evidence no longer identifies quarantined file moves. Keep backups and unresolved evidence.
