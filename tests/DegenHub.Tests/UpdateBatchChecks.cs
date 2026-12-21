using DegenHub.App.ViewModels;
using DegenHub.Core;
namespace DegenHub.Tests;

internal static class UpdateBatchChecks
{
    private static AppVersion V(string text) => AppVersion.TryParse(text, out var value) ? value! : throw new Exception();
    internal static ManagementPlan Plan(AppDefinition app, string target = "1.0.0")
    {
        var version = V(target); var name = PackagePolicy.InstallerName(app, version);
        var release = new ReleaseInfo("v" + target, version, false, DateTimeOffset.UnixEpoch, 1, "Fixture") {
            Installer = new(name, $"https://github.com/{app.Repository}/releases/download/v{target}/{name}", 1, new string('0', 64)) };
        return new(app, AppAction.Update, new(app.Id, "0.1.0", @"C:\fixture\" + app.Executable, "Fixture", "Fixture"), release, "Update " + app.Name);
    }
    public static async Task RunAsync(Action<bool, string> check)
    {
        async Task<(MainViewModel Model, Manager Manager, Consent Consent)> Create(Preferences? value = null)
        {
            var manager = new Manager(); var consent = new Consent();
            var model = new MainViewModel(new Inventory(), new Releases(), new Store(value ?? new()), management: manager) { ManagementConsent = consent, UpdateBatchConsent = consent };
            await model.InitializeAsync(default); await model.CheckCommand.ExecuteAsync(null); return (model, manager, consent);
        }
        var f = await Create(); f.Consent.ApprovePlan = false;
        await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Prepared == 3 && f.Manager.Executed == 0 && f.Consent.Plans == 1 && f.Model.UpdateBatchOutcomes.All(o => o.State == "Not started"), "Cancelling aggregate review prepares metadata but starts no app");
        f = await Create(); f.Manager.FailPrepareAt = 2;
        await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 0 && f.Consent.Plans == 0 && !f.Model.OperationBusy, "An invalid preparation stops the whole plan before consent or execution");
        f = await Create(); f.Manager.SubstituteIdentity = true; await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 0 && f.Consent.Plans == 0, "A substituted app identity cannot enter an update plan");
        f = await Create(); await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 3 && f.Manager.MaximumActive == 1 && f.Consent.Individual == 3 && f.Model.UpdateBatchOutcomes.All(o => o.State == "Completed"), "Reviewed updates execute sequentially with individual consent and outcomes");
        check(!f.Model.OperationBusy && f.Model.Status.Contains("completed: 3"), "Finished plans release the operation guard and report their outcomes");
        f = await Create(); f.Consent.ApprovePlan = false;
        await f.Model.ReviewQuietUpdateBatchAsync();
        check(f.Consent.QuietPlans == 1 && f.Consent.Plans == 0 && f.Consent.Individual == 0 && f.Manager.QuietExecuted == 0, "Unapproved quiet review makes no execution request");
        f = await Create();
        await f.Model.ReviewQuietUpdateBatchAsync();
        check(f.Consent.QuietPlans == 1 && f.Consent.QuietSkipped == 2 && f.Consent.Plans == 0 && f.Consent.Individual == 0 && f.Manager.QuietExecuted == 1 &&
            f.Model.UpdateBatchOutcomes.Count(o => o.State == "Skipped") == 2, "Quiet review executes only eligible updates and never uses generic or per-app consent");
        f = await Create(); f.Manager.UnavailableAt = 3;
        await f.Model.ReviewQuietUpdateBatchAsync();
        check(f.Consent.QuietPlans == 1 && f.Manager.QuietExecuted == 1 && f.Consent.QuietSkipped == 2,
            "A later unavailable release preserves already-prepared eligible apps");
        f = await Create(); f.Manager.UnavailableAt = 3; f.Manager.InventoryChangedAt = 3;
        await f.Model.ReviewQuietUpdateBatchAsync();
        check(f.Consent.QuietPlans == 0 && f.Manager.QuietExecuted == 0,
            "Inventory differences are not eligible for skipping");
        f = await Create(); f.Manager.FailPrepareAt = 3;
        await f.Model.ReviewQuietUpdateBatchAsync();
        check(f.Consent.QuietPlans == 0 && f.Manager.QuietExecuted == 0,
            "Malformed release preparation stops a quiet batch, including an earlier prepared step");
        f = await Create(); f.Manager.BlockAll = true;
        check(!f.Model.CanReviewQuietUpdateBatch && f.Model.CanReviewUpdateBatch && f.Model.QuietUpdateSummary.Contains("0 of 3"),
            "Zero quiet candidates is visible without disabling the regular batch");
        var receipt = UpdateBatchReceipt.Format([new("lootdrop", @"C:\Users\secret", "Completed", @"C:\Users\secret")
            { FromVersion = "0.1.0", ToVersion = "1.0.0", RestartRequired = false },
            new("rmpcs", "secret", "Unconfirmed", "secret")]);
        check(receipt.Contains("LootDrop: 0.1.0 -> 1.0.0") && receipt.Contains("Execution unconfirmed") &&
              receipt.Contains("not requested") && !receipt.Contains("secret") && !receipt.Contains("Users"),
            "Local receipt excludes arbitrary names, messages and paths");
        f = await Create(); f.Consent.DeclineIndividualAt = 2; await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 2 && f.Model.UpdateBatchOutcomes[0].State == "Completed" && f.Model.UpdateBatchOutcomes[1].State == "Stopped" && f.Model.UpdateBatchOutcomes[2].State == "Not started", "Declining one app stops the remainder while preserving completed results");
        f = await Create(); f.Manager.RestartAt = 1; await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 1 && f.Model.UpdateBatchOutcomes[0].State == "Restart required" && f.Model.UpdateBatchOutcomes.Skip(1).All(o => o.State == "Not started"), "A required restart stops remaining installers");
        f = await Create(); f.Manager.FailExecuteAt = 2; await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 2 && f.Model.UpdateBatchOutcomes[0].State == "Completed" && f.Model.UpdateBatchOutcomes[1].State == "Unconfirmed" && f.Model.UpdateBatchOutcomes[2].State == "Not started", "Execution failure is unconfirmed and later apps are never started");
        f = await Create(); f.Consent.OnPlan = () => f.Model.CancelCommand.Execute(null); await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 0 && !f.Model.OperationBusy, "Cancellation after aggregate review prevents the first download or execution");
        f = await Create(); f.Model.Applications[0].Channel = ReleaseChannel.Beta; await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Prepared == 0 && f.Model.Status.Contains("Save or discard"), "Unsaved channel choices block aggregate preparation");
        f = await Create(); f.Consent.OnPlan = () => f.Model.Applications[0].Channel = ReleaseChannel.Beta; await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 0, "Changing channels during review invalidates execution");
        f = await Create(new Preferences { SkippedReleases = new() { ["rmpcs"] = "1.0.0" } }); await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Prepared == 2 && f.Manager.Executed == 2 && f.Model.UpdateBatchOutcomes.All(o => o.AppId != "rmpcs"), "Skipped versions are excluded from the update-all candidates");
        f = await Create(new Preferences { SkippedReleases = new() { ["rmpcs"] = "2.0.0" } }); f.Manager.Target = "2.0.0"; await f.Model.ReviewUpdateBatchAsync();
        check(f.Manager.Executed == 0 && f.Consent.Plans == 0, "Fresh metadata cannot introduce a previously skipped target into the plan");
        f = await Create(); f.Consent.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = f.Model.ReviewUpdateBatchAsync();
        await f.Model.ManageAsync(f.Model.Applications[0], AppAction.Launch); await f.Model.ReviewUpdateBatchAsync();
        check(f.Model.OperationBusy && f.Manager.Prepared == 3 && f.Manager.Executed == 0 && !f.Model.CanReviewUpdateBatch, "Plan review blocks individual actions and a second plan");
        f.Consent.Pending.SetResult(); await running;
        check(f.Manager.MaximumActive == 1 && !f.Model.OperationBusy, "The shared operation guard remains serialized through plan completion");
    }
    private sealed class Inventory : IInstallationInventory
    { public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult(BuiltInCatalog.Applications.Select(a => Plan(a).Installation!).ToArray(), [])); }
    private sealed class Releases : IReleaseDiscovery
    { public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => Task.FromResult(new ReleaseResult(Plan(app).Release, "Fixture")); }
    private sealed class Store(Preferences value) : IPreferencesStore
    {
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((value, (string?)null));
        public Task SaveAsync(Preferences next, CancellationToken token) => Task.CompletedTask;
    }
    private sealed class Consent : IManagementConsent, IUpdateBatchConsent, IQuietUpdateBatchConsent
    {
        public bool ApprovePlan = true; public int Plans, QuietPlans, QuietSkipped, Individual, DeclineIndividualAt; public Action? OnPlan; public TaskCompletionSource? Pending;
        public async Task<bool> ConfirmUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps)
        { Plans++; if (Pending is not null) await Pending.Task; OnPlan?.Invoke(); return ApprovePlan; }
        public Task<bool> ConfirmQuietUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps, IReadOnlyList<UpdateBatchOutcome> skipped) { QuietPlans++; QuietSkipped = skipped.Count; return Task.FromResult(ApprovePlan); }
        public Task<bool> ConfirmAsync(ManagementPlan plan, string details) => Task.FromResult(++Individual != DeclineIndividualAt);
    }
    private sealed class Manager : IAppManagement, IQuietUpdateManagement
    {
        public int Prepared, Executed, QuietExecuted, MaximumActive, FailPrepareAt, FailExecuteAt, RestartAt; private int active; public string Target = "1.0.0"; public bool SubstituteIdentity, BlockAll; public int UnavailableAt, InventoryChangedAt;
        public Task<ManagementPlan> PrepareAsync(AppDefinition app, AppAction action, ReleaseChannel channel, IProgress<ManagementProgress> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (++Prepared == FailPrepareAt) throw new InvalidDataException("Fixture metadata failure");
            var plan = Plan(SubstituteIdentity ? BuiltInCatalog.Applications[1] : app, Target);
            if (Prepared == InventoryChangedAt) plan = plan with { Installation = plan.Installation! with { Evidence = "Changed" } };
            if (Prepared == UnavailableAt) throw new UpdateReleaseUnavailableException(plan.Installation);
            return Task.FromResult(plan);
        }
        public string? QuietUpdateBlock(ManagementPlan plan, bool checkRunning = true) => !BlockAll && plan.App.Id == "lootdrop" ? null : "Not a supported fixture";
        public Task<ManagementResult> ExecuteReviewedQuietUpdateAsync(ManagementPlan plan, IProgress<ManagementProgress> progress, CancellationToken token)
        { QuietExecuted++; return Task.FromResult(new ManagementResult(true, false, "Fixture completed")); }
        public async Task<ManagementResult> ExecuteAsync(ManagementPlan plan, IManagementConsent consent, IProgress<ManagementProgress> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Executed++; MaximumActive = Math.Max(MaximumActive, ++active);
            try
            {
                if (Executed == FailExecuteAt) throw new IOException("Fixture execution failure");
                if (!await consent.ConfirmAsync(plan, "Fixture")) return new(false, false, "Declined");
                return new(true, Executed == RestartAt, "Fixture completed");
            }
            finally { active--; }
        }
    }
}
