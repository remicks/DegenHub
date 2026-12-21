using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    private readonly IAppManagement? management;
    private CancellationTokenSource? operationCancellation;
    public IManagementConsent? ManagementConsent { get; set; }
    public ObservableCollection<OperationEntry> OperationHistory { get; } = [];
    [ObservableProperty] private string historyStatus = "Operation history stays on this PC.";
    [ObservableProperty] private bool operationBusy;
    [ObservableProperty] private string operationStatus = "No application operations yet.";
    [ObservableProperty] private string operationName = "Application activity";
    [ObservableProperty] private double downloadPercent;
    [ObservableProperty] private bool downloadIndeterminate;
    public string ActiveOperations => OperationBusy ? "1" : "0";
    partial void OnOperationBusyChanged(bool value) { OnPropertyChanged(nameof(ActiveOperations)); NotifyBatchAvailability(); OnPropertyChanged(nameof(CanCopyUpdateReceipt)); CancellableWorkChanged(); }
    public async Task ManageAsync(AppCardViewModel app, AppAction action)
    {
        if (OperationBusy) { Status = "Finish the current operation first."; return; }
        if (management is null || ManagementConsent is null) { Status = "Application management is unavailable in this host."; return; }
        OperationBusy = true; OperationName = action + " " + app.Name; DownloadPercent = 0;
        using var cancellation = new CancellationTokenSource(); operationCancellation = cancellation;
        var progress = new Progress<ManagementProgress>(value => {
            if (!ReferenceEquals(operationCancellation, cancellation) || !OperationBusy) return;
            OperationStatus = value.Stage + value.TransferText;
            // The status line is read out to screen readers, so it gets the stage only, not every byte count; Downloads shows those.
            DownloadPercent = value.Percent; DownloadIndeterminate = value.Total is null; Status = app.Name + ": " + value.Stage;
        });
        try
        {
            var plan = await management.PrepareAsync(app.Definition, action, app.Channel, progress, cancellation.Token);
            var result = await management.ExecuteAsync(plan, ManagementConsent, progress, cancellation.Token);
            await ScanAsync(CancellationToken.None);
            OperationStatus = result.Message; Status = result.Message;
        }
        catch (OperationCanceledException) { OperationStatus = Status = "Operation cancelled before execution. A running native installer must be cancelled in its own window."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        { OperationStatus = Status = ex.Message; }
        finally { operationCancellation = null; OperationBusy = false; DownloadIndeterminate = false; await RefreshActivityAsync(); }
    }
    public async Task RefreshActivityAsync()
    {
        if (management is not IManagementActivity activity) return;
        try
        {
            var entries = await activity.ReadActivityAsync(CancellationToken.None);
            OperationHistory.Clear(); foreach (var entry in entries) OperationHistory.Add(entry); HistoryUnreadable = false;
            HistoryStatus = entries.Any(e => !e.IsFinal) ? "An unfinished operation needs review. New program execution is blocked until reviewed; no operation is replayed automatically."
                : entries.Count == 0 ? "No saved operations yet." : "Saved activity is limited to 64 operations. Reviewed does not mean an interrupted operation succeeded.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        {
            OperationHistory.Clear(); HistoryUnreadable = UnreadableState.Of(ex) == StateFile.OperationHistory;
            HistoryStatus = "Operation history could not be read. Program execution is blocked; the original file has been retained." +
                (HistoryUnreadable ? " If it stays unreadable, set it aside to start a new history." : "");
        }
    }
    public async Task ReviewOperationAsync(OperationEntry entry)
    {
        if (OperationBusy || management is not IManagementActivity activity) return;
        OperationBusy = true;
        try
        {
            await activity.ReviewInterruptedAsync(entry.Id, CancellationToken.None);
            await ScanAsync(CancellationToken.None);
            Status = "Operation marked reviewed. Its outcome remains unconfirmed. Any retry needs a new plan and confirmation.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        { Status = ex.Message; }
        finally { OperationBusy = false; await RefreshActivityAsync(); }
    }
}
