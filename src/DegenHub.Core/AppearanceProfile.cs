namespace DegenHub.Core;

/// <summary>Only appearance is portable; channels, trust, scheduling and app state are never imported.</summary>
public sealed record AppearanceProfile
{
    public int SchemaVersion { get; init; } = 1;
    public string Theme { get; init; } = "Degenerates Gold";
    public string Accent { get; init; } = "#EAC75F";
    public string ThemeMode { get; init; } = "Dark";
    public bool UseCustomAccent { get; init; }
    public string BodyFont { get; init; } = "Source Sans 3";
    public string HeadingFont { get; init; } = "Outfit";
    public int TextSize { get; init; } = 14;
    public string Density { get; init; } = "Comfortable";
    public bool RoundedCorners { get; init; } = true;
    public int NavigationWidth { get; init; } = 230;
    public string SidebarSide { get; init; } = "Left";
    public bool CompactNavigation { get; init; }
    public Preferences ApplyTo(Preferences preferences)
    {
        if (SchemaVersion != 1) throw new InvalidDataException("Unsupported appearance profile version.");
        return (preferences with { Theme = Theme, Accent = Accent, ThemeMode = ThemeMode, UseCustomAccent = UseCustomAccent,
            BodyFont = BodyFont, HeadingFont = HeadingFont, TextSize = TextSize, Density = Density,
            RoundedCorners = RoundedCorners, NavigationWidth = NavigationWidth, SidebarSide = SidebarSide, CompactNavigation = CompactNavigation }).Validate();
    }
    public static AppearanceProfile From(Preferences preferences)
    {
        var value = preferences.Validate();
        return new() { Theme = value.Theme, Accent = value.Accent, ThemeMode = value.ThemeMode, UseCustomAccent = value.UseCustomAccent == true,
            BodyFont = value.BodyFont, HeadingFont = value.HeadingFont, TextSize = value.TextSize, Density = value.Density,
            RoundedCorners = value.RoundedCorners, NavigationWidth = value.NavigationWidth, SidebarSide = value.SidebarSide, CompactNavigation = value.CompactNavigation };
    }
}
