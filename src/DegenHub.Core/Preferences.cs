namespace DegenHub.Core;

public sealed record Preferences
{
    public int SchemaVersion { get; init; } = 1;
    public string Theme { get; init; } = "Degenerates Gold";
    public string Accent { get; init; } = "#EAC75F";
    public string SidebarSide { get; init; } = "Left";
    public bool CompactNavigation { get; init; }
    public bool Animations { get; init; }
    public bool AutomaticSelfUpdateChecks { get; init; }
    public bool AutomaticAppUpdateChecks { get; init; }
    public int AppCheckIntervalHours { get; init; } = 6;
    public static readonly int[] AppCheckIntervals = [1, 6, 12, 24];
    public bool TrayEnabled { get; init; }
    public bool CloseToTray { get; init; }
    public ReleaseChannel SelfUpdateChannel { get; init; } = ReleaseChannel.Stable;
    public Dictionary<string, ReleaseChannel> Channels { get; init; } = new(StringComparer.Ordinal);
    public static readonly string[] Themes = ["Degenerates Gold", "AMOLED Black", "Dark", "Light"];
    public Preferences Validate()
    {
        if (SchemaVersion != 1 || !AppCheckIntervals.Contains(AppCheckIntervalHours) || CloseToTray && !TrayEnabled || !Enum.IsDefined(SelfUpdateChannel) || !Themes.Contains(Theme) || SidebarSide is not ("Left" or "Right") ||
            Accent is null || Accent.Length != 7 || Accent[0] != '#' || !Accent.AsSpan(1).ToArray().All(char.IsAsciiHexDigit) ||
            Channels is null || Channels.Count > 100 || Channels.Any(p => !BuiltInCatalog.Applications.Any(a => a.Id == p.Key) || !Enum.IsDefined(p.Value)))
            throw new InvalidDataException("Unsupported preferences.");
        return this with { Accent = Accent.ToUpperInvariant(), Channels = new(Channels, StringComparer.Ordinal) };
    }
}
public interface IPreferencesStore
{
    Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(Preferences preferences, CancellationToken cancellationToken);
}
