# DegenHub — Research and Foundation Proposal

This is the original design snapshot. Its research-time statements describe that initial pass. See [current implementation status and next increments](Implementation-Status.md) for implemented behavior, the owner's unsigned-beta policy and remaining validation gates.

**Bad Decisions. Great Software.**  
**A Degenerates Inc. Project.**

Prepared December 1, 2026 (America/Chicago). Status: initial design proposal; no application implementation, installation, repository changes, or publication performed.

## 1. Findings from current applications

Research used live GitHub release metadata and source pinned to the latest published release commits. Local working folders were located but were not taken as authoritative. No stable release was returned for RMPCS or LootDrop: their full returned release lists contain 48 and 10 prereleases respectively. GitHub's latest-stable endpoint returns 404 for both. Do not mislabel them as stable.

| Application | Published reference | Source commit | UI/runtime | Distribution and identity |
| --- | --- | --- | --- | --- |
| Rusty's PC Toolkit | v0.14.18, prerelease | 1ee12606d35d593f9d5a8343f3fd2559075f94f8 | WPF, .NET 10 Windows; WinForms setup bootstrapper | Online/offline Setup EXEs wrapping MSI; online/offline portable ZIPs. MSI UpgradeCode `{C19B49F3-55BC-4427-AE35-3E1E27B732A5}`. |
| LootDrop version 2 | v0.8.0, prerelease | f76f8ca580fe4c8ad5c0c8038013e38736f108a6 | Avalonia 12.1.5, .NET 10, CommunityToolkit.Mvvm 8.4.2 | Per-user Inno Setup EXE and portable ZIP. AppId `{ED3AB605-01BD-4EE3-8BDD-5BEE14226B1F}`. |
| RustyLlama | v0.2.1, stable | c7e9ca65a51f4e0f6ad0d59ac3874a9e6910f069 | WPF, .NET 10 Windows, WebView2 chat | Custom per-user setup EXE and portable ZIP. HKCU uninstall entry named `RustyLlama`. |

### Reusable patterns

- RMPCS and RustyLlama share palette concepts, readable custom accents, embedded font choices, rounded navigation and a fixed Settings save footer outside the ScrollViewer. Reuse the behavior and tokens; their WPF controls cannot be dropped directly into Avalonia.
- LootDrop supplies an Avalonia/MVVM reference, a theme catalog with contrast correction, native themed ICO resources, remembered/resizable navigation, safe window placement and optional tray operation.
- Use one collapsible/resizable navigation rail, a footer layout toggle and Quit, clear selected-page treatment, and keyboard Back history. Avoid redundant Back buttons.
- Suggested typography: Outfit for headings and Source Sans 3 for body text, with Atkinson Hyperlegible as an accessibility choice. Retain font license notices. The supplied references favor clear sans-serif headings and compact readable labels; validate the chosen fonts in the actual interface.
- Existing update code provides useful bounded-download, redirect-validation, checksum, ZIP inspection and recovery patterns. Review and test isolated portions before reuse; do not copy assumptions about package authenticity.
- RMPCS's current setup uses a dark branded left rail and four steps: Requirements, Your preferences, Installation, Finished. RustyLlama uses a branded guided installer. LootDrop uses Inno Setup. DegenHub can unify visual language while preserving these independent install engines.

### Workflow observations

RMPCS has release build/package automation and separate Discord workflows. RustyLlama has build and release workflows. LootDrop's current tree has a Discord workflow plus local release build/audit scripts; a full CI build pipeline was not present in the inspected tree.

All reviewed release asset lists provide hashes/digests, but no detached publisher-signature metadata was found. LootDrop and RustyLlama explicitly describe releases as unsigned. RMPCS verifies Microsoft's runtime signatures, which does not authenticate RMPCS's outer release package. No released binaries were downloaded or Authenticode-tested in this research.

