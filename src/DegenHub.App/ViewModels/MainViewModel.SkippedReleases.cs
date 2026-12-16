using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    private readonly SemaphoreSlim preferenceWriteGate = new(1, 1);
    private bool writingReleasePreference;
    public async Task SetSkippedReleaseAsync(AppCardViewModel app, bool clear)
    {
        if (writingReleasePreference || OperationBusy) { Status = "Finish the active operation first."; return; }
        if (!Applications.Contains(app) || !BuiltInCatalog.Applications.Contains(app.Definition)) return;
        string? version = clear ? null : app.CanSkipRelease ? app.Release?.Version.ToString() : null;
        if (!clear && version is null) { Status = "Check releases to choose a newer version to skip."; return; }
        writingReleasePreference = true; bool entered = false;
        try
        {
            await preferenceWriteGate.WaitAsync(); entered = true;
            var skips = new Dictionary<string, string>(saved.SkippedReleases, StringComparer.Ordinal);
            if (clear) skips.Remove(app.Definition.Id); else skips[app.Definition.Id] = version!;
            // Persist only this explicit release preference. Unsaved appearance/channels stay in preview.
            var next = (saved with { SkippedReleases = skips }).Validate();
            RebasePreferences(await store.UpdateAsync(saved, next, CancellationToken.None));
            app.SkippedVersion = version;
            Status = clear ? "Skipped update cleared for " + app.Name + "." : $"Skipped {version} for {app.Name}. Newer versions will still be offered.";
            SaveStatus = "Release preference saved. Other unsaved settings remain in preview.";
            CardsChanged(); PreferencesSaved?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { Status = "Could not save the skipped release. The previous preference remains in use."; }
        finally { if (entered) preferenceWriteGate.Release(); writingReleasePreference = false; }
    }
    /// <summary>
    /// Saves one app card's release channel as soon as it changes, like a skipped release. The card has no save bar, so a
    /// channel left unsaved would otherwise pause scheduled checks and update plans with no sign on the page that changed it.
    /// Other unsaved settings and appearance stay in preview.
    /// </summary>
    public async Task SaveAppChannelAsync(AppCardViewModel app)
    {
        if (loading || !Applications.Contains(app) || !BuiltInCatalog.Applications.Contains(app.Definition)) return;
        bool entered = false;
        try
        {
            await preferenceWriteGate.WaitAsync(); entered = true;
            var channel = app.Channel;
            if (channel == saved.Channels.GetValueOrDefault(app.Definition.Id)) return;
            var channels = new Dictionary<string, ReleaseChannel>(saved.Channels, StringComparer.Ordinal) { [app.Definition.Id] = channel };
            RebasePreferences(await store.UpdateAsync(saved, (saved with { Channels = channels }).Validate(), CancellationToken.None));
            Status = app.Name + " now uses the " + channel + " channel. Check for updates to see its releases.";
            CardsChanged(); PreferencesSaved?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            // Put the card back on its saved channel, so nothing is left unsaved out of sight.
            var previous = saved.Channels.GetValueOrDefault(app.Definition.Id);
            app.Channel = previous;
            Status = "Could not save " + app.Name + "'s channel, so it stays on " + previous + ".";
        }
        finally { if (entered) preferenceWriteGate.Release(); }
    }
}
