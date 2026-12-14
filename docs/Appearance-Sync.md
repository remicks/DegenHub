# Application-family appearance sync

The 0.2.3 beta expands DegenHub's appearance controls using the currently published family UI as a reference. Source references were verified against RMPCS v0.14.18 (1ee12606d35d593f9d5a8343f3fd2559075f94f8), LootDrop v0.8.0 (f76f8ca580fe4c8ad5c0c8038013e38736f108a6) and RustyLlama v0.2.1 (c7e9ca65a51f4e0f6ad0d59ac3874a9e6910f069). DegenHub's Avalonia controls are independently implemented; other app repositories and settings stay independent.

## Included controls

- 39 palettes: the existing DegenHub basics, the shared RMPCS/RustyLlama accent/minimal palette family, and additional LootDrop palette directions.
- System, Dark and Light modes. System follows Avalonia's platform theme and updates when that theme changes. Legacy Light/Dark/AMOLED settings keep their expected mode.
- Preset or custom accent, synchronized six-digit hex and bounded RGB editors. Invalid input retains the last valid preview and cannot be saved.
- Separate body and heading fonts: Barlow, Rajdhani, Atkinson Hyperlegible, Lato, Poppins, Hind, PT Sans, Oxygen, Outfit, Sora, IBM Plex Sans, Source Sans 3, Montserrat and Space Grotesk, followed by Windows system and the existing DegenHub-specific Inter option.
- Text sizes 12–20, Comfortable/Compact control spacing, rounded/square corners, expanded navigation width 180–320, existing left/right and compact navigation, and a window-only always-on-top preference.
- Live preview, fixed Save/Discard bar and Reset appearance preview. Reset affects appearance fields without enabling tray/check scheduling or changing application channels.
- A compact icon/name header, original app icons, accent-aware navigation glyphs, themed input/action states and narrow-window card/header reflow. Fonts never replace the Segoe navigation glyph font.

Palette tokens are shared across backgrounds, controls, hover surfaces, text and accent elements. Primary/secondary/accent text is adjusted to a minimum 4.5 contrast ratio over declared surfaces; primary-button text is selected for the chosen accent. Automated tests include black/white/gray custom accents in both modes across all palettes. These checks do not replace native high-contrast, screen-reader, mixed-DPI and real-desktop testing.

Only approved bundled font families and the installed Windows UI family can be selected. Preferences cannot provide a font file path or URL. There is no runtime font download or installation. Fourteen families have 28 unmodified TTF faces in Assets/Fonts; Inter comes from the locked Avalonia.Fonts.Inter package, and Windows system uses installed fonts. All 28 copied TTF Git blob hashes match the published family-app source assets. Retained provenance and Asset-Hashes.json record source and destination evidence.

Complete SIL Open Font License notices are embedded, accessible in Themes > Bundled font licenses and copied to the release licenses folder. The Inter notice is from https://raw.githubusercontent.com/rsms/inter/master/LICENSE.txt. Windows font binaries are not redistributed. The combined embedded asset faces total 7,057,260 bytes before compression.

This increment implements DegenHub appearance choices. Shared cross-application theme profiles, arbitrary background images/transparency, hardware-rendering controls and native dock/reserved-screen behavior require separately supported implementations; they are not exposed as non-working switches.
