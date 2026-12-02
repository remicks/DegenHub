# Third-party notices

DegenHub references these packages under their respective upstream licenses:

| Package family | Upstream |
| --- | --- |
| Avalonia, Fluent themes, Inter font integration, Headless | https://github.com/AvaloniaUI/Avalonia |
| CommunityToolkit.Mvvm | https://github.com/CommunityToolkit/dotnet |
| .NET runtime and libraries | https://github.com/dotnet/runtime |

The dependency lock files record exact direct and transitive versions and integrity hashes. A full distribution-license inventory remains part of the release gate.

Catalog icons originate from the developer's RMPCS, LootDrop and RustyLlama projects. See docs/Asset-Provenance.md. DegenHub does not grant third-party rights to those branding assets.

No existing application's installer or substantial source implementation is included in this foundation.

Outfit, Source Sans 3, Barlow, Rajdhani, Atkinson Hyperlegible, Lato, Poppins, Hind, PT Sans, Oxygen, Sora, IBM Plex Sans, Montserrat, Space Grotesk and Inter are provided under the SIL Open Font License 1.1. Complete original font notices are embedded in src/DegenHub.App/Assets/Fonts, readable from Themes > Bundled font licenses and copied into release distributions. Inter font bytes come from the locked Avalonia.Fonts.Inter package. DegenHub's Windows system font option and Segoe Fluent Icons glyphs use installed Windows fonts; Microsoft font binaries are not redistributed. See docs/Appearance-Sync.md and docs/Asset-Provenance.md.
