using CommunityToolkit.Mvvm.ComponentModel;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

/// <summary>
/// The way out of an unreadable saved file. Failing closed stays the default: the file is kept and the feature stays
/// blocked until the user chooses to set the file aside, which renames it and lets the feature start fresh.
/// </summary>
public partial class MainViewModel
{
    /// <summary>Set by the composition root. Without it the set-aside actions report that they are unavailable.</summary>
    public IStateFileRecovery? StateFiles { get; set; }
    [ObservableProperty] private bool settingsUnreadable;
    [ObservableProperty] private bool historyUnreadable;
    [ObservableProperty] private bool checkpointUnreadable;

    public async Task SetAsideStateFileAsync(StateFile file)
    {
        void Report(string message)
        {
            if (file == StateFile.Settings) SaveStatus = message;
            else if (file == StateFile.OperationHistory) HistoryStatus = message;
            else SelfUpdateStatus = message;
        }
        if (StateFiles is not { } recovery) { Report("Setting files aside is unavailable in this session."); return; }
        if (file == StateFile.OperationHistory && OperationBusy) { Report("Finish the current app operation first."); return; }
        try
        {
            var kept = await recovery.SetAsideAsync(file, CancellationToken.None);
            switch (file)
            {
                case StateFile.Settings:
                    SettingsUnreadable = false;
                    SaveStatus = kept is null ? "The settings file can be read now, so nothing was changed. Try saving again."
                        : "The unreadable settings file was kept as " + kept + ". Defaults are in use; Save settings stores your choices again.";
                    break;
                case StateFile.OperationHistory:
                    await RefreshActivityAsync();
                    if (kept is not null) HistoryStatus = "The unreadable history was kept as " + kept + " and a new history has started. Check your apps on the Installed page before managing them.";
                    break;
                default:
                    CheckpointUnreadable = false;
                    SelfUpdateStatus = kept is null ? "The update checkpoint can be read now, so nothing was changed. Check again."
                        : "The unreadable update checkpoint was kept as " + kept + ". Check DegenHub updates to start a new one.";
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { Report("The file could not be set aside: " + ex.Message); }
    }
}
