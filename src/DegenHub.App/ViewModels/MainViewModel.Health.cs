using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    public bool InventoryComplete { get; private set; }
    private void ApplyInventory(InventoryResult result)
    {
        InventoryComplete = result.Warnings.Count == 0;
        foreach (var app in Applications)
        {
            app.Installations = result.Installations.Where(i => i.AppId == app.Definition.Id).ToArray();
            app.InventoryWarning = InventoryComplete ? "" : "Inventory is incomplete. Resolve the reported registration problem and refresh before managing apps.";
            app.RepairReadiness = "Not checked. Repair requires the exact installed version's official installer.";
        }
        OnPropertyChanged(nameof(InventoryComplete));
    }
    public async Task CheckRepairReadinessAsync(AppCardViewModel app)
    {
        if (!Applications.Contains(app) || OperationBusy) return;
        if (management is null) { app.RepairReadiness = "Repair checking is unavailable in this host."; return; }
        OperationBusy = true;
        using var cancellation = new CancellationTokenSource(); operationCancellation = cancellation;
        app.RepairReadiness = "Checking current registration and exact-version release. Nothing will be downloaded or started.";
        try
        {
            var plan = await management.PrepareAsync(app.Definition, AppAction.Repair, app.Channel,
                new Progress<ManagementProgress>(_ => { }), cancellation.Token);
            if (plan.App != app.Definition || plan.Action != AppAction.Repair || plan.Release is null)
                throw new InvalidDataException("Unexpected repair plan.");
            PackagePolicy.Validate(app.Definition, plan.Release);
            PackagePolicy.ValidateOperation(AppAction.Repair, plan.Installation, plan.Release);
            app.RepairReadiness = "Exact-version installer available: " + plan.Release.Version + ". Choose Repair to download and review execution separately.";
        }
        catch (OperationCanceledException) { app.RepairReadiness = "Repair readiness check cancelled."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
        { app.RepairReadiness = "Repair is not ready: " + (ex.Message.Length <= 512 ? ex.Message : ex.Message[..512]); }
        finally { operationCancellation = null; OperationBusy = false; }
    }
}
