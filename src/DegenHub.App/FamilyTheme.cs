using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using DegenHub.Core;

namespace DegenHub.App;

/// <summary>
/// Puts a family palette, fonts and spacing into an application's resources. Shared by DegenHub.App and DegenHub-Setup
/// (linked into the setup project) so both look the same. Fonts load from whichever assembly includes this file.
/// </summary>
internal static class FamilyTheme
{
    private static readonly string FontAssembly = typeof(FamilyTheme).Assembly.GetName().Name!;
    public static FontFamily ResolveFont(string name)
    {
        if (!AppearanceCatalog.Fonts.Contains(name)) name = "Source Sans 3";
        return name switch {
            "Windows system" => new FontFamily("Segoe UI Variable Text, Segoe UI"),
            _ when AppearanceCatalog.IsSystemFont(name) => new FontFamily(name + ", Segoe UI"),
            _ => new FontFamily("avares://" + FontAssembly + "/Assets/Fonts#" + name)
        };
    }
    /// <summary>Applies the look and returns the brush values used, keyed like the app's resources.</summary>
    public static IReadOnlyDictionary<string, string> Apply(Application app, string theme, bool light, string accent, string bodyFont, string headingFont,
        int textSize, bool compact, bool rounded)
    {
        var colors = AppearanceCatalog.Brushes(theme, light, accent);
        foreach (var (key, value) in colors) app.Resources[key] = SolidColorBrush.Parse(value);
        app.Resources["BodyFont"] = ResolveFont(bodyFont); app.Resources["HeadingFont"] = ResolveFont(headingFont);
        int size = Math.Clamp(textSize, 12, 20);
        app.Resources["UiFontSize"] = (double)size; app.Resources["HeadingSize"] = size * 1.2857; app.Resources["TitleSize"] = size * 2d;
        app.Resources["SmallFontSize"] = Math.Max(11d, size * .86); app.Resources["IconSize"] = size * 1.2857;
        app.Resources["PanelPadding"] = new Thickness(compact ? 12 : 18);
        app.Resources["ControlPadding"] = compact ? new Thickness(10, 6) : new Thickness(14, 10);
        app.Resources["ControlHeight"] = compact ? 32d : 40d;
        app.Resources["CardRadius"] = new CornerRadius(rounded ? 14 : 0);
        app.Resources["ControlRadius"] = new CornerRadius(rounded ? 8 : 0);
        foreach (var fluent in app.Styles.OfType<FluentTheme>())
        {
            fluent.DensityStyle = compact ? DensityStyle.Compact : DensityStyle.Normal;
            foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                if (!fluent.Palettes.TryGetValue(variant, out var palette)) fluent.Palettes[variant] = palette = new ColorPaletteResources();
                palette.Accent = Color.Parse(accent);
            }
        }
        foreach (string suffix in new[] { "", "PointerOver", "Pressed" })
        {
            app.Resources["CheckBoxCheckBackgroundFillChecked" + suffix] = SolidColorBrush.Parse(suffix == "PointerOver" ? colors["AccentHover"] : accent);
            app.Resources["CheckBoxCheckGlyphForegroundChecked" + suffix] = SolidColorBrush.Parse(colors["OnGold"]);
            app.Resources["CheckBoxForegroundChecked" + suffix] = SolidColorBrush.Parse(colors["Ink"]);
            // Toggle switches use the accent too, like the app's checkboxes.
            app.Resources["ToggleSwitchFillOn" + suffix] = SolidColorBrush.Parse(suffix == "PointerOver" ? colors["AccentHover"] : accent);
            app.Resources["ToggleSwitchKnobFillOn" + suffix] = SolidColorBrush.Parse(colors["OnGold"]);
        }
        return colors;
    }
}
