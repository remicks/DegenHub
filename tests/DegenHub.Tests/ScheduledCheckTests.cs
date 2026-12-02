using DegenHub.App;
using DegenHub.App.ViewModels;
using DegenHub.Core;
namespace DegenHub.Tests;

internal static class ScheduledCheckTests
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var inventory = new Inventory(); var releases = new Releases(); var store = new Store();
        var model = new MainViewModel(inventory, releases, store); await model.InitializeAsync(default);
        var timer = new Timer(); using var scheduler = new InstalledUpdateScheduler(model, timer);
        timer.Fire(); await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(timer.Starts == 0 && releases.Calls.Count == 0, "Automatic installed-app checks default off with no timer or network access");
        model.AutomaticAppUpdateChecks = true; model.AppCheckIntervalHours = 1;
        timer.Fire(); await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(timer.Starts == 0 && releases.Calls.Count == 0 && !model.SavedAutomaticAppUpdateChecks, "Unsaved opt-in cannot schedule or send release requests");
        await model.SaveCommand.ExecuteAsync(null);
        check(timer.Starts == 1 && timer.Interval == TimeSpan.FromHours(1) && model.SavedAutomaticAppUpdateChecks, "Save enables one bounded interval timer");
        model.Theme = "Light"; await model.SaveCommand.ExecuteAsync(null);
        check(timer.Starts == 1, "Saving unrelated settings does not reset the scheduled interval");
        await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(releases.Calls.Count == 1 && releases.Calls[0] == ("rmpcs", ReleaseChannel.Stable) && model.Applications[1].Release is null,
            "Automatic check refreshes inventory and checks installed apps only using saved channels");
        model.Applications[0].Channel = ReleaseChannel.Beta;
        await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(releases.Calls.Count == 1, "Unsaved beta selection pauses scheduled requests");
        await model.SaveCommand.ExecuteAsync(null);
        await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(releases.Calls[^1] == ("rmpcs", ReleaseChannel.Beta), "Saved channel choice authorizes scheduled beta metadata checks");
        int count = releases.Calls.Count; model.OperationBusy = true;
        timer.Fire(); await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(releases.Calls.Count == count, "Active app operation pauses automatic checks"); model.OperationBusy = false;
        inventory.Warning = true; await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(releases.Calls.Count == count && model.AutomaticAppCheckStatus.Contains("incomplete"), "Incomplete inventory blocks scheduled release requests"); inventory.Warning = false;
        inventory.Empty = true; await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(releases.Calls.Count == count, "No installed apps means no scheduled release requests"); inventory.Empty = false;
        releases.Pending = new TaskCompletionSource<ReleaseResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var previousRelease = model.Applications[0].Release;
        var automatic = model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(releases.Calls.Count == count + 1 && !automatic.IsCompleted, "Fixture holds one automatic request in flight");
        await model.CheckCommand.ExecuteAsync(null);
        check(releases.Calls.Count == count + 1, "Manual and automatic release checks cannot overlap requests");
        model.AutomaticAppUpdateChecks = false; await model.SaveCommand.ExecuteAsync(null);
        releases.Pending.SetResult(new(new("v9.0.0", AppVersion.TryParse("9.0.0", out var late) ? late! : throw new Exception(), false, DateTimeOffset.UnixEpoch, 1, "Late fixture"), "Late fixture"));
        await automatic;
        check(!model.SavedAutomaticAppUpdateChecks && !timer.Running && ReferenceEquals(model.Applications[0].Release, previousRelease),
            "Saved disable stops timer, cancels work and rejects a late in-flight result");
        count = releases.Calls.Count; timer.Fire(); await model.AutomaticAppCheckCommand.ExecuteAsync(null);
        check(releases.Calls.Count == count, "Queued timer callback cannot send requests after saved disable");
        model.AppCheckIntervalHours = 0; model.AutomaticAppUpdateChecks = true; await model.SaveCommand.ExecuteAsync(null);
        check(!model.SavedAutomaticAppUpdateChecks && !timer.Running, "Invalid intervals cannot enable scheduling");
        try { (new Preferences { AppCheckIntervalHours = 999 }).Validate(); check(false, "Unbounded interval"); }
        catch (InvalidDataException) { check(true, "Preferences accept only reviewed interval choices"); }
        var launchStore = new Store { Value = new Preferences { AutomaticAppUpdateChecks = true, AppCheckIntervalHours = 6 } };
        var launchReleases = new Releases(); var launch = new MainViewModel(new Inventory(), launchReleases, launchStore);
        await launch.InitializeAsync(default);
        check(launchReleases.Calls.Count == 1, "Previously saved opt-in performs installed-app check at launch");
        scheduler.Dispose(); check(timer.Disposed, "Scheduler disposal stops and detaches its timer");
        check(!ExecutionPolicy.CanExecutePackage, "Scheduled discovery never enables unattended package execution");
    }
    private sealed class Inventory : IInstallationInventory
    {
        public bool Warning; public bool Empty;
        public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult(Empty ? [] : [new("rmpcs", "0.1.0", @"C:\fixture\RMPCS.exe", "Fixture", "Fixture")], Warning ? ["Fixture warning"] : []));
    }
    private sealed class Releases : IReleaseDiscovery
    {
        public List<(string, ReleaseChannel)> Calls { get; } = [];
        public TaskCompletionSource<ReleaseResult>? Pending;
        public ReleaseResult Result { get; } = new(new("v1.0.0", AppVersion.TryParse("1.0.0", out var v) ? v! : throw new Exception(), false, DateTimeOffset.UnixEpoch, 1, "Fixture"), "Fixture");
        public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token)
        { Calls.Add((app.Id, channel)); return Pending?.Task ?? Task.FromResult(Result); }
    }
    private sealed class Store : IPreferencesStore
    {
        public Preferences Value = new();
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((Value, (string?)null));
        public Task SaveAsync(Preferences next, CancellationToken token) { Value = next.Validate(); return Task.CompletedTask; }
    }
    private sealed class Timer : IAppCheckTimer
    {
        public int Starts; public bool Running; public bool Disposed; public TimeSpan Interval;
        public event EventHandler? Tick;
        public void Start(TimeSpan interval) { Starts++; Running = true; Interval = interval; }
        public void Stop() => Running = false;
        public void Dispose() { Running = false; Disposed = true; }
        public void Fire() => Tick?.Invoke(this, EventArgs.Empty);
    }
}
