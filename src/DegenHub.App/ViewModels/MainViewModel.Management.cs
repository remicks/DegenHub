using CommunityToolkit.Mvvm.ComponentModel;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    private readonly IAppManagement? management;
    private CancellationTokenSource? operationCancellation;
    public IManagementConsent? ManagementConsent { get; set; }
    [ObservableProperty] private bool operationBusy;
    [ObservableProperty] private string operationStatus = "No application operations yet.";
    [ObservableProperty] private string operationName = "Application activity";
    [ObservableProperty] private double downloadPercent;
    [ObservableProperty] private bool downloadIndeterminate;
    public string ActiveOperations => OperationBusy ? "1" : "0";
    partial void OnOperationBusyChanged(bool value) => OnPropertyChanged(nameof(ActiveOperations));
    public async Task ManageAsync(AppCardViewModel app, AppAction action)
    {
        if (OperationBusy) { Status = "Finish the current operation first."; return; }
        if (management is null || ManagementConsent is null) { Status = "Application management is unavailable in this host."; return; }
        OperationBusy = true; OperationName = action + " " + app.Name; DownloadPercent = 0;
        using var cancellation = new CancellationTokenSource(); operationCancellation = cancellation;
        var progress = new Progress<ManagementProgress>(value => {
            OperationStatus = value.Stage + (value.Total > 0 ? $" — {value.Received / 1048576d:N1} / {value.Total / 1048576d:N1} MB" : "");
            DownloadPercent = value.Percent; DownloadIndeterminate = value.Total is null; Status = app.Name + ": " + OperationStatus;
        });
        try
        {
            var plan = await management.PrepareAsync(app.Definition, action, app.Channel, progress, cancellation.Token);
            var result = await management.ExecuteAsync(plan, ManagementConsent, progress, cancellation.Token);
            await ScanAsync(CancellationToken.None);
            OperationStatus = result.Message; Status = result.Message;
        }
        catch (OperationCanceledException) { OperationStatus = Status = "Operation cancelled before execution. A running native installer must be cancelled in its own window."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        { OperationStatus = Status = ex.Message; }
        finally { operationCancellation = null; OperationBusy = false; DownloadIndeterminate = false; }
    }
}
