namespace DegenHub.Core;

public sealed record Preferences
{
    public int SchemaVersion { get; init; } = 1;
    public string Theme { get; init; } = "Degenerates Gold";
    public string Accent { get; init; } = "#EAC75F";
    public string ThemeMode { get; init; } = "Dark";
    public bool? UseCustomAccent { get; init; }
    public string BodyFont { get; init; } = "Source Sans 3";
    public string HeadingFont { get; init; } = "Outfit";
    public int TextSize { get; init; } = 14;
    public string Density { get; init; } = "Comfortable";
    public bool RoundedCorners { get; init; } = true;
    public bool AlwaysOnTop { get; init; }
    public int NavigationWidth { get; init; } = 230;
    public string SidebarSide { get; init; } = "Left";
    public bool CompactNavigation { get; init; }
    public bool Animations { get; init; }
    public bool AutomaticSelfUpdateChecks { get; init; }
    public bool AutomaticAppUpdateChecks { get; init; }
    public int AppCheckIntervalHours { get; init; } = 6;
    public static readonly int[] AppCheckIntervals = [1, 6, 12, 24];
    public bool TrayEnabled { get; init; }
    public bool StartInTray { get; init; }
    public bool CloseToTray { get; init; }
    public bool RememberWorkspace { get; init; } = true;
    /// <summary>
    /// Beta by default: every DegenHub release so far is a signed beta, and Stable has nothing to offer until a stable
    /// release is published. Saved files keep whatever channel they already name.
    /// </summary>
    public ReleaseChannel SelfUpdateChannel { get; init; } = ReleaseChannel.Beta;
    public Dictionary<string, ReleaseChannel> Channels { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> SkippedReleases { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> AcknowledgedUpdates { get; init; } = new(StringComparer.Ordinal);
    public static readonly string[] Themes = AppearanceCatalog.Themes.Select(t => t.Name).ToArray();
    public Preferences Validate()
    {
        if (SchemaVersion != 1 || !AppCheckIntervals.Contains(AppCheckIntervalHours) || CloseToTray && !TrayEnabled || !Enum.IsDefined(SelfUpdateChannel) || !Themes.Contains(Theme) || SidebarSide is not ("Left" or "Right") ||
            !AppearanceCatalog.Modes.Contains(ThemeMode) || !AppearanceCatalog.Fonts.Contains(BodyFont) || !AppearanceCatalog.Fonts.Contains(HeadingFont) ||
            !AppearanceCatalog.Densities.Contains(Density) || TextSize is < 12 or > 20 || NavigationWidth is < 180 or > 320 ||
            Accent is null || Accent.Length != 7 || Accent[0] != '#' || !Accent.AsSpan(1).ToArray().All(char.IsAsciiHexDigit) ||
            Channels is null || Channels.Count > 100 || Channels.Any(p => !BuiltInCatalog.Applications.Any(a => a.Id == p.Key) || !Enum.IsDefined(p.Value)) ||
            !ValidVersionRecords(SkippedReleases) || !ValidVersionRecords(AcknowledgedUpdates))
            throw new InvalidDataException("Unsupported preferences.");
        return this with { Accent = Accent.ToUpperInvariant(), Channels = new(Channels, StringComparer.Ordinal), SkippedReleases = new(SkippedReleases, StringComparer.Ordinal), AcknowledgedUpdates = new(AcknowledgedUpdates, StringComparer.Ordinal),
            ThemeMode = Theme == "Light" ? "Light" : Theme is "Dark" or "AMOLED Black" ? "Dark" : ThemeMode,
            UseCustomAccent = UseCustomAccent ?? !Accent.Equals("#EAC75F", StringComparison.OrdinalIgnoreCase) };
    }
    private static bool ValidVersionRecords(Dictionary<string, string>? records) => records is not null && records.Count <= 100 &&
        records.All(p => BuiltInCatalog.Applications.Any(a => a.Id == p.Key) && AppVersion.TryParse(p.Value, out var version) && version!.ToString() == p.Value);
}
public interface IPreferencesStore
{
    Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(Preferences preferences, CancellationToken cancellationToken);
    async Task<Preferences> UpdateAsync(Preferences baseline, Preferences desired, CancellationToken token)
    {
        var (current, warning) = await LoadAsync(token);
        if (warning is not null) throw new InvalidDataException("Existing preferences must be recovered before saving changes.");
        var merged = PreferenceChanges.Merge(baseline, desired, current);
        await SaveAsync(merged, token);
        return merged;
    }
}
