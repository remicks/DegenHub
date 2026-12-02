using System.Globalization;
namespace DegenHub.Core;

public sealed record SurfacePalette(string Canvas, string Rail, string Panel, string Input, string Ink, string Muted, string Edge, string Hover)
{
    public static SurfacePalette From(string values)
    {
        var p = values.Split(' ');
        if (p.Length != 8 || p.Any(v => !AppearanceCatalog.ValidHex(v))) throw new InvalidDataException("Invalid built-in palette.");
        return new(p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]);
    }
}
public sealed record ThemeChoice(string Name, string Accent, SurfacePalette Dark, SurfacePalette Light);
public static class AppearanceCatalog
{
    public static readonly string[] Modes = ["System", "Dark", "Light"];
    public static readonly string[] Densities = ["Comfortable", "Compact"];
    public static readonly string[] Fonts = ["Outfit", "Source Sans 3", "Barlow", "Rajdhani", "Atkinson Hyperlegible", "Lato", "Poppins", "Hind", "PT Sans", "Oxygen", "Sora", "IBM Plex Sans", "Montserrat", "Space Grotesk", "Inter", "Windows system"];
    private static readonly SurfacePalette DefaultDark = SurfacePalette.From("#111019 #171522 #211E2D #171522 #F4F0FF #AEA6BD #655871 #393047");
    private static readonly SurfacePalette DefaultLight = SurfacePalette.From("#F5F7FA #EDF1F6 #FFFFFF #F5F7FA #202938 #526174 #8492A6 #E7ECF3");
    public static IReadOnlyList<ThemeChoice> Themes { get; } = BuildThemes();
    private static IReadOnlyList<ThemeChoice> BuildThemes()
    {
        var list = new List<ThemeChoice>();
        void Add(string name, string accent, string? dark = null, string? light = null) => list.Add(new(name, accent, dark is null ? DefaultDark : SurfacePalette.From(dark), light is null ? DefaultLight : SurfacePalette.From(light)));
        Add("Degenerates Gold", "#EAC75F");
        Add("AMOLED Black", "#EAC75F", "#000000 #090909 #121212 #090909 #F4F4F5 #B7B7C0 #65656D #252529");
        Add("Dark", "#EAC75F", "#16191F #1C2028 #262C36 #1C2028 #F4F4F5 #BAC3CF #697588 #343D4B"); Add("Light", "#EAC75F");
        foreach (var (name, hex) in new[] { ("Midnight Purple", "#D58AFF"), ("Electric Blue", "#629BFF"), ("Neon Cyan", "#45DDEB"), ("Emerald Green", "#64E6BA"), ("Crimson Red", "#BE2B4E"), ("Sunset Orange", "#FFB66B"), ("Hot Pink", "#F07DBB"), ("Gold", "#EAC75F") }) Add(name, hex);
        Add("Ocean Slate", "#4EA5C7", "#101B24 #15232C #20323F #15232C #F2F9FC #A9BBC5 #647986 #2C4655", "#F1F6F8 #E8F0F4 #F9FCFD #E8F0F4 #1C2F3B #526174 #718395 #E1EBF0");
        Add("Nordic Frost", "#88A9D8", "#141B28 #1B2535 #263346 #1B2535 #EFF5FC #B7C8DF #71839C #34475D", "#F2F5FA #E9EEF6 #FBFCFF #E9EEF6 #25354C #53657E #7A899E #E2E9F4");
        Add("Forest Mist", "#57A68A", "#111E1A #192A24 #233A31 #192A24 #F0F8F2 #B2C9BC #718E7D #304C40", "#F3F7F3 #EAF2E9 #FCFEFB #EAF2E9 #273D2C #536B59 #7D927F #E0ECDF");
        Add("Warm Sand", "#B58B50", "#221C17 #2E251E #3C3026 #2E251E #FCF5E9 #D1BDA3 #9B856C #4B3C2D", "#FAF6EE #F4EDDF #FFFDF8 #F4EDDF #433526 #6E593F #99866C #EEE3D0");
        Add("Rose Quartz", "#C982A2", "#21171F #2D202A #3C2B37 #2D202A #FDF2FA #D4B5C9 #9E7A92 #4C3544", "#FBF4F8 #F6EAF1 #FFFBFE #F6EAF1 #4A3041 #705368 #9C8193 #EFDFE9");
        Add("Graphite", "#8E99A8", "#171A1E #22262C #2E343C #22262C #F4F6F9 #BEC7D2 #818E9E #3A424D", "#F3F5F7 #EBEFF3 #FDFEFE #EBEFF3 #2D3641 #546172 #84909E #E0E6ED");
        Add("Mono", "#71717A", "#111113 #18181B #222226 #18181B #F4F4F5 #A8A8B0 #6B6B74 #2C2C31", "#F6F6F7 #EFEFF1 #FFFFFF #EFEFF1 #18181B #52525B #8A8A93 #EAEAEC");
        Add("Ink & Paper", "#3F6FA8", "#10141A #161B22 #1F2630 #161B22 #EEF2F7 #A9B4C2 #687586 #28313D", "#F7F6F2 #F0EEE8 #FFFEFB #F0EEE8 #1E2A38 #4F5B69 #8B8F94 #EAE8E1");
        Add("Sage", "#6E9179", "#121614 #181E1B #212A25 #181E1B #EEF3EF #A9B7AE #6A7B70 #2A352F", "#F5F7F4 #EEF2EE #FFFFFF #EEF2EE #1F2B23 #4F5E54 #87958B #E7ECE7");
        Add("Clay", "#B07560", "#171312 #1F1917 #2A2220 #1F1917 #F6EFEC #BDACA6 #7F6D67 #352B28", "#F8F5F3 #F1ECE9 #FFFFFF #F1ECE9 #2E2421 #5F504B #95867F #EBE4E0");
        Add("Lilac Haze", "#8A80C0", "#141319 #1B1A22 #25232E #1B1A22 #F2F0F8 #B2ADC4 #716C85 #2E2B39", "#F7F6FA #F0EEF6 #FFFFFF #F0EEF6 #26233A #575270 #8F8AA5 #E9E6F2");
        Add("Obsidian Ice", "#72DDF7", "#090D14 #101722 #1A293B #0D1723 #F0F7FF #B5C5DA #647D98 #243B54");
        Add("Crimson Noir", "#FF647C", "#120C12 #1C111A #321D29 #1A111A #FFF1F5 #D7B7C4 #95717E #4B2B3C");
        Add("Forest Night", "#68E0B0", "#0B1512 #102019 #1D372B #10231B #EFFCF5 #B4D0C1 #6E907D #2B4D3D");
        Add("Arctic Day", "#1969C9", light: "#EFF5FB #E4EDF8 #FFFFFF #F5F8FC #15263C #405774 #7C91AA #DCE8F6");
        Add("Peach Cream", "#AC4C39", light: "#FFF3E9 #F9E6D8 #FFF9F2 #F6E8DC #3B2926 #705149 #A28476 #F0DACA");
        Add("Lavender Cloud", "#7353B6", light: "#F3EFFB #E7DFF6 #FBF8FF #EEE8F7 #302742 #655575 #9183A5 #DED5EE");
        Add("Mint Sorbet", "#23795F", light: "#EDF9F2 #DCEFE5 #F5FDF8 #E5F3EA #1C382D #486454 #7D9A89 #D6EBDD");
        Add("Rosewater", "#A24D76", light: "#FDF0F6 #F5DFEB #FFF7FB #F8E9F1 #412536 #735368 #A47E92 #EDD4E2");
        Add("Cyber Lime", "#CAFF42", "#10130C #171D10 #253018 #11190C #F3FFE4 #BACDA6 #7D9069 #334326");
        Add("Neon Arcade", "#FF5CE1", "#110D20 #1C1431 #30204D #181024 #FFF0FF #CDB7E9 #9275B2 #432D65");
        Add("Midnight Slate", "#91B4F8", "#10141D #171D29 #273345 #141C28 #F0F4FC #BAC7DA #7F91AA #35465E");
        Add("Amber Terminal", "#FFC46B", "#17130F #211A13 #362B1E #1D1811 #FFF5E5 #D9C6A9 #9B8466 #4A3B29");
        Add("Deep Ocean", "#50DFD1", "#08171D #0D222A #193E49 #0C222A #E9FAFF #AECBD4 #7194A0 #225563");
        Add("Paper Ink", "#42617F", light: "#F4F1EA #E8E3D9 #FAF8F1 #EAE6DD #242B35 #59616C #919494 #E2DDD2");
        Add("Periwinkle Dawn", "#4F5CB3", light: "#EDF1FE #DFE6F9 #F5F7FF #E5EAF9 #26304D #526183 #8895B5 #D8E0F5");
        Add("Neon Voltage", "#E6FF57", "#0B1113 #111D20 #1E343A #0E2025 #F0FDFF #B4D3D9 #73969E #2B474E");
        return list.AsReadOnly();
    }
    public static ThemeChoice Theme(string name) => Themes.FirstOrDefault(t => t.Name == name) ?? Themes[0];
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
    public static IReadOnlyDictionary<string, string> Brushes(string name, bool light, string accent)
    {
        var p = light ? Theme(name).Light : Theme(name).Dark;
        string[] backgrounds = [p.Canvas, p.Rail, p.Panel, p.Input, p.Hover];
        if (!ValidHex(accent)) accent = Theme(name).Accent;
        string on = Contrast(accent, "#000000") >= Contrast(accent, "#FFFFFF") ? "#000000" : "#FFFFFF";
        return new Dictionary<string, string> {
            ["Canvas"] = p.Canvas, ["Rail"] = p.Rail, ["Panel"] = p.Panel, ["Input"] = p.Input, ["Hover"] = p.Hover, ["Edge"] = p.Edge,
            ["Ink"] = Readable(p.Ink, backgrounds, light), ["Muted"] = Readable(p.Muted, backgrounds, light),
            ["Gold"] = accent, ["OnGold"] = on, ["AccentHover"] = Mix(accent, on == "#000000" ? "#FFFFFF" : "#000000", .12),
            ["AccentText"] = Readable(accent, backgrounds, light)
        };
    }
}
