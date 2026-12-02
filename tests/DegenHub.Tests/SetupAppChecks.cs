using DegenHub.App.ViewModels;
using DegenHub.Core;
namespace DegenHub.Tests;

internal static class SetupAppChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        check(SetupAppRequest.ParseArguments([]).Count == 0 && SetupAppRequest.ParseArguments(["--setup-apps", "rmpcs,lootdrop,rustyllama"]).Count == 3, "Setup handoff accepts only an explicit curated app selection");
        foreach (var args in new[] { new[] { "--setup-apps", "" }, ["--setup-apps", "rmpcs,rmpcs"], ["--setup-apps", "https://example.invalid"],
            ["--setup-apps", "../rmpcs"], ["--setup-apps", "RMPCS"], ["--setup-apps", "rmpcs, lootdrop"], ["--setup-apps", "rmpcs", "--run"], ["--other", "rmpcs"] })
        {
            try { SetupAppRequest.ParseArguments(args); check(false, "Invalid setup handoff"); }
            catch (InvalidDataException) { check(true, "Unknown, duplicated, path-like or malformed setup arguments are rejected"); }
        }
        try { SetupAppRequest.ValidateChoices([new("rmpcs", (ReleaseChannel)99)]); check(false, "Invalid setup channel"); }
        catch (InvalidDataException) { check(true, "Unknown setup channels are rejected"); }
        var choices = new SetupAppChoice[] { new("rmpcs", ReleaseChannel.Stable), new("lootdrop", ReleaseChannel.Beta), new("rustyllama", ReleaseChannel.Stable) };
        async Task<(MainViewModel Model, Manager Manager, Inventory Inventory, Consent Consent, Store Store)> Create()
        {
            var manager = new Manager(); var inventory = new Inventory(); var consent = new Consent(); var store = new Store();
            var model = new MainViewModel(inventory, new Releases(), store, management: manager) { ManagementConsent = consent, UpdateBatchConsent = consent };
            await model.InitializeAsync(default); return (model, manager, inventory, consent, store);
        }
        var f = await Create(); f.Model.Theme = "Light"; f.Model.Applications[0].Channel = ReleaseChannel.Beta;
        await f.Model.ReviewSetupAppsAsync(choices);
        check(f.Manager.Actions.Count == 2 && f.Manager.Actions.All(a => a.Action == AppAction.Install) && f.Manager.Actions[0].App.Id == "lootdrop" && f.Manager.Channels[0] == ReleaseChannel.Beta, "Selected setup freshly scans inventory, skips installed apps and uses the locally chosen channel");
        check(f.Consent.Plans == 1 && f.Consent.Individual == 2 && f.Manager.MaximumActive == 1 && f.Model.UpdateBatchOutcomes.Count(o => o.State == "Completed") == 2 && f.Model.UpdateBatchOutcomes[0].State == "Already installed", "Selected apps have aggregate review, individual consent and sequential outcomes");
        check(f.Store.Saves == 0 && f.Model.Theme == "Light" && f.Model.Applications[0].Channel == ReleaseChannel.Beta && f.Model.IsDirty, "Setup choices do not save or overwrite unrelated appearance/channel previews");
        f = await Create(); f.Consent.Approve = false; await f.Model.ReviewSetupAppsAsync(choices);
        check(f.Manager.Executed == 0 && f.Consent.Plans == 1, "Cancelling selected-app review downloads or starts no app");
        f = await Create(); f.Inventory.Warnings = true; await f.Model.ReviewSetupAppsAsync(choices);
        check(f.Manager.Actions.Count == 0 && f.Manager.Executed == 0 && !f.Model.OperationBusy, "Incomplete setup inventory blocks all preparation/execution and releases the operation guard");
        f = await Create(); await f.Model.ReviewSetupAppsAsync([choices[0]]);
        check(f.Manager.Executed == 0 && f.Consent.Plans == 0 && f.Model.UpdateBatchOutcomes.Single().State == "Already installed", "An already installed selection is left in place without repair, update or reinstall");
        f = await Create(); f.Consent.DeclineAt = 1; await f.Model.ReviewSetupAppsAsync(choices);
        check(f.Manager.Executed == 1 && f.Model.UpdateBatchOutcomes.Last().State == "Not started", "Declining one native setup stops remaining selected apps");
        f = await Create(); f.Manager.Restart = true; await f.Model.ReviewSetupAppsAsync(choices);
        check(f.Manager.Executed == 1 && f.Model.UpdateBatchOutcomes[1].State == "Restart required" && f.Model.UpdateBatchOutcomes[2].State == "Not started", "A selected app requiring restart stops the remaining setup plan");
        f = await Create(); f.Manager.WrongAction = true; await f.Model.ReviewSetupAppsAsync(choices);
        check(f.Manager.Executed == 0 && f.Consent.Plans == 0, "Setup handoff cannot substitute update/repair/uninstall authority");
        f = await Create(); f.Model.OperationBusy = true; await f.Model.ReviewSetupAppsAsync(choices);
        check(f.Manager.Actions.Count == 0, "Selected app setup cannot overlap an active operation");
        check(!ExecutionPolicy.CanExecutePackage, "Installer selections do not enable unattended execution");
    }
    private sealed class Inventory : IInstallationInventory
    {
        public bool Warnings;
        public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult([UpdateBatchChecks.Plan(BuiltInCatalog.Applications[0]).Installation!], Warnings ? ["Fixture incomplete inventory"] : []));
    }
    private sealed class Releases : IReleaseDiscovery
    { public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => Task.FromResult(new ReleaseResult(null, "Fixture")); }
    private sealed class Store : IPreferencesStore
    {
        public int Saves;
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((new Preferences(), (string?)null));
        public Task SaveAsync(Preferences value, CancellationToken token) { Saves++; return Task.CompletedTask; }
    }
    private sealed class Consent : IManagementConsent, IUpdateBatchConsent
    {
        public bool Approve = true; public int Plans, Individual, DeclineAt;
        public Task<bool> ConfirmUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps) { Plans++; return Task.FromResult(Approve); }
        public Task<bool> ConfirmAsync(ManagementPlan plan, string details) => Task.FromResult(++Individual != DeclineAt);
    }
    private sealed class Manager : IAppManagement
    {
        public List<ManagementPlan> Actions = []; public List<ReleaseChannel> Channels = []; public int Executed, MaximumActive; private int active; public bool Restart, WrongAction;
        public Task<ManagementPlan> PrepareAsync(AppDefinition app, AppAction action, ReleaseChannel channel, IProgress<ManagementProgress> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); var plan = UpdateBatchChecks.Plan(app) with { Action = WrongAction ? AppAction.Uninstall : action, Installation = null };
            Actions.Add(plan); Channels.Add(channel); return Task.FromResult(plan);
        }
        public async Task<ManagementResult> ExecuteAsync(ManagementPlan plan, IManagementConsent consent, IProgress<ManagementProgress> progress, CancellationToken token)
        {
            Executed++; MaximumActive = Math.Max(MaximumActive, ++active);
            try { return new(await consent.ConfirmAsync(plan, "Fixture"), Restart, "Fixture native setup"); }
            finally { active--; }
        }
    }
}
