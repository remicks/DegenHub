using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

internal static class UpdateNoticeChecks
{
    private static AppVersion V(string value) => AppVersion.TryParse(value, out var parsed) ? parsed! : throw new Exception();
    public static async Task RunAsync(Action<bool, string> check)
    {
        foreach (var record in new[] { new KeyValuePair<string, string>("other", "1.0.0"), new("rmpcs", "v1.0.0"), new("rmpcs", "https://untrusted"), new("rmpcs", "1.0.0+build") })
        {
            try { (new Preferences { AcknowledgedUpdates = new() { [record.Key] = record.Value } }).Validate(); check(false, "Invalid notice preference"); }
            catch (InvalidDataException) { check(true, "Dismissed notices require a curated app and canonical version"); }
        }
        var store = new Store(); var releases = new Releases(); var inventory = new Inventory();
        var model = new MainViewModel(inventory, releases, store); await model.InitializeAsync(default);
        check(!model.HasUpdateNotices, "No update notice is invented before release metadata is checked");
        await model.CheckCommand.ExecuteAsync(null);
        check(model.HasUpdateNotices && model.UpdateNoticeText.Contains("1.0.0") && !model.UpdateNoticeText.Contains(model.Applications[1].Name), "Update notices include only detected apps with newer versions");
        model.Search = "no match"; model.Filter = "Not detected"; model.ReviewUpdates();
        check(model.Page == "Updates" && model.Search == "" && model.Filter == "All" && model.VisibleApplications.Count == 1, "Review opens actual available updates and clears stale filters");
        model.Filter = "Not detected";
        check(!model.ShowCatalogFilter && model.VisibleApplications.Count == 1, "The Updates page ignores a saved filter instead of showing a contradictory empty list");
        model.Filter = "All";
        check(!model.CanCancel && !model.CancelCommand.CanExecute(null), "Cancel is disabled when nothing is running");
        check(model.Applications[0].PrimaryAction == AppAction.Update && model.Applications[0].ShowLaunchShortcut && model.Applications[0].ActionAccessibleName == "Update " + model.Applications[0].Name,
            "Launch stays available beside Update, and card actions name their app for screen readers");
        var selfModel = new MainViewModel(new Inventory(), new Releases(), new Store(), new SelfUpdates()); await selfModel.InitializeAsync(default);
        await selfModel.SelfUpdateCheckCommand.ExecuteAsync(null);
        check(selfModel.HasSelfUpdateNotice && selfModel.HasUpdateNotices && selfModel.UpdateNoticeText.Contains("DegenHub 9.9.9"), "A verified DegenHub update appears in the update banner");
        await selfModel.DismissUpdateNoticesAsync();
        check(!selfModel.HasSelfUpdateNotice && selfModel.SelfUpdateInstallAvailable, "Hiding the banner keeps the DegenHub update installable from Settings");
        model.Theme = "Forest Mist"; model.Applications[0].Channel = ReleaseChannel.Beta; await model.CheckCommand.ExecuteAsync(null);
        await model.DismissUpdateNoticesAsync();
        check(!model.HasUpdateNotices && model.UpdateCount == "1" && model.Applications[0].HasUpdate, "Dismissing a notice leaves the update recommendation and actions intact");
        check(store.Value.Theme == "Degenerates Gold" && store.Value.Channels.Count == 0 && model.IsDirty, "Dismissal preserves unsaved theme and channel previews");
        await model.CheckCommand.ExecuteAsync(null); check(!model.HasUpdateNotices, "Repeated checks do not reannounce a dismissed version");
        await model.SaveCommand.ExecuteAsync(null); model.DiscardCommand.Execute(null);
        check(store.Value.AcknowledgedUpdates["rmpcs"] == "1.0.0" && !model.HasUpdateNotices, "Settings save and discard preserve dismissed notice state");
        var loaded = new MainViewModel(inventory, releases, store); await loaded.InitializeAsync(default); await loaded.CheckCommand.ExecuteAsync(null);
        check(!loaded.HasUpdateNotices && loaded.UpdateCount == "1", "Dismissal survives a new hub session after a fresh metadata check");
        releases.Latest = "2.0.0"; await loaded.CheckCommand.ExecuteAsync(null);
        check(loaded.HasUpdateNotices, "A new release produces a new notice");
        await loaded.SetSkippedReleaseAsync(loaded.Applications[0], false);
        check(!loaded.HasUpdateNotices && loaded.UpdateCount == "0", "Skipped releases cannot produce update notices");
        await loaded.SetSkippedReleaseAsync(loaded.Applications[0], true);
        check(loaded.HasUpdateNotices, "Clearing a skip restores an undismissed notice");
        store.Fail = true; await loaded.DismissUpdateNoticesAsync();
        check(loaded.HasUpdateNotices && store.Value.AcknowledgedUpdates["rmpcs"] == "1.0.0", "Failed persistence leaves a notice unread"); store.Fail = false;
        store.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var dismiss = loaded.DismissUpdateNoticesAsync();
        releases.Latest = "3.0.0"; await loaded.CheckCommand.ExecuteAsync(null);
        store.Pending.SetResult(); await dismiss; store.Pending = null;
        check(loaded.HasUpdateNotices && store.Value.AcknowledgedUpdates["rmpcs"] == "2.0.0", "A release arriving during dismissal stays unread");
        loaded.BodyFont = "Hind"; store.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var save = loaded.SaveCommand.ExecuteAsync(null); dismiss = loaded.DismissUpdateNoticesAsync();
        check(!save.IsCompleted && !dismiss.IsCompleted, "Notice dismissal waits for an in-flight settings write");
        store.Pending.SetResult(); await Task.WhenAll(save, dismiss); store.Pending = null;
        check(store.Value.BodyFont == "Hind" && store.Value.AcknowledgedUpdates["rmpcs"] == "3.0.0" && !loaded.HasUpdateNotices, "Serialized writes retain both settings and dismissal");
        releases.Fail = true; await loaded.CheckCommand.ExecuteAsync(null);
        check(!loaded.HasUpdateNotices && loaded.UpdateCount == "0", "Failed metadata checks do not invent update notices"); releases.Fail = false;
        inventory.Installed = false; await loaded.ScanCommand.ExecuteAsync(null); await loaded.CheckCommand.ExecuteAsync(null);
        check(!loaded.HasUpdateNotices, "Removed apps do not produce update notices");
        var temp = Path.Combine(Path.GetTempPath(), "DegenHub-Notices-" + Guid.NewGuid().ToString("N"));
        try
        {
            var disk = new PreferencesStore(temp); await disk.SaveAsync(store.Value, default);
            var roundtrip = await disk.LoadAsync(default);
            check(roundtrip.Warning is null && roundtrip.Value.AcknowledgedUpdates["rmpcs"] == "3.0.0", "Strict atomic preferences round-trip dismissed versions");
        }
        finally { if (Directory.Exists(temp)) { foreach (var file in Directory.EnumerateFiles(temp)) File.Delete(file); Directory.Delete(temp); } }
    }
    private sealed class Inventory : IInstallationInventory
    {
        public bool Installed = true;
        public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult(Installed ? [new("rmpcs", "0.1.0", @"C:\fixture\RMPCS.exe", "Fixture", "Fixture")] : [], []));
    }
    private sealed class Releases : IReleaseDiscovery
    {
        public string Latest = "1.0.0"; public bool Fail;
        public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => Fail ? throw new InvalidDataException("Fixture") :
            Task.FromResult(new ReleaseResult(new("v" + Latest, V(Latest), false, DateTimeOffset.UnixEpoch, 1, "Fixture"), "Fixture"));
    }
    private sealed class SelfUpdates : ISelfUpdateService
    {
        public Task<SelfUpdateResult> CheckAsync(ReleaseChannel channel, CancellationToken token) => Task.FromResult(new SelfUpdateResult("Fixture", "9.9.9", true, true));
        public Task<VerifiedUpdatePackage> DownloadAsync(CancellationToken token) => throw new InvalidOperationException("Fixture never downloads.");
    }
    private sealed class Store : IPreferencesStore
    {
        public Preferences Value = new(); public bool Fail; public TaskCompletionSource? Pending;
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((Value, (string?)null));
        public async Task SaveAsync(Preferences value, CancellationToken token)
        { if (Pending is not null) await Pending.Task; if (Fail) throw new IOException("Fixture"); Value = value.Validate(); }
    }
}
