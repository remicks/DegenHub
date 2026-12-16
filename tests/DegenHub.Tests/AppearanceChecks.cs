using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DegenHub.App;
using DegenHub.App.ViewModels;
using DegenHub.Core;
namespace DegenHub.Tests;

internal static class AppearanceChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        string[] familyOrder = ["Barlow", "Rajdhani", "Atkinson Hyperlegible", "Lato", "Poppins", "Hind", "PT Sans", "Oxygen",
            "Outfit", "Sora", "IBM Plex Sans", "Source Sans 3", "Montserrat", "Space Grotesk", "Inter", "Bowlby One", "Rubik Mono One", "Bungee", "Chicle", "Shrikhand",
            "Windows system", "Segoe UI", "Segoe UI Variable Text", "Aptos", "Calibri", "Tahoma"];
        check(AppearanceCatalog.Fonts.SequenceEqual(familyOrder), "Font pickers use all 20 shared offline fonts followed by OS choices");
        var unchangedFonts = (new Preferences { BodyFont = "Inter", HeadingFont = "Space Grotesk" }).Validate();
        check(unchangedFonts.BodyFont == "Inter" && unchangedFonts.HeadingFont == "Space Grotesk" && new Preferences().HeadingFont == "Outfit",
            "Font identities and the Outfit heading default survive picker reordering");
        check(AppearanceCatalog.Themes.Count == 53 && AppearanceCatalog.Themes.Select(t => t.Name).Distinct().Count() == 53, "Appearance includes all 53 distinct family palettes");
        var themedArt = AppearanceCatalog.Themes.Where(t => t.Background is not null).ToArray();
        check(themedArt.Length == 4 && themedArt.All(t => AppearanceCatalog.BackgroundFor(t.Name, true) is null) &&
            AppearanceCatalog.BackgroundFor("https://example.invalid/untrusted.jpg", false) is null,
            "Only four bundled backgrounds are offered and high contrast omits every one");
        check(AppearanceCatalog.Theme("Gold").Accent == "#EAC75F" && AppearanceCatalog.Theme("LootDrop Gold").Accent == "#DAA53B",
            "The suite and LootDrop Gold are distinct saved selections");
        foreach (bool light in new[] { false, true })
        {
            bool readable = true;
            foreach (var theme in AppearanceCatalog.Themes)
            foreach (var accent in new[] { theme.Accent, "#000000", "#FFFFFF", "#808080" })
            {
                var colors = AppearanceCatalog.Brushes(theme.Name, light, accent);
                foreach (string surface in new[] { "Canvas", "Rail", "Panel", "Input", "Hover" })
                    foreach (string ink in new[] { "Ink", "Muted", "AccentText" }) readable &= AppearanceCatalog.Contrast(colors[ink], colors[surface]) >= 4.5;
                if (theme.Background is not null)
                    foreach (string endpoint in new[] { "#000000", "#FFFFFF" })
                        foreach (string ink in new[] { "Ink", "Muted", "AccentText" })
                            readable &= AppearanceCatalog.Contrast(colors[ink], AppearanceCatalog.Mix(colors["Canvas"], endpoint, AppearanceCatalog.BackdropOpacity)) >= 4.5;
                readable &= AppearanceCatalog.Contrast(colors["OnGold"], colors["Gold"]) >= 4.5 && AppearanceCatalog.Contrast(colors["OnGold"], colors["AccentHover"]) >= 4.5;
            }
            check(readable, $"All {(light ? "light" : "dark")} palettes preserve text/action contrast, including extreme custom accents");
        }
        check(AppearanceCatalog.Rgb(12, 34, 56) == "#0C2238" && AppearanceCatalog.Components("#0C2238") == (12, 34, 56), "RGB and hexadecimal colors round-trip exactly");
        foreach (var invalid in new[] { new Preferences { BodyFont = "file:///C:/untrusted.ttf" }, new Preferences { HeadingFont = "https://untrusted/font" },
            new Preferences { TextSize = 0 }, new Preferences { TextSize = 99 }, new Preferences { NavigationWidth = 1 }, new Preferences { Density = "unknown" }, new Preferences { ThemeMode = "unknown" } })
        {
            try { invalid.Validate(); check(false, "Invalid appearance option"); }
            catch (InvalidDataException) { check(true, "Appearance validation rejects unapproved font/layout/mode values"); }
        }
        var alias = (new Preferences { Theme = "Degenerates Gold" }).Validate();
        check(alias.Theme == "Studio Gold" && AppearanceCatalog.Theme("Degenerates Gold") == AppearanceCatalog.Theme("Studio Gold"),
            "Saved Degenerates Gold settings keep the same palette under the shared Studio Gold name");
        check(new AppearanceProfile { Theme = "Degenerates Gold" }.ApplyTo(new Preferences()).Theme == "Studio Gold",
            "Older appearance profiles with the legacy theme key still import");
        var legacy = (new Preferences { Theme = "Light", Accent = "#ABCDEF" }).Validate();
        check(legacy.ThemeMode == "Light" && legacy.UseCustomAccent == true && legacy.BodyFont == "Source Sans 3", "Legacy light/custom-accent settings retain their appearance with safe font defaults");
        var store = new Store(); var model = MakeModel(store); await model.InitializeAsync(default);
        model.Theme = "Ocean Slate"; model.ThemeMode = "Light"; model.BodyFont = "Atkinson Hyperlegible"; model.HeadingFont = "Poppins";
        model.TextSize = 18; model.NavigationWidth = 280; model.Density = "Compact"; model.RoundedCorners = false; model.AlwaysOnTop = true;
        check(model.IsDirty && store.Writes == 0 && !model.UseCustomAccent && model.Accent == AppearanceCatalog.Theme("Ocean Slate").Accent, "Appearance previews change without saving and preset selection applies its accent");
        model.Accent = "#0C2238";
        check(model.UseCustomAccent && model.AccentRed == 12 && model.AccentGreen == 34 && model.AccentBlue == 56, "Hexadecimal editing updates RGB and selects custom accent");
        model.AccentRed = 50;
        check(model.Accent == "#322238", "RGB editing updates the custom hexadecimal accent");
        await model.SaveCommand.ExecuteAsync(null);
        check(!model.IsDirty && store.Value.BodyFont == "Atkinson Hyperlegible" && store.Value.HeadingFont == "Poppins" && store.Value.Density == "Compact", "Save persists theme/font/layout controls together");
        var loaded = MakeModel(store); await loaded.InitializeAsync(default);
        check(loaded.TextSize == 18 && loaded.NavigationWidth == 280 && loaded.AlwaysOnTop && !loaded.RoundedCorners && loaded.Accent == "#322238", "Appearance settings survive model reload");
        loaded.ResetAppearance();
        check(loaded.IsDirty && loaded.Theme == "Studio Gold" && loaded.TextSize == 14 && loaded.BodyFont == "Source Sans 3", "Reset changes only the appearance preview");
        loaded.DiscardCommand.Execute(null);
        check(loaded.BodyFont == "Atkinson Hyperlegible" && loaded.ThemeMode == "Light" && loaded.TextSize == 18, "Discard restores saved font, mode and text size");
        var sharedStore = new Store();
        var shared = MakeModel(sharedStore); await shared.InitializeAsync(default);
        shared.Theme = "Grandaddy Purple"; shared.BodyFont = "Inter";
        check(sharedStore.Writes == 0 && shared.IsDirty, "New palette and font stay in draft before Save");
        await shared.SaveAppearanceCommand.ExecuteAsync(null);
        shared.Theme = "Arctic Day"; shared.BodyFont = "Bungee";
        shared.DiscardAppearanceCommand.Execute(null);
        check(sharedStore.Writes == 1 && shared.Theme == "Grandaddy Purple" && shared.BodyFont == "Inter" &&
            sharedStore.Value.Theme == "Grandaddy Purple", "Explicit appearance save persists the shared theme and discard restores it");
        int writes = store.Writes; loaded.AccentRed = 999; await loaded.SaveCommand.ExecuteAsync(null);
        check(store.Writes == writes, "Inconsistent or out-of-range RGB cannot be saved");
    }
    public static void RunUi(Action<bool, string> check, bool screenshots)
    {
        foreach (string name in AppearanceCatalog.Fonts.Where(n => !AppearanceCatalog.IsSystemFont(n)))
        {
            var font = new Typeface(MainWindow.ResolveFont(name)).GlyphTypeface;
            check(font.FamilyName.Equals(name, StringComparison.OrdinalIgnoreCase), "Font resolves from approved resources: " + name);
            using var license = Avalonia.Platform.AssetLoader.Open(new Uri("avares://DegenHub.App/Assets/Fonts/" + MainWindow.FontLicenseFile(name)));
            using var reader = new StreamReader(license);
            check(reader.ReadToEnd().Contains("SIL OPEN FONT LICENSE", StringComparison.OrdinalIgnoreCase), "Complete font license is embedded: " + name);
        }
        void Settle() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var uiStore = new Store();
        var model = MakeModel(uiStore); var window = new MainWindow(model); window.Show(); Settle();
        model.Page = "Themes"; Settle();
        var palettePicker = window.GetVisualDescendants().OfType<ComboBox>().Single(c =>
            Avalonia.Automation.AutomationProperties.GetName(c) == "Family palette");
        palettePicker.Focus(Avalonia.Input.NavigationMethod.Tab); Settle();
        var backdrop = window.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "FamilyThemeBackground");
        foreach (var theme in AppearanceCatalog.Themes.Where(t => t.Background is not null))
        {
            palettePicker.SelectedItem = theme.Name; Settle();
            check(model.Theme == theme.Name && backdrop.IsVisible && backdrop.Source is not null && backdrop.IsHitTestVisible == false &&
                palettePicker.IsFocused && uiStore.Writes == 0, "Live bundled wallpaper previews without stealing focus or saving: " + theme.Name);
        }
        if (screenshots)
        {
            model.Theme = "Grandaddy Purple"; model.ThemeMode = "Dark"; model.BodyFont = "Inter"; Settle();
            using var botanical = window.CaptureRenderedFrame();
            botanical!.Save("artifacts/previews/DegenHub-Grandaddy-Purple-Dark-Inter.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            model.Theme = "Arctic Day"; model.ThemeMode = "Light"; Settle();
            using var arctic = window.CaptureRenderedFrame();
            arctic!.Save("artifacts/previews/DegenHub-Arctic-Day-Light.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        model.DiscardAppearanceCommand.Execute(null); Settle();
        check(model.Theme == "Studio Gold" && !backdrop.IsVisible && backdrop.Source is null && uiStore.Writes == 0,
            "Discard restores the saved palette and detaches the draft background");
        model.Page = "Themes"; model.Theme = "Forest Mist"; model.ThemeMode = "Light"; model.BodyFont = "Poppins"; model.HeadingFont = "Barlow"; model.Density = "Compact"; model.TextSize = 18; Settle();
        check(window.FontFamily.ToString().Contains("Poppins") && window.FontSize == 18 && Application.Current!.ActualThemeVariant == ThemeVariant.Light,
            "Rendered controls apply selected body font, size and light mode");
        check(window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Classes.Contains("heading") && t.FontFamily.ToString().Contains("Barlow")), "Rendered headings use the independent heading font");
        check(window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("navglyph")).All(t => t.FontFamily.ToString().Contains("Segoe")), "Changing fonts preserves navigation icon glyphs");
        check(window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Save appearance" && b.IsVisible && !b.GetVisualAncestors().OfType<ScrollViewer>().Any()), "Appearance Save remains outside scrolling content");
        model.AlwaysOnTop = true; Settle(); check(window.Topmost, "Always-on-top preview applies to the hub window");
        var red = window.GetVisualDescendants().OfType<NumericUpDown>().Single(n => Avalonia.Automation.AutomationProperties.GetName(n) == "Red");
        red.Value = 12; Settle();
        check(model.AccentRed == 12 && model.UseCustomAccent && model.Accent.StartsWith("#0C", StringComparison.Ordinal), "Rendered RGB editor updates the model and custom accent in both directions");
        var licenseButton = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Bundled font licenses");
        licenseButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        var licenseWindow = window.OwnedWindows.Single();
        check(licenseWindow.GetVisualDescendants().OfType<TextBox>().Any(t => t.Text?.Contains("SIL OPEN FONT LICENSE", StringComparison.OrdinalIgnoreCase) == true), "Font license dialog displays the selected embedded notice");
        licenseWindow.Close(); Settle();
        if (screenshots)
        {
            using var frame = window.CaptureRenderedFrame(); frame!.Save("artifacts/previews/Themes-Light.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "PageScroll");
            scroll.Offset = new Vector(0, 500); Settle();
            using var fonts = window.CaptureRenderedFrame(); fonts!.Save("artifacts/previews/Fonts-Preview.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            scroll.Offset = default; Settle();
        }
        model.ThemeMode = "System"; Settle();
        check(Application.Current!.RequestedThemeVariant == ThemeVariant.Default, "System mode delegates to the platform theme");
        model.ThemeMode = "Dark"; model.Theme = "Midnight Purple"; model.Page = "All Applications"; model.TextSize = 20; model.NavigationWidth = 300; model.SidebarSide = "Right"; window.Width = 800; Settle(); Settle();
        check(window.GetVisualDescendants().OfType<Button>().Count(b => b.Name == "ManagePrimary") == 3 && window.Bounds.Width == 800, "Large-text narrow layout retains all app actions");
        if (screenshots)
        {
            using var frame = window.CaptureRenderedFrame(); frame!.Save("artifacts/previews/Narrow-Large-Text.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        var navigation = window.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Home");
        model.Page = "Settings"; Settle();
        check(ReferenceEquals(navigation, window.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Home")), "Page changes reuse navigation controls while updating selection");
        var diagnostics = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PreviewDiagnostics");
        diagnostics.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        var reportDialog = window.OwnedWindows.Single();
        check(reportDialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportPreview").IsReadOnly &&
            reportDialog.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Copy JSON") &&
            reportDialog.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Save JSON file"), "Diagnostic preview exposes read-only content with explicit copy/save actions");
        if (screenshots)
        {
            using var report = reportDialog.CaptureRenderedFrame(); report!.Save("artifacts/previews/Diagnostics-Preview.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        reportDialog.Close(); Settle();
        model.Page = "Themes"; Settle();
        var exportProfile = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ExportAppearanceProfile");
        exportProfile.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        var profileDialog = window.OwnedWindows.Single();
        var profileText = profileDialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportPreview").Text!;
        check(profileText.Contains("BodyFont") && !profileText.Contains("Channels"), "Rendered profile export previews appearance without app settings");
        profileDialog.Close(); Settle(); model.Page = "Settings"; Settle();
        model.NavigationWidth = 320; window.Height = 560;
        foreach (var side in new[] { "Left", "Right" })
        {
            model.SidebarSide = side; Settle(); Settle();
            var save = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Save settings");
            var discard = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Discard settings");
            var footer = save.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("panel"));
            var dirty = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == model.ScopedDirtyText);
            Rect Bounds(Control control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
            check(Bounds(footer).Contains(Bounds(save)) && Bounds(footer).Contains(Bounds(discard)) && Bounds(footer).Contains(Bounds(dirty)), "Large-text settings footer fits Save, Discard and dirty state with " + side + " navigation");
            check(window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "PageScroll").Bounds.Height >= 100,
                "Short large-text windows retain usable scrolling content with " + side + " navigation");
        }
        if (screenshots)
        {
            using var frame = window.CaptureRenderedFrame(); frame!.Save("artifacts/previews/Settings-Narrow-Large-Text.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        window.RequestExit(); Settle();
    }
    private static MainViewModel MakeModel(Store store) => new(new Inventory(), new Releases(), store);
    private sealed class Store : IPreferencesStore
    {
        public Preferences Value = new(); public int Writes;
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((Value, (string?)null));
        public Task SaveAsync(Preferences value, CancellationToken token) { Writes++; Value = value.Validate(); return Task.CompletedTask; }
    }
    private sealed class Inventory : IInstallationInventory
    { public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult([], [])); }
    private sealed class Releases : IReleaseDiscovery
    { public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => Task.FromResult(new ReleaseResult(null, "Fixture only")); }
}
