using System.Globalization;
using SuiteAppearance;
namespace DegenHub.Core;

public static class AppearanceCatalog
{
    public static readonly string[] Modes = ["System", "Dark", "Light"];
    public static readonly string[] Densities = ["Comfortable", "Compact"];
    public static readonly string[] Fonts = [.. SuiteAppearanceCatalog.BundledFonts, .. SuiteAppearanceCatalog.WindowsFonts];
    public static bool IsSystemFont(string name) => SuiteAppearanceCatalog.WindowsFonts.Contains(name);
    public static IReadOnlyList<SuiteTheme> Themes => SuiteAppearanceCatalog.Themes;
    public static string CanonicalThemeName(string name) => name == "Degenerates Gold" ? "Studio Gold" : name;
    public static SuiteTheme Theme(string name) => Themes.FirstOrDefault(t => t.Name == CanonicalThemeName(name)) ?? Themes[0];
    public static string? BackgroundFor(string name, bool highContrast) => highContrast ? null : Theme(name).Background;
    public static bool ValidHex(string? value) => value is { Length: 7 } && value[0] == '#' && value.AsSpan(1).ToArray().All(char.IsAsciiHexDigit);
    public static (int Red, int Green, int Blue) Components(string value) => ValidHex(value) ? (int.Parse(value.AsSpan(1, 2), NumberStyles.HexNumber), int.Parse(value.AsSpan(3, 2), NumberStyles.HexNumber), int.Parse(value.AsSpan(5, 2), NumberStyles.HexNumber)) : (234, 199, 95);
    public static string Rgb(int red, int green, int blue)
    {
        if (red is < 0 or > 255 || green is < 0 or > 255 || blue is < 0 or > 255) throw new ArgumentOutOfRangeException();
        return $"#{red:X2}{green:X2}{blue:X2}";
    }
    public static double Contrast(string first, string second)
    {
        static double Lum(string hex)
        {
            var (r, g, b) = Components(hex);
            static double Linear(int c) { double n = c / 255d; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); }
            return .2126 * Linear(r) + .7152 * Linear(g) + .0722 * Linear(b);
        }
        double a = Lum(first), b = Lum(second); return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
    public static string Mix(string start, string end, double amount)
    {
        var a = Components(start); var b = Components(end);
        return Rgb((int)Math.Round(a.Red + (b.Red - a.Red) * amount), (int)Math.Round(a.Green + (b.Green - a.Green) * amount), (int)Math.Round(a.Blue + (b.Blue - a.Blue) * amount));
    }
    public static string Readable(string start, IEnumerable<string> surfaces, bool light)
    {
        var backgrounds = surfaces.ToArray();
        for (int step = 0; step <= 100; step++) { var color = Mix(start, light ? "#000000" : "#FFFFFF", step / 100d); if (backgrounds.All(bg => Contrast(color, bg) >= 4.5)) return color; }
        return light ? "#000000" : "#FFFFFF";
    }
    public const double BackdropOpacity = .16;
    public static IReadOnlyDictionary<string, string> Brushes(string name, bool light, string accent)
    {
        var p = light ? Theme(name).Light : Theme(name).Dark;
        // Include both extrema of the artwork scrim over Canvas to keep direct text readable.
        string[] backgrounds = Theme(name).Background is null ? [p.Canvas, p.Rail, p.Panel, p.Input, p.Hover] :
            [p.Canvas, p.Rail, p.Panel, p.Input, p.Hover, Mix(p.Canvas, "#000000", BackdropOpacity), Mix(p.Canvas, "#FFFFFF", BackdropOpacity)];
        if (!ValidHex(accent)) accent = Theme(name).Accent;
        string on = Contrast(accent, "#000000") >= Contrast(accent, "#FFFFFF") ? "#000000" : "#FFFFFF";
        return new Dictionary<string, string> {
            ["Canvas"] = p.Canvas, ["Rail"] = p.Rail, ["Panel"] = p.Panel, ["Input"] = p.Input, ["Hover"] = p.Hover, ["Edge"] = p.Edge, ["Selection"] = p.Selection, ["SubtleEdge"] = p.SubtleEdge, ["SwitchOff"] = p.SwitchOff,
            ["Ink"] = Readable(p.Ink, backgrounds, light), ["Muted"] = Readable(p.Muted, backgrounds, light),
            ["Gold"] = accent, ["OnGold"] = on, ["AccentHover"] = Mix(accent, on == "#000000" ? "#FFFFFF" : "#000000", .12),
            ["AccentText"] = Readable(accent, backgrounds, light)
        };
    }
}
