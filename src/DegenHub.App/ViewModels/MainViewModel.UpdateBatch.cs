using System.Collections.ObjectModel;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    public IUpdateBatchConsent? UpdateBatchConsent { get; set; }
    public ObservableCollection<UpdateBatchOutcome> UpdateBatchOutcomes { get; } = [];
    public bool CanReviewUpdateBatch => !OperationBusy && SavedAppChannelsSelected && Applications.Any(a => a.HasUpdate);
    public async Task ReviewUpdateBatchAsync()
    {
        if (OperationBusy) return;
        if (management is null || ManagementConsent is null || UpdateBatchConsent is null)
        { Status = "Update planning is unavailable in this host."; return; }
        if (!SavedAppChannelsSelected) { Status = "Save or discard channel changes before preparing an update plan."; return; }
        var candidates = Applications.Where(a => a.HasUpdate).Select(a => (App: a, Channel: a.Channel)).ToArray();
        if (candidates.Length == 0) { Status = "Check releases to find available updates first."; return; }
        OperationBusy = true; OperationName = "Reviewed update plan"; DownloadPercent = 0;
        using var cancellation = new CancellationTokenSource(); operationCancellation = cancellation;
        var token = cancellation.Token; string summary = "Update plan stopped. Remaining apps were not started.";
        UpdateBatchOutcomes.Clear();
        foreach (var candidate in candidates) UpdateBatchOutcomes.Add(new(candidate.App.Definition.Id, candidate.App.Name, "Not started", "Waiting for plan review."));
        void Outcome(AppCardViewModel app, string state, string message)
        {
            int index = UpdateBatchOutcomes.ToList().FindIndex(o => o.AppId == app.Definition.Id);
            UpdateBatchOutcomes[index] = new(app.Definition.Id, app.Name, state, message);
        }
        void ValidateCurrent(UpdateBatchStep step)
        {
            token.ThrowIfCancellationRequested();
            var app = candidates.Single(c => c.App.Definition == step.Plan.App).App;
            if (!SavedAppChannelsSelected || app.Channel != step.Channel ||
                saved.SkippedReleases.GetValueOrDefault(app.Definition.Id) == step.Plan.Release?.Version.ToString())
                throw new InvalidOperationException("Update choices changed or a target version is skipped. Prepare a new plan.");
            if (step.Plan.Action != AppAction.Update) throw new InvalidDataException("Only updates are permitted in this plan.");
            PackagePolicy.Validate(step.Plan.App, step.Plan.Release ?? throw new InvalidDataException("Missing update release."));
            PackagePolicy.ValidateOperation(AppAction.Update, step.Plan.Installation, step.Plan.Release);
        }
        try
        {
            var steps = new List<UpdateBatchStep>();
            foreach (var candidate in candidates)
            {
                token.ThrowIfCancellationRequested();
                Outcome(candidate.App, "Preparing", "Refreshing installation and official release metadata.");
                var plan = await management.PrepareAsync(candidate.App.Definition, AppAction.Update, candidate.Channel, BatchProgress(candidate.App), token);
                if (plan.App != candidate.App.Definition) throw new InvalidDataException("Update plan identity changed.");
                var step = new UpdateBatchStep(plan, candidate.Channel); ValidateCurrent(step); steps.Add(step);
                Outcome(candidate.App, "Ready for review", plan.Installation!.Version + " to " + plan.Release!.Version);
            }
            token.ThrowIfCancellationRequested();
            if (!await UpdateBatchConsent.ConfirmUpdateBatchAsync(steps.AsReadOnly()))
            { summary = "Update plan cancelled. No installer was downloaded or started."; return; }
            int completed = 0;
            foreach (var step in steps)
            {
                ValidateCurrent(step);
                var app = candidates.Single(c => c.App.Definition == step.Plan.App).App;
                Outcome(app, "In progress", "Each native setup requires its own confirmation.");
                var result = await management.ExecuteAsync(step.Plan, ManagementConsent, BatchProgress(app), token);
                Outcome(app, result.Completed ? result.RestartRequired ? "Restart required" : "Completed" : "Stopped", result.Message);
                if (!result.Completed || result.RestartRequired)
                { summary = result.Message + " Remaining apps were not started."; return; }
                completed++;
            }
            summary = $"Update plan completed: {completed} app(s). Review individual outcomes in Downloads.";
        }
        catch (OperationCanceledException) { summary = "Update plan cancelled. Remaining apps were not started. Use any open native setup window to finish or cancel safely."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        { summary = "Update plan stopped: " + ex.Message + " Remaining apps were not started."; }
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
            OperationStatus = app.Name + ": " + value.Stage + (value.Total > 0 ? $" - {value.Received / 1048576d:N1} / {value.Total / 1048576d:N1} MB" : "");
            DownloadPercent = value.Percent; DownloadIndeterminate = value.Total is null; Status = OperationStatus;
        });
    }
}