Discord announcements use release/download links and concise highlights. LootDrop explicitly limits highlights to three, disables all mentions, and waits until uploads finish. DegenHub should follow this format with gold embed color, the exact tagline, and no credential or webhook values in source. This proposal does not send a Discord message.

### Evidence

Pinned source and release references:

- [RMPCS v0.14.18 release](https://github.com/remicks/RMPCS-Windows/releases/tag/v0.14.18)
- [RMPCS project](https://github.com/remicks/RMPCS-Windows/blob/1ee12606d35d593f9d5a8343f3fd2559075f94f8/RMPCS.App/RMPCS.App.csproj), [navigation and settings footer](https://github.com/remicks/RMPCS-Windows/blob/1ee12606d35d593f9d5a8343f3fd2559075f94f8/RMPCS.App/MainWindow.xaml), [setup layout](https://github.com/remicks/RMPCS-Windows/blob/1ee12606d35d593f9d5a8343f3fd2559075f94f8/Bootstrap/SetupLayout.cs)
- [RMPCS MSI identity](https://github.com/remicks/RMPCS-Windows/blob/1ee12606d35d593f9d5a8343f3fd2559075f94f8/RMPCS.Packaging/PackageVersion.cs), [MSI authoring](https://github.com/remicks/RMPCS-Windows/blob/1ee12606d35d593f9d5a8343f3fd2559075f94f8/RMPCS.Packaging/Program.cs), [release workflow](https://github.com/remicks/RMPCS-Windows/blob/1ee12606d35d593f9d5a8343f3fd2559075f94f8/.github/workflows/release.yml)
- [LootDrop v0.8.0 release](https://github.com/remicks/LootDrop-Windows/releases/tag/v0.8.0)
- [LootDrop project](https://github.com/remicks/LootDrop-Windows/blob/f76f8ca580fe4c8ad5c0c8038013e38736f108a6/LootDrop.csproj), [installer](https://github.com/remicks/LootDrop-Windows/blob/f76f8ca580fe4c8ad5c0c8038013e38736f108a6/LootDrop-Installer.iss), [portable data layout](https://github.com/remicks/LootDrop-Windows/blob/f76f8ca580fe4c8ad5c0c8038013e38736f108a6/Services/AppPaths.cs)
- [LootDrop update validation](https://github.com/remicks/LootDrop-Windows/blob/f76f8ca580fe4c8ad5c0c8038013e38736f108a6/Services/UpdateService.cs), [branding provenance](https://github.com/remicks/LootDrop-Windows/blob/f76f8ca580fe4c8ad5c0c8038013e38736f108a6/Assets/Branding/PROVENANCE.md), [Discord formatting](https://github.com/remicks/LootDrop-Windows/blob/f76f8ca580fe4c8ad5c0c8038013e38736f108a6/.github/scripts/announce-release.mjs)
- [RustyLlama v0.2.1 release](https://github.com/remicks/RustyLlama/releases/tag/v0.2.1)
- [RustyLlama project](https://github.com/remicks/RustyLlama/blob/c7e9ca65a51f4e0f6ad0d59ac3874a9e6910f069/RustyLlama.App/RustyLlama.App.csproj), [installation registration](https://github.com/remicks/RustyLlama/blob/c7e9ca65a51f4e0f6ad0d59ac3874a9e6910f069/RustyLlama.Core/Installation.cs), [updates](https://github.com/remicks/RustyLlama/blob/c7e9ca65a51f4e0f6ad0d59ac3874a9e6910f069/RustyLlama.Core/Updates.cs), [release workflow](https://github.com/remicks/RustyLlama/blob/c7e9ca65a51f4e0f6ad0d59ac3874a9e6910f069/.github/workflows/release.yml)

## 2. Proposed technical architecture

Use .NET 10 and Avalonia for the Windows x64 hub, CommunityToolkit.Mvvm for view models, and Microsoft.Extensions.DependencyInjection at the composition root. Pin and audit supported versions when implementing; the inspected LootDrop version is a family reference, not a blanket dependency approval. Use BCL HTTP, JSON, cryptography and archive APIs where suitable.

| Component | Responsibility and boundary |
| --- | --- |
| App | Views, view models, navigation, themes, accessibility, tray. No direct installer execution. |
| Core | Typed catalog, versions, operation plans, channels, state machine, capability rules and recovery decisions. No platform side effects. |
| Infrastructure | Catalog trust, GitHub discovery, bounded downloads, verification, atomic state storage and sanitized logs. |
| Windows | Read-only inventory, MSI APIs, validated installer adapters, process checks, shortcuts, startup and native trust verification. |
| Privileged worker | Optional short-lived process for specifically approved machine-wide operations. No general command runner or permanent service. |
| Tests | Unit, hostile-input, integration, isolated UI and packaging checks. Machine changes only inside an explicit VM test suite. |

Execution sequence: discover → plan → show supported options → obtain user consent for selected work → queue/download → authenticate → stage → install → verify resulting identity/version → record outcome.

Keep a per-application operation lock and serialize installation work; parallel downloads may use a small configurable limit. If native Windows Installer is busy, wait with a bound or present a retry. A multi-app batch is not a cross-installer transaction: retain completed apps and report individual outcomes.

Persist operation IDs and stage boundaries atomically. After a crash, reconcile inventory and journals before resuming. Never automatically replay install/uninstall merely because a journal is incomplete. Cancellation during an MSI transaction requests native cancellation and waits for rollback; it never kills msiexec.

## 3. Proposed repository and directories

Proposed repository: `remicks/DegenHub`. Visibility has not been chosen and no remote repository was created. Begin private if a choice is needed before public sharing.

| Path | Contents |
| --- | --- |
| src/DegenHub.App | Avalonia views, view models, composition root, tray and resources |
| src/DegenHub.Core | Models, policies, operation planning and state machine |
| src/DegenHub.Infrastructure | HTTP, downloads, trusted metadata, stores and logs |
| src/DegenHub.Windows | Registry/MSI inventory, installer adapters, launching, platform interop |
| src/DegenHub.PrivilegedWorker | Optional narrow machine-operation boundary |
| tests/DegenHub.Tests | Policy, versioning, catalog, download and archive tests |
| tests/DegenHub.Windows.Tests | Isolated Windows integration and UI tests |
| catalog | Schema, non-production examples and onboarding documentation |
| assets/branding | Official source references, icon masters, variants and provenance |
| packaging | DegenHub setup and portable build definitions |
| docs | Architecture, threat model, compatibility, signing operations and VM plan |
| .github/workflows | Build, security, package and explicitly gated release workflows |

Include README, CHANGELOG, SECURITY, third-party notices and a license after the owner selects it. RMPCS contains GPLv3 license text. LootDrop and RustyLlama did not contain a root LICENSE in the inspected trees. Establish intended licensing before copying substantial source; reuse visual patterns and independently implement adapters meanwhile.

## 4. Branding and icon concepts

Confirmed wording: **DegenHub** / **Bad Decisions. Great Software.** / **A Degenerates Inc. Project.**

Proposed default palette: background #050607, rail #0C0E11, cards #14171B, borders #34383E, metallic gold #EAC75F, primary text #F4F4F5, secondary text #B6BCC5. Use flat readable gold controls; reserve metallic shading and faint electrical details for artwork. Verify contrast for text, disabled controls, selection and focus across all themes.

The user supplied two reference screenshots from **Installer Prompt Branding**, now visually reviewed in this conversation. The first shows a dark application dashboard with colorful cards, a dark branded installer with a warm accent, an angular gold crown on black, and a compact download queue. The second explicitly identifies these as inspiration rather than finished DegenHub assets, lists potential future additions, and recommends a separate DegenHub repository with independent application release cycles.

Use their composition and hierarchy as inspiration: near-black surfaces, restrained gold highlights, clean app cards, a focused branded installer and dense, readable download rows. Preserve each application's official icon colors while gold identifies DegenHub navigation and primary actions. Avoid carrying over the dashboard's heavy multicolor glow into every surface. The crown screenshot establishes an angular gold visual direction; it does not establish that the pictured mark is the official Degenerates Inc. logo or a production-ready icon master.

LootDrop includes unchanged official developer-supplied artwork at Assets/Branding/degenerates-inc-duo.png with provenance back to Discord Branding Pack/Server_Icons/03_Duo_Raccoon.png. Its existence and provenance were verified from source, but the image pixels were not inspected in this pass. It is a candidate reference, not proof of the approved standalone all-gold crown master.

| Concept | Appearance | Small-size behavior |
| --- | --- | --- |
| Crowned package — recommended | Gunmetal cube, gold package seam and download arrow, official crown above | Simplify cube and arrow at 16–24 px; retain crown silhouette only if legible |
| Crowned deployment tile | Rounded gunmetal tile, gold down-arrow entering an open package | Strong silhouette, minimal internal lines |
| Modular hub | Three connected package faces under the official crown | More ecosystem symbolism; likely less clear at tray sizes |

Do not redraw or generate a substitute official crown. Locate and visually confirm the official Degenerates Inc. source asset before composing final branding. Use the supplied screenshots as visual inspiration for original DegenHub icon concepts, then inspect and export transparent master, ICO 16/20/24/32/40/48/64/128/256, PNG and vector variants where practical. Confirm all embedded/taskbar/tray/setup/shortcut resources. No final icon or installer artwork is delivered at this design stage.

## 5. Main interface and installer concepts

Proposed desktop baseline: 1200 × 800 device-independent units, fitting the current display work area. Sidebar around 216 units expanded and 64 collapsed; content reflows to a list at narrow widths. Values are concepts to validate with DPI and accessibility tests.

| Region | Proposed contents |
| --- | --- |
| Upper-left header | DegenHub icon and name; tagline below; no crowded status badges |
| Navigation | Home, All Applications, Installed, Updates, Downloads; Settings, Themes, Help, About |
| Navigation footer | Collapse/expand or sidebar placement control, version and Quit |
| Home heading | Short ecosystem description, Check for updates and Update All |
| Home summary | Installed, Updates, Active downloads; counts reflect real inventory only |
| Main content | Featured applications, recently updated and installed quick launches |
| Application row/card | Official icon, description, installed/latest versions, explicit channel, size, status, applicable actions |
| Selection bar | Selected app count and Install selected / Update selected; per-app option review before queuing |
| Persistent operation area | Current stage, progress when known, download speed/ETA, cancellation and outcome |
| Settings and Themes footer | Save settings, unsaved state and discard preview; outside scrolling content |

Application details expose changelog and repository links plus repair/uninstall only when the adapter supports them. Search, channel/status filters, name/recent/version sorting and multi-selection apply consistently. Update All excludes skipped releases, blocked packages, unapproved beta channels and conflicts, with visible reasons.

Reference-driven layout details:

- Dashboard: one featured-app strip above a clean card grid. Use subdued individual app accent colors around official icons, readable version/status labels and a single prominent action per card. Keep secondary actions in details or an accessible menu.
- Installer: focused title, destination field with Browse, disk-space summary and fixed Back/Continue/Cancel controls. Use DegenHub gold for the primary action. During installation replace option content with real stages, progress and a clear outcome; do not invent percentage progress when an installer only reports an active stage.
- Downloads: compact rows with app/asset name, size, progress, speed, remaining time, state and appropriate pause/resume/cancel controls. Pause becomes available only where safe resume is supported. Provide keyboard access and an expanded detail view when columns cannot fit.
- Icon: angular gold crown, modular package and gunmetal treatment remain the intended composition. Simplify at tray sizes and keep electrical effects out of small utility glyphs.

Themes: Degenerates Gold, AMOLED Black, Dark, Light, plus family palettes such as Obsidian Ice, Crimson Noir, Forest Night and Lavender Cloud. Include custom RGB/hex accents, fonts, scale, animations, rail side, compact mode and theme-aware tray icons. Hardware rendering changes may require restart and only appear where supported.

Optional tray menu: Open DegenHub, installed-app shortcuts, update/download status, then **Check for Updates** immediately above **Exit**. Tray, start-with-Windows, auto-install and background behavior are opt-in. Use a timer only when a configured check is due; no busy polling.

DegenHub setup concept: branded rail with official gold crown and four stages, Welcome/Requirements → Your preferences → Installation → Finished. Keep destination, desktop/Start shortcuts, startup and launch-after choices explicit. Setup must show actual stage/progress, preserve data on upgrades, and never uninstall managed apps when removing DegenHub.

Recommend self-contained Windows x64 portable ZIP and per-user Inno Setup for DegenHub initially. This avoids a mandatory machine-wide runtime install and follows LootDrop's packaging family. Measure size against a framework-dependent option before finalizing. No MSI identity from an existing app is reused. RMPCS continues to use its own installer.

## 6. Application catalog proposal

Companion files: `catalog.schema.json` and `catalog.example.json`. These are design artifacts, not executable or trusted production catalogs. The example advertises the three apps but deliberately blocks installation and omits invented package signatures, hashes and publishers.

Schema v1 describes app IDs, descriptions, repository owner/name, icon target, allowed channels, architectures, minimum Windows version, adapter, detection identity, entry point, options, dependencies and a release-manifest target. It rejects extra fields and has no script, raw command line, installer switches, arbitrary registry path or executable-expression field.

Installer behavior comes from compiled, reviewed adapter profiles. Generic adapter families cover MSI, Inno, explicitly reviewed custom EXE and portable ZIP. Safe typed installer capabilities can be expanded without rebuilding for every application; a genuinely new executable behavior requires code review and a hub update.

The authenticated catalog may onboard new repositories through an approved targets delegation, so the repository list is not permanently compiled into DegenHub. The client still restricts transport hosts and generic capabilities. Catalog-signing keys cannot redefine the trust root, load plugins or authorize arbitrary commands.

JSON Schema is only structural validation. Semantic validation must also reject duplicate app IDs, cross-app identity collisions, unknown capabilities, unsupported adapters, incompatible scope/detection combinations, undelegated repository changes, unexpected launch targets and release channel inconsistencies. Reject duplicate JSON properties before deserialization. Bound document bytes, nesting, app counts, strings and icons.

A signed release manifest must bind app ID, repository, tag, source commit, channel, semantic version, monotonic security/release sequence, architecture, exact asset basename, byte length, SHA-256, adapter profile and expected publisher policy. Production enabling requires a separate strict schema and signature tests for that manifest. Do not trust a catalog boolean as proof of package authenticity.

## 7. Security and authenticity model

**Initial behavior: inventory, discovery and launch of verified local installations; package execution remains disabled until a trusted publishing path is established.**

Use The Update Framework (TUF) roles and verification rules for catalog and release-manifest distribution. Evaluate maintained .NET implementations against the specification and adversarial tests before choosing a dependency. Do not ship a partial home-grown protocol labeled TUF.

- Bundle an initial trusted root; keep root keys offline and use a recommended 2-of-3 threshold. The keys, custodians and recovery process remain to be established.
- Separate root, targets/release authorization, snapshot and timestamp roles. Protect online signing with an appropriate managed signer and protected release environment; never embed private keys in the app.
- Authenticate catalog, release manifests and icons as target files. Verify metadata versions, expiry, target lengths/hashes and delegated paths. Enforce anti-rollback persistence.
- Publisher approval signs exact package hashes and identities only after build/test evidence and source review. Authenticode becomes an additional required policy when that publisher has signing infrastructure.
- A valid Windows signature from any unrelated publisher is insufficient. Validate Windows trust plus approved publisher policy, timestamps and certificate rotation. Unknown revocation state fails required online verification.
- Do not infer authenticity from adjacent SHA256SUMS, GitHub release digests or TLS alone. A maintainer may authenticate existing reviewed exact release bytes by signing a manifest later; this does not turn those binaries into Authenticode-signed releases.
- Cache verified last-known-good data atomically. Expired metadata permits read-only browsing and local launch, but blocks new install/update execution until trust is refreshed. Do not silently override expiry for offline convenience.
- Restrict API to api.github.com and downloads to exact authorized repository/tag/asset paths. Revalidate each redirect against exact release CDN hosts, refuse credentials, non-HTTPS, alternate ports and unexpected paths. Do not use broad wildcard githubusercontent host trust.
- Keep the hub unelevated. Machine operations revalidate the signed plan and bytes in protected staging. A worker, if needed, validates its peer, operation nonce, current user and exact operation type using ACL-restricted IPC; reject generic paths/commands from callers.
- Prevent substitution between verification and execution using held file handles where supported, protected staging and immediate revalidation. A user-writable verified-path string alone is insufficient for elevation.
- Reject ZIP traversal, absolute/UNC/device paths, alternate data streams, reserved names, case collisions, symbolic links/reparse points and excessive entry counts/uncompressed sizes/compression ratios. Canonicalize destinations and verify ancestors before writes.
- Scan only declared install roots and approved uninstall locations. Treat registry uninstall strings as untrusted data. Construct operations from adapter identity rather than executing registry text.
- No telemetry, stored GitHub tokens, API secrets or webhook values. Keep logs bounded, omit signed URLs and credentials, and redact personal paths where practical.

Residual risks include compromised build/signing infrastructure, signing an unsafe package, malicious same-user modification of per-user installs, administrator compromise and clock manipulation. Signing cannot prove software is harmless. These boundaries need implementation tests and independent review before a release recommendation.

Primary design references: [TUF specification](https://theupdateframework.github.io/specification/latest/), [Windows Installer ProductVersion](https://learn.microsoft.com/en-us/windows/win32/msi/productversion), [UpgradeCode behavior](https://learn.microsoft.com/en-us/windows/win32/msi/using-an-upgradecode), [Avalonia MVVM and DI](https://docs.avaloniaui.net/docs/app-development/dependency-injection).

## 8. Compatibility concerns and solutions

| Concern | Proposed treatment |
| --- | --- |
| RMPCS machine-wide identity | Detect through MSI APIs using its existing UpgradeCode, inspect product state/version/location and ACLs. Default path is Program Files/Degenerates Inc/RMPCS. Preserve installer ownership; never invent a second MSI registration. |
| RMPCS elevation | Setup and normal toolkit launch require UAC. The hub remains standard-user. Do not move toolkit files to a per-user writable root or enable schedules/sensors through adoption. |
| RMPCS EXE wraps internal MSI | Published asset is EXE, not standalone MSI. Start with supported interactive setup. Native progress/repair integration requires an explicitly verified adapter contract; no guessed silent switches or private payload extraction. |
| RMPCS version comparisons | Separate release SemVer from MSI ProductVersion, whose first three fields govern upgrade comparison. Preserve UpgradeCode; author ProductCode and versions correctly. Never uninstall as an upgrade workaround. |
| LootDrop per-user install | Default is %LOCALAPPDATA%/Programs/LootDrop, lowest privilege. Match Inno AppId and executable identity in the current user's uninstall record; preserve %LOCALAPPDATA%/LootDrop data. Verify registry view/location on the VM. |
| LootDrop portable | A LootDrop-Data directory beside LootDrop.exe changes storage mode. Preserve it, exclude it from replacement deletion and avoid merging installed and portable identities. |
| RustyLlama per-user install | Default is %LOCALAPPDATA%/Programs/RustyLlama. HKCU Software/Microsoft/Windows/CurrentVersion/Uninstall/RustyLlama stores InstallLocation; supported app uninstall is --uninstall, with --quiet represented by a compiled profile only if validated. |
| RustyLlama settings/models | Setup source keeps data under %LOCALAPPDATA%/RustyLlama. Preserve models, chats, projects, memory, runtimes and any portable data root. Do not apply generic directory replacement or cleanup. |
| Adoption | Read-only detection first; show identity/version/scope. Adoption records an existing installation only when identities and compatibility match. Unverifiable installations stay visible as unverified and receive no mutation privileges. |
| Multiple copies/users | Key inventory by app, edition, scope, SID and canonical install root; display separate portable copies. Do not change another user's HKCU hive. |
| Existing self-updaters | Recheck version, running processes and installation locks immediately before applying a plan. Cancel stale plans if the app has already updated itself. |
| Beta-only apps | Show no stable version available for RMPCS/LootDrop. Beta selection is explicit and per-app. Update All does not cross the channel boundary. |
| Unsupported options | Hide or disable destination, shortcuts, startup or repair options the installed adapter cannot honor. Do not display a successful setting when the underlying installer ignored it. |
| Portable updates | Stage beside destination on the same volume, exclude declared user data, keep a recovery journal and previous managed files. Recover only this operation's owned files. |
| Self-update | Separate signed helper/installer process after hub exits, reverify and preserve state; suppress relaunch after reboot-required results. No loaded-binary overwrite. |

No Win32_Product enumeration because it can trigger Windows Installer consistency checks. No broad drive crawl. Repair means the installer's supported repair or reinstallation of authenticated owned program files with preserved data; it is not a universal capability.

## 9. Roadmap and validation gates

| Phase | Deliverable | Gate before advancing |
| --- | --- | --- |
| 1 — Research/foundation | This proposal, identity mapping, schema draft, missing-reference list, architecture and branding concepts | Resolve visual references, signing plan, repository visibility and license; approve direction |
| 2 — Interface/inventory | Dashboard, all requested navigation, themes, settings, official app icons and read-only installation detection | Build/audit passes; honest unverified states; keyboard/DPI/contrast review |
| 3 — Installation | Verified download queue, approved adapters, portable staging, adoption, uninstall/repair where supported | Signed test metadata; hostile-input tests; VM clean/install/upgrade/cancel/recovery cases |
| 4 — Updates/tray | Channels, skips, notifications, Update All, opt-in scheduling, self-update and tray | Concurrent self-updater tests, downgrade prevention, no forced closure or restart |
| 5 — Packaging/automation | Installer/portable packages, CI, security scans, provenance, signing and Discord formatting | Exact-source reproducibility checks; draft-only release test; explicit publication authorization |
| 6 — Hardening | Security review, VM compatibility, real desktop checks and measured performance | No unresolved release-blocking findings; reviewed evidence and owner release authorization |

Download baseline: two concurrent downloads, three bounded transient retries with jitter and Retry-After handling, cancellation, speed/ETA, configurable cache, cleanup and bandwidth cap. Resume only with matching ETag/Last-Modified validator and correct Content-Range; changed validators restart safely. Optional bounded range download is deferred until measurements show a benefit. Re-hash the complete result.

VM matrix: clean standard-user/admin install; current standalone adoption; upgrades from prior installed versions; same-version repair; individual and batch uninstall; parallel installed/portable copies; running apps; rejected UAC; reboot-required states; no disk space; locked files; interrupted download/stage/install/self-update; tampered packages and metadata; invalid/expired signatures; key rotation/revocation; downgrade/freeze/mix-and-match; hostile paths and reparse races; proxy/network/rate-limit/offline behavior; settings corruption/recovery; 100/125/150/200% and mixed-DPI; keyboard/screen reader/high contrast; uninstalling hub leaves apps intact.

Performance measurements: cold/warm launch over repeated runs, idle CPU/working set/handles, UI responsiveness during concurrent downloads, disk/network writes at idle, package sizes and extraction peaks. Publish hardware/environment/method and actual measurements; no unsupported performance claims.

CI proposal: PR build/tests and locked restore; dependency advisory failures; code analysis and secret scanning as available; Windows UI/package checks; exact-commit artifacts and integrity metadata. Protected manual release workflow creates a draft first; public publication is separately gated. Signing keys use approved secret-management/signing services. Discord announces only a successfully published approved release, with mentions disabled and at most three highlights.

### Potential future additions from the supplied reference

These are backlog proposals, not additions to the initial implementation commitment.

| Feature | Purpose | Prerequisite / proposed placement |
| --- | --- | --- |
| One-click setup | Restore a selected software collection on a fresh Windows installation | After verified batch installation; review the plan and retain UAC where required |
| Configuration migration | Export/import supported preferences across computers | Versioned app-specific adapters; exclude credentials, private chats and personal files by default |
| Offline installation bundles | Install authenticated packages without internet access | Defined offline trust/freshness policy; never silently bypass metadata expiry |
| Shared theme profiles | Apply consistent appearance across family applications | Explicit per-app support and versioned theme mapping; requires separately approved app changes |
| Application health checks | Find missing dependencies or damaged program files | Read-only checks first; repair only with authenticated packages and supported adapters |
| Experimental application catalog | Offer beta projects separately from stable apps | Build on signed catalog/channel controls; explicit opt-in and clear labels |
| Selective configuration backups | Preserve selected supported settings before upgrades | App-specific allowlists, retention limits and a verified restore path |
| Unified notifications | Centralize app update announcements | Extend the hub's update notifications with deduplication and per-app preferences |
| Custom installation profiles | Save gaming, development or maintenance app selections | Declarative app IDs and supported options only; no arbitrary commands or scripts |

DegenHub remains in its own repository. Each application retains its own release cycle and continues to run independently; hub/catalog releases do not force application releases.

## 10. Decisions and outstanding inputs

| Item | Recommendation / next input |
| --- | --- |
| Visual references | Both Installer Prompt Branding screenshots were supplied and reviewed. Their layout and styling direction is incorporated; the official Degenerates Inc. crown source still needs visual confirmation before final asset production. |
| Framework | Approve Avalonia/.NET 10, with patterns ported from WPF family apps. |
| Repository | Confirm intended visibility for remicks/DegenHub; no remote created yet. |
| License | Choose project license before substantial source reuse. GPLv3 is consistent with the inspected RMPCS license. |
| Authenticity | Approve the TUF-based publishing direction and identify who controls offline root keys and release signing. No signing credentials requested in chat. |
| First functional scope | Approve UI + read-only inventory/discovery first, then authenticated installation adapters. |
| DegenHub packaging | Per-user self-contained Inno Setup plus portable ZIP, subject to measured size comparison. |
| Publication | Explicit authorization remains required before any public release. Existing app repository edits require separate approval. |

## Verification performed for this proposal

Live release lists, pinned project files, installer identity/registration code, representative navigation/settings/theme source, updater verification code and release/Discord workflows were inspected. Official technical references were opened. Seven PowerShell Test-Json checks passed: the example validates and six negative cases reject arbitrary commands, unsafe icon paths, unknown adapters, a beta default, an invalid installer ID and incompatible portable scope. Results are in Catalog-Validation.txt. These structural checks do not test authenticity or a runtime catalog parser.

No app was built or launched, installer executed, release binary signature verified, VM test run, performance measured, official crown visually approved, or security certification completed. The schema is a proposal and does not itself implement a trust verifier.

