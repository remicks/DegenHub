using DegenHub.App.ViewModels;
using DegenHub.Core;
namespace DegenHub.Tests;

internal static class SkippedReleaseChecks
{
    private static AppVersion Version(string value) => AppVersion.TryParse(value, out var version) ? version! : throw new Exception();
    public static async Task RunAsync(Action<bool, string> check)
    {
        foreach (var invalid in new[] { new KeyValuePair<string, string>("other", "1.0.0"), new("rmpcs", "v1.0.0"), new("rmpcs", "https://untrusted"), new("rmpcs", "1.0.0+build") })
        {
            try { (new Preferences { SkippedReleases = new() { [invalid.Key] = invalid.Value } }).Validate(); check(false, "Invalid skip preference"); }
            catch (InvalidDataException) { check(true, "Skipped releases require a known app and canonical version"); }
        }
        var store = new Store(); var releases = new Releases(); var model = new MainViewModel(new Inventory(), releases, store); await model.InitializeAsync(default);
        model.Theme = "Forest Mist"; model.BodyFont = "Poppins"; model.AutomaticAppUpdateChecks = true; model.Applications[0].Channel = ReleaseChannel.Beta;
        await model.CheckCommand.ExecuteAsync(null); var app = model.Applications[0];
        check(app.HasUpdate && app.CanSkipRelease, "Newer release initially appears as an available update");
        await model.SetSkippedReleaseAsync(app, false);
        check(app.IsCurrentReleaseSkipped && !app.HasUpdate && model.UpdateCount == "0" && app.LatestText == "1.0.0", "Skipping removes only that recommendation while retaining visible latest-version metadata");
        check(store.Value.Theme == "Degenerates Gold" && store.Value.BodyFont == "Source Sans 3" && !store.Value.AutomaticAppUpdateChecks && store.Value.Channels.GetValueOrDefault("rmpcs") == ReleaseChannel.Stable && model.IsDirty,
            "Saving a skip cannot commit unsaved appearance, scheduling or channel previews");
        model.Page = "Updates"; check(model.VisibleApplications.Count == 0, "Skipped version is excluded from the Updates page");
        model.Page = "All Applications"; check(model.VisibleApplications.Count == 3, "Skipped application remains available in the full catalog");
        var loaded = new MainViewModel(new Inventory(), releases, store); await loaded.InitializeAsync(default); await loaded.CheckCommand.ExecuteAsync(null);
        check(loaded.Applications[0].IsCurrentReleaseSkipped && loaded.UpdateCount == "0", "Exact skipped version survives model reload");
        releases.Latest = "2.0.0"; await loaded.CheckCommand.ExecuteAsync(null); app = loaded.Applications[0];
        check(app.HasUpdate && app.CanSkipRelease && app.SkippedVersion == "1.0.0", "A newer version is still offered after an older release was skipped");
        await loaded.SetSkippedReleaseAsync(app, true);
        check(!app.HasSkippedRelease && app.HasUpdate && store.Value.SkippedReleases.Count == 0, "Clearing a skip restores normal update recommendations");
        store.Fail = true; await loaded.SetSkippedReleaseAsync(app, false);
        check(app.SkippedVersion is null && app.HasUpdate, "Failed skip persistence does not hide the update"); store.Fail = false;
        await loaded.SetSkippedReleaseAsync(app, false);
        loaded.ResetAppearance(); loaded.DiscardCommand.Execute(null);
        check(app.IsCurrentReleaseSkipped && app.SkippedVersion == "2.0.0", "Appearance reset and discard preserve the separately saved skip");
        loaded.BodyFont = "Hind";
        store.Pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var save = loaded.SaveCommand.ExecuteAsync(null);
        var clear = loaded.SetSkippedReleaseAsync(app, true);
        check(!save.IsCompleted && !clear.IsCompleted, "A release preference waits for an in-flight settings write");
        store.Pending.SetResult(); await Task.WhenAll(save, clear);
        check(store.Value.BodyFont == "Hind" && store.Value.SkippedReleases.Count == 0 && !app.HasSkippedRelease, "Serialized settings/skip writes preserve both explicit changes");
        var themeBefore = store.Value.Theme; var channelApp = loaded.Applications[1]; loaded.Theme = "Forest Mist";
        channelApp.Channel = ReleaseChannel.Beta; await loaded.SaveAppChannelAsync(channelApp);
        check(store.Value.Channels.GetValueOrDefault(channelApp.Definition.Id) == ReleaseChannel.Beta && loaded.SavedAppChannelsSelected &&
            store.Value.Theme == themeBefore && loaded.Theme == "Forest Mist", "An app card's channel is saved at once, without committing other previews");
        store.Fail = true; channelApp.Channel = ReleaseChannel.Stable; await loaded.SaveAppChannelAsync(channelApp); store.Fail = false;
        check(channelApp.Channel == ReleaseChannel.Beta && loaded.SavedAppChannelsSelected && loaded.Status.Contains("Could not save"),
            "A channel that can't be saved goes back to the saved one instead of staying unsaved out of sight");
        check(!ExecutionPolicy.CanExecutePackage, "Skipped-release preferences grant no execution authority");
    }
    private sealed class Store : IPreferencesStore
    {
        public Preferences Value = new(); public bool Fail; public TaskCompletionSource? Pending;
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((Value, (string?)null));
        public async Task SaveAsync(Preferences value, CancellationToken token)
        {
            var pending = Pending; if (pending is not null) await pending.Task;
            if (Fail) throw new IOException("Fixture write failure."); Value = value.Validate();
        }
    }
    private sealed class Inventory : IInstallationInventory
    { public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult([new("rmpcs", "0.1.0", @"C:\fixture\RMPCS.exe", "Fixture", "Fixture")], [])); }
    private sealed class Releases : IReleaseDiscovery
    {
        public string Latest = "1.0.0";
        public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) =>
            Task.FromResult(new ReleaseResult(new("v" + Latest, Version(Latest), false, DateTimeOffset.UnixEpoch, 1, "Fixture"), "Fixture"));
    }
}
