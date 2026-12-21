using System.Collections.ObjectModel;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    public IUpdateBatchConsent? UpdateBatchConsent { get; set; }
    public ObservableCollection<UpdateBatchOutcome> UpdateBatchOutcomes { get; } = [];
    public bool CanReviewUpdateBatch => !OperationBusy && SavedAppChannelsSelected && Applications.Any(a => a.HasUpdate);
    public bool CanReviewQuietUpdateBatch => CanReviewUpdateBatch && UpdateBatchConsent is IQuietUpdateBatchConsent &&
        QuietCandidates().Any(candidate => candidate.Block is null);
    public string QuietUpdateSummary
    {
        get
        {
            var candidates = QuietCandidates().ToArray();
            if (candidates.Length == 0) return "Check releases to find quiet update candidates. Regular updates are unchanged.";
            var count = candidates.Count(candidate => candidate.Block is null);
            var skipped = candidates.Where(candidate => candidate.Block is not null)
                .Select(candidate => candidate.Name + ": " + candidate.Block);
            return $"{count} of {candidates.Length} available updates qualify from the last check. Review refreshes the plan; close apps first." +
                (count == candidates.Length ? "" : " Use the regular interactive update for skipped apps. " + string.Join(" ", skipped));
        }
    }
    private IEnumerable<(string Name, string? Block)> QuietCandidates()
    {
        if (management is not IQuietUpdateManagement quiet) yield break;
        foreach (var app in Applications.Where(a => a.HasUpdate))
        {
            if (!app.CanManage || app.Installations.Count != 1)
            {
                yield return (app.Name, "Installation information needs review.");
                continue;
            }
            string? block;
            try { block = quiet.QuietUpdateBlock(new(app.Definition, AppAction.Update, app.Installations[0], app.Release, "Update"), checkRunning: false); }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IOException or NotSupportedException)
            { block = "Official package or installation details need review."; }
            yield return (app.Name, block);
        }
    }
    public bool CanCopyUpdateReceipt => !OperationBusy && UpdateBatchOutcomes.Count > 0;
    public string CopyableUpdateBatchReceipt() => UpdateBatchReceipt.Format(UpdateBatchOutcomes);
    private void NotifyBatchAvailability()
    {
        OnPropertyChanged(nameof(CanReviewUpdateBatch));
        OnPropertyChanged(nameof(CanReviewQuietUpdateBatch));
        OnPropertyChanged(nameof(QuietUpdateSummary));
    }
    public Task ReviewUpdateBatchAsync() => ReviewAppPlanAsync(null);
    public Task ReviewQuietUpdateBatchAsync() => ReviewAppPlanAsync(null, quiet: true);
    public Task ReviewSetupAppsAsync(IReadOnlyList<SetupAppChoice> choices) => ReviewAppPlanAsync(SetupAppRequest.ValidateChoices(choices));
    private async Task ReviewAppPlanAsync(IReadOnlyList<SetupAppChoice>? setupChoices, bool quiet = false)
    {
        if (OperationBusy) return;
        if (management is null || ManagementConsent is null || UpdateBatchConsent is null)
        { Status = "Update planning is unavailable in this host."; return; }
        bool setup = setupChoices is not null;
        var quietManager = management as IQuietUpdateManagement;
        var quietConsent = UpdateBatchConsent as IQuietUpdateBatchConsent;
        if (quiet && (setup || quietManager is null || quietConsent is null))
        { Status = "Quiet updates are unavailable in this host."; return; }
        if (!setup && !SavedAppChannelsSelected) { Status = "Save or discard channel changes before preparing an update plan."; return; }
        var candidates = setup ? setupChoices!.Select(c => (App: Applications.Single(a => a.Definition.Id == c.AppId), Channel: c.Channel)).ToArray() :
            Applications.Where(a => a.HasUpdate).Select(a => (App: a, Channel: a.Channel)).ToArray();
        if (candidates.Length == 0) { Status = "Check releases to find available updates first."; return; }
        OperationBusy = true; OperationName = setup ? "Selected app setup" : "Reviewed update plan"; DownloadPercent = 0;
        using var cancellation = new CancellationTokenSource(); operationCancellation = cancellation;
        var token = cancellation.Token; string planName = quiet ? "Quiet update plan" : setup ? "App setup" : "Update plan";
        string summary = planName + " stopped. Remaining apps were not started.";
        UpdateBatchOutcomes.Clear();
        foreach (var candidate in candidates) UpdateBatchOutcomes.Add(new(candidate.App.Definition.Id, candidate.App.Name, "Not started", "Waiting for plan review.")
        {
            FromVersion = candidate.App.Installations.Count == 1 ? candidate.App.Installations[0].Version : null,
            ToVersion = setup ? null : candidate.App.Release?.Version.ToString()
        });
        var quietInventory = quiet ? candidates.ToDictionary(c => c.App.Definition.Id,
            c => c.App.CanManage && c.App.Installations.Count == 1 ? c.App.Installations[0] : null) : null;
        void ValidateQuietInventory(AppCardViewModel app, DetectedInstallation? fresh)
        {
            if (quietInventory is not null && (quietInventory[app.Definition.Id] is not { } snapshot ||
                fresh != snapshot || fresh?.AppId != app.Definition.Id))
                throw new InvalidOperationException("Installation inventory changed or needs review. Refresh before starting a new plan.");
        }
        void Outcome(AppCardViewModel app, string state, string message, ManagementPlan? plan = null, bool? restart = null)
        {
            int index = UpdateBatchOutcomes.ToList().FindIndex(o => o.AppId == app.Definition.Id);
            var previous = UpdateBatchOutcomes[index];
            UpdateBatchOutcomes[index] = previous with { State = state, Message = message, RestartRequired = restart,
                FromVersion = plan is null ? previous.FromVersion : plan.Installation?.Version,
                ToVersion = plan is null ? previous.ToVersion : plan.Release?.Version.ToString() };
        }
        void ValidateCurrent(UpdateBatchStep step)
        {
            token.ThrowIfCancellationRequested();
            var app = candidates.Single(c => c.App.Definition == step.Plan.App).App;
            if (!setup && (!SavedAppChannelsSelected || app.Channel != step.Channel ||
                saved.SkippedReleases.GetValueOrDefault(app.Definition.Id) == step.Plan.Release?.Version.ToString()))
                throw new InvalidOperationException("Update choices changed or a target version is skipped. Prepare a new plan.");
            var action = setup ? AppAction.Install : AppAction.Update;
            if (step.Plan.Action != action) throw new InvalidDataException("Unexpected action in this app plan.");
            PackagePolicy.Validate(step.Plan.App, step.Plan.Release ?? throw new InvalidDataException("Missing update release."));
            PackagePolicy.ValidateOperation(action, step.Plan.Installation, step.Plan.Release);
        }
        try
        {
            if (setup)
            {
                var result = await inventory.ScanAsync(token);
                ApplyInventory(result);
                if (result.Warnings.Count > 0) throw new InvalidDataException("Installation inventory is incomplete. No selected app will be installed.");
            }
            var steps = new List<UpdateBatchStep>();
            foreach (var candidate in candidates)
            {
                token.ThrowIfCancellationRequested();
                if (setup && candidate.App.IsDetected)
                { Outcome(candidate.App, "Already installed", "Use the hub to update or repair this app. Setup leaves it in place."); continue; }
                Outcome(candidate.App, "Preparing", "Refreshing installation and official release metadata.");
                ManagementPlan plan;
                try { plan = await management.PrepareAsync(candidate.App.Definition, setup ? AppAction.Install : AppAction.Update, candidate.Channel, BatchProgress(candidate.App), token); }
                catch (UpdateReleaseUnavailableException ex) when (quiet)
                {
                    token.ThrowIfCancellationRequested();
                    ValidateQuietInventory(candidate.App, ex.Installation);
                    Outcome(candidate.App, "Skipped", ex.Message);
                    continue;
                }
                if (plan.App != candidate.App.Definition) throw new InvalidDataException("Update plan identity changed.");
                ValidateQuietInventory(candidate.App, plan.Installation);
                var step = new UpdateBatchStep(plan, candidate.Channel); ValidateCurrent(step);
                if (quiet && quietManager!.QuietUpdateBlock(plan) is { } blocked)
                { Outcome(candidate.App, "Skipped", blocked, plan); continue; }
                steps.Add(step);
                Outcome(candidate.App, "Ready for review", (plan.Installation?.Version ?? "Not installed") + " to " + plan.Release!.Version, plan);
            }
            token.ThrowIfCancellationRequested();
            if (steps.Count == 0) { summary = quiet ? "No updates qualified for quiet mode. Review the reasons in Downloads. Nothing was started." : "The selected apps are already installed. No program was started."; return; }
            if (!(quiet ? await quietConsent!.ConfirmQuietUpdateBatchAsync(steps.AsReadOnly(), UpdateBatchOutcomes.Where(o => o.State == "Skipped").ToArray()) : await UpdateBatchConsent.ConfirmUpdateBatchAsync(steps.AsReadOnly())))
            { summary = planName + " cancelled. No installer was downloaded or started."; return; }
            int completed = 0;
            foreach (var step in steps)
            {
                ValidateCurrent(step);
                var app = candidates.Single(c => c.App.Definition == step.Plan.App).App;
                Outcome(app, "In progress", quiet ? "Running the reviewed quiet update." : "Each native setup requires its own confirmation.");
                var result = quiet ? await quietManager!.ExecuteReviewedQuietUpdateAsync(step.Plan, BatchProgress(app), token)
                    : await management.ExecuteAsync(step.Plan, ManagementConsent, BatchProgress(app), token);
                if (result.Skipped) { Outcome(app, "Skipped", result.Message); continue; }
                Outcome(app, result.Completed ? result.RestartRequired ? "Restart required" : "Completed" : "Stopped", result.Message, step.Plan, result.Completed ? result.RestartRequired : null);
                if (!result.Completed || result.RestartRequired)
                { summary = result.Message + " Remaining apps were not started."; return; }
                completed++;
            }
            summary = $"{planName} completed: {completed} app(s). Review individual outcomes in Downloads.";
        }
        catch (OperationCanceledException) { summary = planName + " cancelled. Remaining apps were not started." + (quiet ? "" : " Use any open native setup window to finish or cancel safely."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        { summary = planName + " stopped: " + ex.Message + " Remaining apps were not started."; }
        finally
        {
            for (int i = 0; i < UpdateBatchOutcomes.Count; i++)
                if (UpdateBatchOutcomes[i].State is "Not started" or "Preparing" or "Ready for review")
                    UpdateBatchOutcomes[i] = UpdateBatchOutcomes[i] with { State = "Not started", Message = "No execution was requested for this app." };
                else if (UpdateBatchOutcomes[i].State == "In progress")
                    UpdateBatchOutcomes[i] = UpdateBatchOutcomes[i] with { State = "Unconfirmed", Message = "Review saved operation history before retrying. " + summary };
            operationCancellation = null; DownloadIndeterminate = false;
            try { await ScanAsync(CancellationToken.None); await RefreshActivityAsync(); }
            finally { OperationStatus = Status = summary; OperationBusy = false; }
        }
    }
    private IProgress<ManagementProgress> BatchProgress(AppCardViewModel app)
    {
        var owner = operationCancellation;
        return new Progress<ManagementProgress>(value => {
            if (!OperationBusy || !ReferenceEquals(operationCancellation, owner)) return;
            OperationStatus = app.Name + ": " + value.Stage + value.TransferText;
            DownloadPercent = value.Percent; DownloadIndeterminate = value.Total is null; Status = app.Name + ": " + value.Stage;
        });
    }
}
