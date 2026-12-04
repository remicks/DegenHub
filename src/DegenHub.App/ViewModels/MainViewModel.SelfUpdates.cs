using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    private ISelfUpdateService? selfUpdateService;
    [ObservableProperty] private string selfUpdateStatus = "Not checked. Publisher trust is not configured in this build.";
    [ObservableProperty] private string selfUpdateLatest = "Not checked";
    [ObservableProperty] private bool selfUpdateDownloadAvailable;
    [ObservableProperty] private bool automaticSelfUpdateChecks;
    [ObservableProperty] private ReleaseChannel selfUpdateChannel = ReleaseChannel.Stable;
    public IAsyncRelayCommand SelfUpdateCheckCommand { get; private set; } = null!;
    public IAsyncRelayCommand SelfUpdateDownloadCommand { get; private set; } = null!;
    public event Action? PreferencesSaved;
    public bool SavedAutomaticSelfUpdateChecks => saved.AutomaticSelfUpdateChecks;
    public bool SavedSelfUpdateChannelIsSelected => SelfUpdateChannel == saved.SelfUpdateChannel;
    private void ConfigureSelfUpdates(ISelfUpdateService? service)
    {
        selfUpdateService = service;
        SelfUpdateCheckCommand = new AsyncRelayCommand(CheckSelfUpdateAsync);
        SelfUpdateDownloadCommand = new AsyncRelayCommand(DownloadSelfUpdateAsync, () => SelfUpdateDownloadAvailable);
    }
    partial void OnAutomaticSelfUpdateChecksChanged(bool value) => ChangedPreferences();
    partial void OnSelfUpdateChannelChanged(ReleaseChannel value)
    {
        SelfUpdateDownloadAvailable = false; SelfUpdateLatest = "Not checked"; SelfUpdateStatus = "Channel changed. Check again to authenticate a release."; ChangedPreferences();
    }
    partial void OnSelfUpdateDownloadAvailableChanged(bool value) => SelfUpdateDownloadCommand?.NotifyCanExecuteChanged();
    private async Task CheckSelfUpdateAsync(CancellationToken token)
    {
        SelfUpdateDownloadAvailable = false;
        if (selfUpdateService is null) { SelfUpdateStatus = "Self-update service is unavailable in this session."; return; }
        SelfUpdateStatus = "Checking DegenHub releases and publisher authentication..."; var channel = SelfUpdateChannel;
        try
        {
            var result = await selfUpdateService.CheckAsync(channel, token);
            if (channel != SelfUpdateChannel) return;
            SelfUpdateLatest = result.LatestVersion; SelfUpdateStatus = result.Status; SelfUpdateDownloadAvailable = result.Authenticated && result.DownloadAvailable;
        }
        catch (OperationCanceledException) { SelfUpdateStatus = token.IsCancellationRequested ? "Update check cancelled." : "Update check timed out."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException or System.Text.Json.JsonException or System.Security.Cryptography.CryptographicException)
        { SelfUpdateStatus = "Update could not be authenticated or reached. Downloads and installation remain blocked."; }
    }
    private async Task DownloadSelfUpdateAsync(CancellationToken token)
    {
        if (!SelfUpdateDownloadAvailable || selfUpdateService is null) return;
        SelfUpdateDownloadAvailable = false; SelfUpdateStatus = "Downloading and verifying the signed package...";
        try
        {
            await selfUpdateService.DownloadAsync(token);
            SelfUpdateStatus = "Verified package staged in the local update cache. Installation remains disabled pending the updater helper and full trust lifecycle.";
        }
        catch (OperationCanceledException) { SelfUpdateStatus = token.IsCancellationRequested ? "Download cancelled." : "Download timed out."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        { SelfUpdateStatus = "Download failed verification or could not complete. Check again before retrying; nothing was installed."; }
    }
}
