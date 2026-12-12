# Application icon provenance

These files were copied unchanged from existing local application sources for catalog presentation. No existing application repository was modified.

| Destination | Source |
| --- | --- |
| src/DegenHub.App/Assets/rmpcs.png | remicks/RMPCS-Windows: Assets/RMPCS.png (local source copy) |
| src/DegenHub.App/Assets/lootdrop.png | remicks/LootDrop-Windows: Assets/lootdrop-gold.png (local source copy) |
| src/DegenHub.App/Assets/rustyllama.png | remicks/RustyLlama: RustyLlama.App/Assets/RustyLlama.png (local source copy) |

The images are the developer's existing application icons. Destination hashes are recorded in Asset-Hashes.json.

The company artwork Assets/degenerates-inc.png comes from the existing LootDrop Assets/Branding/degenerates-inc-duo.png master, resized from 512 to 400 px (Lanczos, lossless PNG) because DegenHub shows it at 200 px. Setup BMPs are proportional exports onto a dark canvas. The separate DegenHub crown-and-package icon was generated for this project; it is not a replacement company logo. It is exported as a 256px PNG and multi-size Windows ICO. scripts/Export-Branding.ps1 performs the technical Windows/setup exports from checked-in artwork.

Outfit and Source Sans 3 fonts are copied from existing LootDrop font assets with their SIL Open Font License notices. Segoe Fluent Icons uses the Windows-installed font, not a redistributed font binary.

Version 0.2.3 adds the remaining shared family fonts from RMPCS Assets/Fonts and Space Grotesk from LootDrop Assets/Fonts. All 28 TTF destination blobs match the published application-source assets at the commits recorded in Appearance-Sync.md. Fonts remain unmodified. OFL files use consistent Family-OFL.txt destination names, with full original notices retained. family-font-provenance.json retains the existing upstream font-source manifest. Inter is supplied through the locked Avalonia package; its official SIL notice is also included.
