namespace DegenHub.Core;

/// <summary>Apply only edits relative to the caller's baseline, preserving unrelated newer values.</summary>
public static class PreferenceChanges
{
    public static Preferences Merge(Preferences baseline, Preferences desired, Preferences current)
        => MergeCore(baseline, desired, current, true);
    // Preview can contain an incomplete color entry. It must never be persisted without full validation.
    public static Preferences RebasePreview(Preferences baseline, Preferences desired, Preferences current)
        => MergeCore(baseline, desired, current, false);
    private static Preferences MergeCore(Preferences baseline, Preferences desired, Preferences current, bool validate)
    {
        baseline = baseline.Validate(); current = current.Validate();
        if (validate) desired = desired.Validate();
        T Edit<T>(T before, T after, T latest) => EqualityComparer<T>.Default.Equals(before, after) ? latest : after;
        // Related theme and tray settings move together so concurrent edits cannot produce invalid combinations.
        bool themeEdited = baseline.Theme != desired.Theme || baseline.Accent != desired.Accent ||
            baseline.ThemeMode != desired.ThemeMode || baseline.UseCustomAccent != desired.UseCustomAccent;
        bool trayEdited = baseline.TrayEnabled != desired.TrayEnabled || baseline.CloseToTray != desired.CloseToTray;
        var merged = current with {
            Theme = themeEdited ? desired.Theme : current.Theme,
            Accent = themeEdited ? desired.Accent : current.Accent,
            ThemeMode = themeEdited ? desired.ThemeMode : current.ThemeMode,
            UseCustomAccent = themeEdited ? desired.UseCustomAccent : current.UseCustomAccent,
            BodyFont = Edit(baseline.BodyFont, desired.BodyFont, current.BodyFont),
            HeadingFont = Edit(baseline.HeadingFont, desired.HeadingFont, current.HeadingFont),
            TextSize = Edit(baseline.TextSize, desired.TextSize, current.TextSize),
            Density = Edit(baseline.Density, desired.Density, current.Density),
            RoundedCorners = Edit(baseline.RoundedCorners, desired.RoundedCorners, current.RoundedCorners),
            AlwaysOnTop = Edit(baseline.AlwaysOnTop, desired.AlwaysOnTop, current.AlwaysOnTop),
            NavigationWidth = Edit(baseline.NavigationWidth, desired.NavigationWidth, current.NavigationWidth),
            SidebarSide = Edit(baseline.SidebarSide, desired.SidebarSide, current.SidebarSide),
            CompactNavigation = Edit(baseline.CompactNavigation, desired.CompactNavigation, current.CompactNavigation),
            Animations = Edit(baseline.Animations, desired.Animations, current.Animations),
            TrayEnabled = trayEdited ? desired.TrayEnabled : current.TrayEnabled,
            StartInTray = Edit(baseline.StartInTray, desired.StartInTray, current.StartInTray),
            CloseToTray = trayEdited ? desired.CloseToTray : current.CloseToTray,
            RememberWorkspace = Edit(baseline.RememberWorkspace, desired.RememberWorkspace, current.RememberWorkspace),
            AutomaticSelfUpdateChecks = Edit(baseline.AutomaticSelfUpdateChecks, desired.AutomaticSelfUpdateChecks, current.AutomaticSelfUpdateChecks),
            SelfUpdateChannel = Edit(baseline.SelfUpdateChannel, desired.SelfUpdateChannel, current.SelfUpdateChannel),
            AutomaticAppUpdateChecks = Edit(baseline.AutomaticAppUpdateChecks, desired.AutomaticAppUpdateChecks, current.AutomaticAppUpdateChecks),
            AppCheckIntervalHours = Edit(baseline.AppCheckIntervalHours, desired.AppCheckIntervalHours, current.AppCheckIntervalHours),
            Channels = MergeMap(baseline.Channels, desired.Channels, current.Channels),
            SkippedReleases = MergeMap(baseline.SkippedReleases, desired.SkippedReleases, current.SkippedReleases),
            AcknowledgedUpdates = MergeMap(baseline.AcknowledgedUpdates, desired.AcknowledgedUpdates, current.AcknowledgedUpdates)
        };
        return validate ? merged.Validate() : merged;
    }
    private static Dictionary<string, T> MergeMap<T>(Dictionary<string, T> baseline, Dictionary<string, T> desired, Dictionary<string, T> current)
    {
        var result = new Dictionary<string, T>(current, StringComparer.Ordinal);
        foreach (var key in baseline.Keys.Union(desired.Keys))
        {
            bool before = baseline.TryGetValue(key, out var old), after = desired.TryGetValue(key, out var value);
            if (before == after && (!after || EqualityComparer<T>.Default.Equals(old, value))) continue;
            if (after) result[key] = value!; else result.Remove(key);
        }
        return result;
    }
}
