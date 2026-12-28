using System.IO.Compression;
using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

internal static class MalformedDataTests
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var store = new Store(); var management = new BadManagement(); var self = new BadSelfUpdates();
        var model = new MainViewModel(new Inventory(), new BadReleases(), store, self, management) { ManagementConsent = new Consent() };
        await model.InitializeAsync(default);
        check(model.HistoryStatus.Contains("blocked") && model.Applications.Count == 3, "Malformed history is reported without closing the hub");
        model.Accent = "invalid"; await model.SaveCommand.ExecuteAsync(null);
        check(store.Writes == 0 && model.SaveStatus.Contains("Could not save"), "Invalid settings stay unsaved and produce a recoverable UI error");
        await model.CheckCommand.ExecuteAsync(null);
        check(model.Applications.All(a => a.Release is null && a.ReleaseStatus.Contains("failed")), "Malformed release metadata clears unsafe results without escaping the view model");
        await model.ManageAsync(model.Applications[0], AppAction.Install);
        check(management.Executions == 0 && !model.OperationBusy && model.OperationStatus.Contains("Fixture malformed"), "Invalid management plan data never reaches execution and releases busy state");
        var now = DateTimeOffset.UtcNow;
        await model.ReviewOperationAsync(new(Guid.NewGuid(), "rmpcs", AppAction.Uninstall, "1.0.0", null, now, now, OperationStage.NeedsReview));
        check(!model.OperationBusy && model.Status.Contains("Fixture malformed"), "Invalid recovery data is shown as an error without inventing a reviewed result");
        await model.SelfUpdateCheckCommand.ExecuteAsync(null);
        check(!model.SelfUpdateInstallAvailable && model.SelfUpdateStatus.Contains("Nothing was downloaded"), "Malformed self-update metadata leaves install disabled without an unhandled exception");
        var appFolder = Path.Combine(Path.GetTempPath(), "DegenHub-MalformedSelfUpdate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(appFolder); File.WriteAllText(Path.Combine(appFolder, "DegenHub.App.exe"), "fixture");
        File.WriteAllText(Path.Combine(appFolder, SelfUpdateInstaller.OwnershipManifestName), """["DegenHub.App.exe"]""");
        try
        {
            var host = new Host(appFolder); model.SelfUpdateHost = host;
            self.BadCheck = false;
            await model.SelfUpdateCheckCommand.ExecuteAsync(null);
            await model.SelfUpdateInstallCommand.ExecuteAsync(null);
            check(model.SelfUpdateInstallAvailable && !model.OperationBusy && host.Restarts == 0 &&
                model.SelfUpdateStatus.Contains("Save or discard"), "Self-update will not restart over an unsaved draft");
            model.DiscardAppearanceCommand.Execute(null);
            await model.SelfUpdateInstallCommand.ExecuteAsync(null);
            check(!model.SelfUpdateInstallAvailable && !model.OperationBusy && host.Restarts == 0 && model.SelfUpdateStatus.Contains("not installed") &&
                File.ReadAllText(Path.Combine(appFolder, "DegenHub.App.exe")) == "fixture", "Invalid update bytes remain a recoverable UI failure and never touch program files");
            var packages = Path.Combine(appFolder, "packages"); Directory.CreateDirectory(packages);
            self.Package = () =>
            {
                var zip = Path.Combine(packages, Guid.NewGuid().ToString("N") + ".zip");
                using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                    using (var writer = new StreamWriter(archive.CreateEntry("DegenHub.App.exe").Open())) writer.Write("updated");
                var bytes = File.ReadAllBytes(zip);
                return new(zip, "0.2.0", bytes.Length, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant());
            };
            host.FailRestart = true; host.HoldLockOnRestart = true;
            await model.SelfUpdateCheckCommand.ExecuteAsync(null); await model.SelfUpdateInstallCommand.ExecuteAsync(null);
            check(host.Restarts == 1 && !model.OperationBusy && !model.SelfUpdateStatus.Contains("was restored") && model.SelfUpdateStatus.Contains("also failed"),
                "When the updated app can't start and putting the old files back fails too, DegenHub says so instead of claiming a restore");
            host.Held?.Dispose(); host.Held = null; SelfUpdateInstaller.RestorePrevious(appFolder);
            host.HoldLockOnRestart = false;
            await model.SelfUpdateCheckCommand.ExecuteAsync(null); await model.SelfUpdateInstallCommand.ExecuteAsync(null);
            check(host.Restarts == 2 && model.SelfUpdateStatus.Contains("was restored") && File.ReadAllText(Path.Combine(appFolder, "DegenHub.App.exe")) == "fixture",
                "When only the restart fails, the previous version is put back and the message says so");
        }
        finally { Directory.Delete(appFolder, true); }
    }
    private sealed class Inventory : IInstallationInventory
    { public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult([], [])); }
    private sealed class Store : IPreferencesStore
    {
        public int Writes;
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((new Preferences(), (string?)null));
        public Task SaveAsync(Preferences value, CancellationToken token) { Writes++; return Task.CompletedTask; }
    }
    private sealed class BadReleases : IReleaseDiscovery
    { public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => throw new InvalidDataException("Fixture malformed release."); }
    private sealed class BadManagement : IAppManagement, IManagementActivity
    {
        public int Executions;
        public Task<ManagementPlan> PrepareAsync(AppDefinition app, AppAction action, ReleaseChannel channel, IProgress<ManagementProgress> progress, CancellationToken token) => throw new InvalidDataException("Fixture malformed plan.");
        public Task<ManagementResult> ExecuteAsync(ManagementPlan plan, IManagementConsent consent, IProgress<ManagementProgress> progress, CancellationToken token) { Executions++; throw new Exception("Must not execute."); }
        public Task<IReadOnlyList<OperationEntry>> ReadActivityAsync(CancellationToken token) => throw new InvalidDataException("Fixture malformed history.");
        public Task ReviewInterruptedAsync(Guid id, CancellationToken token) => throw new InvalidDataException("Fixture malformed review.");
    }
    private sealed class Consent : IManagementConsent
    { public Task<bool> ConfirmAsync(ManagementPlan plan, string details) => Task.FromResult(true); }
    private sealed class BadSelfUpdates : ISelfUpdateService
    {
        public bool BadCheck = true;
        public Func<VerifiedUpdatePackage>? Package;
        public Task<SelfUpdateResult> CheckAsync(ReleaseChannel channel, CancellationToken token) => BadCheck ? throw new InvalidDataException("Fixture malformed update.") : Task.FromResult(new SelfUpdateResult("Fixture only", "1.0.0", true, true));
        public Task<VerifiedUpdatePackage> DownloadAsync(CancellationToken token) => Package is { } make ? Task.FromResult(make()) : throw new InvalidDataException("Fixture malformed bytes.");
    }
    private sealed class Host(string folder) : ISelfUpdateHost
    {
        public int Restarts;
        public string AppDirectory => folder;
        public string CurrentVersion => "0.1.0";
        public Task<bool> ConfirmSelfUpdateAsync(string title, string message, string action) => Task.FromResult(true);
        public bool FailRestart, HoldLockOnRestart; public IDisposable? Held;
        public void RestartIntoInstalled(string previousVersion)
        {
            Restarts++;
            if (!FailRestart) return;
            // Another process holding the install lock makes the fallback restore fail, as a locked or quarantined file would.
            if (HoldLockOnRestart) Held = SelfUpdateInstaller.TryLockInstall(folder);
            throw new InvalidOperationException("Fixture could not start the updated app.");
        }
    }
}
