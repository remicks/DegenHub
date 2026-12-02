using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    private readonly SemaphoreSlim releaseCheckGate = new(1, 1);
    [ObservableProperty] private bool automaticAppUpdateChecks;
    [ObservableProperty] private int appCheckIntervalHours = 6;
    [ObservableProperty] private string automaticAppCheckStatus = "Installed-app automatic checks are off by default.";
    public IAsyncRelayCommand AutomaticAppCheckCommand { get; }
    public bool SavedAutomaticAppUpdateChecks => saved.AutomaticAppUpdateChecks;
    public int SavedAppCheckIntervalHours => saved.AppCheckIntervalHours;
    public bool SavedAppChannelsSelected => Applications.All(a => a.Channel == saved.Channels.GetValueOrDefault(a.Definition.Id));
    partial void OnAutomaticAppUpdateChecksChanged(bool value) => ChangedAppearance();
    partial void OnAppCheckIntervalHoursChanged(int value) => ChangedAppearance();
    private bool AutomaticOptionsCurrent(Preferences options) => saved.AutomaticAppUpdateChecks && !OperationBusy && SavedAppChannelsSelected &&
        saved.AppCheckIntervalHours == options.AppCheckIntervalHours && BuiltInCatalog.Applications.All(a => saved.Channels.GetValueOrDefault(a.Id) == options.Channels.GetValueOrDefault(a.Id));
    private async Task CheckAutomaticAppsAsync(CancellationToken token)
    {
        var options = saved;
        if (!AutomaticOptionsCurrent(options) || CheckCommand.IsRunning) return;
        try
        {
            var result = await inventory.ScanAsync(token);
            if (!AutomaticOptionsCurrent(options)) return;
            if (result.Warnings.Count > 0) { AutomaticAppCheckStatus = "Scheduled check paused because installation inventory is incomplete."; return; }
            foreach (var app in Applications) app.Installations = result.Installations.Where(i => i.AppId == app.Definition.Id).ToArray();
            if (!Applications.Any(a => a.IsDetected)) { AutomaticAppCheckStatus = "No supported installed apps were found. No release request was sent."; return; }
            await CheckReleasesAsync(token, true);
        }
        catch (OperationCanceledException) { AutomaticAppCheckStatus = "Scheduled check cancelled."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException)
        { AutomaticAppCheckStatus = "Scheduled check could not read inventory. No package was downloaded or started."; }
    }
}
