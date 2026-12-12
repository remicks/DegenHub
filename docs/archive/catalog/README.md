# Catalog draft

These files accompany the foundation proposal. They are not trusted production metadata and do not enable installation. No code reads them; the app's catalog is compiled into BuiltInCatalog. They were moved here from the top-level catalog folder.

- catalog.schema.json: draft 2020-12 structural schema; reject all unknown properties.
- catalog.example.json: identity examples for the three applications. All execution is blocked. Icon and release-manifest targets are proposed paths, not existing signed files. Windows 11 build 22000 is a proposed support floor, not a tested compatibility statement. Both channels are allowed to represent future releases; the stable default does not invent stable RMPCS/LootDrop releases.

No production hashes, key IDs, certificates or signing receipts are invented. Option flags are conservatively false until supported adapter contracts are verified. An installer may still present its own options interactively.

Required semantic validation beyond this schema:

1. Authenticate the catalog and all referenced targets through the approved trust chain; enforce metadata expiry, delegation and monotonic versions.
2. Reject duplicate JSON property names, duplicate app/distribution IDs and cross-application installer identity collisions.
3. Resolve each repository under its authorized signed delegation. Match release manifest app/repository/channel/architecture/version/security sequence and exact asset length/hash.
4. Match the reviewed adapter to installer family, scope, detection and launch identity. The rmpcs-interactive-v1 profile requires machine scope, the known MSI UpgradeCode and RMPCS.exe. The rustyllama-v1 profile requires user scope, its custom detection profile and RustyLlama.exe. These examples do not grant catalog authors new compiled profiles.
5. Validate all target paths and bounded image decoding; icons cannot load scripts/SVG external references. Enforce minimum hub/schema capabilities and reject unsupported entries.
6. Treat minimumWindowsVersion as a numeric version, never a lexical string. Compare semantic release versions separately from MSI ProductVersion and anti-rollback counters.
7. Reject reserved Windows filenames, unsafe package paths, links/reparse points and launch files outside the authenticated package inventory.
8. Resolve dependencies through a separately authenticated dependency catalog; never fetch arbitrary prerequisite scripts or URLs.
9. A release-manifest schema and signature verifier are required before authenticated-manifest-required can enable any operation. No runtime implementation is provided here.

Safe future onboarding: inspect official repository/source/installers; establish identity, data roots and supported options; select an existing reviewed adapter; authenticate icon and exact release manifest under an authorized targets role; run schema/semantic/negative tests and a VM install/upgrade/uninstall matrix; publish signed metadata. New execution behavior requires a reviewed client change. No raw command, argument, registry path, script or plugin field is accepted.
