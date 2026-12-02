# Updates and releases

Source repository: https://github.com/remicks/DegenHub

## Automation in this repository

Build and checks runs on main pushes and pull requests. It restores locked dependencies with NuGet vulnerability auditing enabled, builds Release, runs isolated checks and uploads synthetic UI previews. Its default token has read-only repository access. Actions are pinned to full commit IDs.

Dependabot proposes weekly NuGet and Actions updates. Pull requests still require review; they are not automatically merged.

Prepare draft release is a manually dispatched workflow on main. The requested tag must exactly match Directory.Build.props. It repeats the audit, build and checks, packages a framework-dependent Windows preview, records SHA-256/size/source commit, and creates a draft prerelease. It does not publish that draft, overwrite assets or send announcements.

## Auto-update foundation

A public repository supplies a stable release endpoint:
https://api.github.com/repos/remicks/DegenHub/releases

The hub now also discovers its own releases. Manual and opt-in scheduled checks, an experimental signed-manifest verifier, and non-executing package staging are implemented. The embedded key list is empty, so live downloads stay blocked. Restart/recovery, installation and the full trust lifecycle are not implemented. See [self-update authentication](Self-Update-Authentication.md).

Before enabling executable self-updates, establish signed catalog/manifest trust, key management, downgrade protection, package and publisher policy, and an independently running verified update helper. Adjacent hashes do not establish authenticity.

No signing secret, GitHub user credential or Discord webhook belongs in source. No additional secret is needed for the current CI or draft workflow. A release tool can sign manifest bytes offline with an operator-controlled key; no production key has been created or pinned. Do not place private signing keys in issues or chat.

Public binary releases still require an explicit release decision. A repository publication alone is not that decision.
