using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DegenHub.Core;
using DegenHub.Infrastructure;
using DegenHub.Windows;
namespace DegenHub.App.ViewModels;

/// <summary>What the desktop shell provides so a verified self-update can ask once, then restart into the new files.</summary>
public interface ISelfUpdateHost
{
    string AppDirectory { get; }
    string CurrentVersion { get; }
    Task<bool> ConfirmSelfUpdateAsync(string title, string message, string action);
    /// <summary>Starts the installed executable and exits this process. Throws if the new process cannot start.</summary>
    void RestartIntoInstalled(string previousVersion);
}

public partial class MainViewModel
{
    private ISelfUpdateService? selfUpdateService;
    private ISelfUpdateHost? selfUpdateHost;
    public ISelfUpdateHost? SelfUpdateHost { get => selfUpdateHost; set { selfUpdateHost = value; RefreshRollbackState(); } }
    [ObservableProperty] private string selfUpdateStatus = "Not checked yet.";
    [ObservableProperty] private string selfUpdateLatest = "Not checked";
    [ObservableProperty] private bool selfUpdateInstallAvailable;
    [ObservableProperty] private bool selfUpdateRollbackAvailable;
    [ObservableProperty] private string selfUpdateRollbackLabel = "Restore previous version";
    [ObservableProperty] private bool automaticSelfUpdateChecks;
    [ObservableProperty] private ReleaseChannel selfUpdateChannel = ReleaseChannel.Beta;
    public IAsyncRelayCommand SelfUpdateCheckCommand { get; private set; } = null!;
    public IAsyncRelayCommand SelfUpdateInstallCommand { get; private set; } = null!;
    public IAsyncRelayCommand SelfUpdateRollbackCommand { get; private set; } = null!;
    public event Action? PreferencesSaved;
    public bool SavedAutomaticSelfUpdateChecks => saved.AutomaticSelfUpdateChecks;
    public bool SavedSelfUpdateChannelIsSelected => SelfUpdateChannel == saved.SelfUpdateChannel;
    private void ConfigureSelfUpdates(ISelfUpdateService? service)
    {
        selfUpdateService = service;
        SelfUpdateCheckCommand = new AsyncRelayCommand(CheckSelfUpdateAsync);
        SelfUpdateInstallCommand = new AsyncRelayCommand(InstallSelfUpdateAsync, () => SelfUpdateInstallAvailable);
        SelfUpdateRollbackCommand = new AsyncRelayCommand(RollbackSelfUpdateAsync, () => SelfUpdateRollbackAvailable);
    }
    partial void OnAutomaticSelfUpdateChecksChanged(bool value) => ChangedPreferences();
    partial void OnSelfUpdateChannelChanged(ReleaseChannel value)
    {
        SelfUpdateInstallAvailable = false; SelfUpdateLatest = "Not checked"; SelfUpdateStatus = "Channel changed. Check again to find updates in this channel."; ChangedPreferences();
    }
    partial void OnSelfUpdateInstallAvailableChanged(bool value)
    {
        SelfUpdateInstallCommand?.NotifyCanExecuteChanged();
        if (value) selfUpdateNoticeDismissed = false;
        RefreshUpdateNotices();
    }
    partial void OnSelfUpdateRollbackAvailableChanged(bool value) => SelfUpdateRollbackCommand?.NotifyCanExecuteChanged();
    /// <summary>Shown once after the app restarts into an update or a restored version.</summary>
    public void ShowSelfUpdateResult(string previousVersion)
    {
        RefreshRollbackState();
        if (SelfUpdateHost is not { } host) return;
        bool restored = AppVersion.TryParse(previousVersion, out var from) && AppVersion.TryParse(host.CurrentVersion, out var to) && to!.CompareTo(from) < 0;
        SelfUpdateStatus = restored ? "Restored DegenHub " + host.CurrentVersion + " (was " + previousVersion + ")." : "Updated from " + previousVersion + " to " + host.CurrentVersion + ".";
    }
    private void RefreshRollbackState()
    {
        SelfUpdateInstaller.Journal? journal = null;
        try { if (SelfUpdateHost is { } host) journal = SelfUpdateInstaller.ReadJournal(host.AppDirectory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { SelfUpdateStatus = "Rollback data is unreadable. Keep the backup for review."; }
        SelfUpdateRollbackAvailable = journal is not null && journal.ToVersion == SelfUpdateHost!.CurrentVersion;
        SelfUpdateRollbackLabel = journal is null ? "Restore previous version" : "Restore " + journal.FromVersion;
    }
    [ObservableProperty] private string hubUpdateLastSuccess = "None this session.";
    [ObservableProperty] private string hubUpdateLastVerifiedManifest = "None this session.";
    private async Task CheckSelfUpdateAsync(CancellationToken token)
    {
        SelfUpdateInstallAvailable = false;
        if (selfUpdateService is null) { SelfUpdateStatus = "Self-update service is unavailable in this session."; return; }
        SelfUpdateStatus = "Checking DegenHub releases and publisher signature..."; var channel = SelfUpdateChannel;
        try
        {
            var result = await selfUpdateService.CheckAsync(channel, token);
            if (channel != SelfUpdateChannel) return;
            if (result.Authenticated || result.MetadataCheckSucceeded)
            {
                var timestamp = DateTimeOffset.Now.ToString("g") + " (" + channel + ")";
                HubUpdateLastSuccess = timestamp;
                if (result.Authenticated) HubUpdateLastVerifiedManifest = timestamp;
            }
            SelfUpdateLatest = result.LatestVersion; SelfUpdateStatus = result.Status; SelfUpdateInstallAvailable = result.Authenticated && result.DownloadAvailable; CheckpointUnreadable = false;
        }
        catch (OperationCanceledException) { SelfUpdateStatus = token.IsCancellationRequested ? "Update check cancelled." : "Update check timed out."; }
        catch (InvalidDataException ex) when (UnreadableState.Of(ex) == StateFile.UpdateCheckpoint)
        { CheckpointUnreadable = true; SelfUpdateStatus = "The saved update checkpoint can't be read, so no update is trusted until it is reset. Nothing was downloaded."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException or System.Text.Json.JsonException or System.Security.Cryptography.CryptographicException)
        { SelfUpdateStatus = "The update could not be reached or its signature could not be verified. Nothing was downloaded."; }
    }
    private async Task InstallSelfUpdateAsync(CancellationToken token)
    {
        if (!SelfUpdateInstallAvailable || selfUpdateService is null) return;
        if (SelfUpdateHost is not { } host) { SelfUpdateStatus = "Installing updates is unavailable in this session."; return; }
        if (OperationBusy) { SelfUpdateStatus = "Finish the current app operation before updating DegenHub."; return; }
        if (HasPendingPreferenceWork) { SelfUpdateStatus = "Save or discard preference changes before restarting DegenHub."; return; }
        var version = SelfUpdateLatest;
        var confirmedChannel = SelfUpdateChannel;
        bool portable;
        try { portable = SelfUpdateInstaller.ReadOwnershipManifest(host.AppDirectory) is null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { SelfUpdateStatus = "Update not installed: " + ex.Message; return; }
        if (!await host.ConfirmSelfUpdateAsync("Install DegenHub " + version + " now?",
            "DegenHub will download the update, check its publisher signature and file hash, replace its program files and restart. " +
            "Your settings, history and managed apps are not changed. The current version is kept so you can restore it." +
            (portable ? "\n\nThis portable copy has no ownership record. DegenHub will first download the publisher-signed current release and compare every program file. Changed or missing program files block the update. Unrelated files are not adopted." : ""), "Install and restart")) return;
        if (OperationBusy) { SelfUpdateStatus = "Finish the current app operation before updating DegenHub."; return; }
        SelfUpdateInstallAvailable = false; OperationBusy = true; OperationName = "DegenHub update"; DownloadIndeterminate = true;
        string? extracted = null; VerifiedUpdatePackage? package = null; VerifiedPortableInventory? inventory = null; bool restarting = false;
        try
        {
            SelfUpdateInstaller.EnsureInstallableLocation(host.AppDirectory);
            if (portable)
            {
                SelfUpdateStatus = "Downloading the signed inventory for this portable version...";
                inventory = await selfUpdateService.DownloadInstalledInventoryAsync(token);
            }
            else SelfUpdateInstaller.EnsureInstallable(host.AppDirectory);
            SelfUpdateStatus = "Downloading DegenHub " + version + " and checking its signature and hash...";
            package = await selfUpdateService.DownloadAsync(token);
            if (package.Version != version || SelfUpdateChannel != confirmedChannel)
                throw new InvalidOperationException("Update identity or channel changed after confirmation. Check again and review the new update.");
            SelfUpdateStatus = "Unpacking the verified update...";
            extracted = Path.Combine(Path.GetDirectoryName(package.Path)!, "extracted-" + Guid.NewGuid().ToString("N"));
            await Task.Run(() => SelfUpdateInstaller.Extract(package, extracted), token);
            token.ThrowIfCancellationRequested();
            if (SelfUpdateChannel != confirmedChannel)
                throw new InvalidOperationException("Update channel changed after confirmation. Check again and review the new update.");
            if (HasPendingPreferenceWork)
            {
                SelfUpdateStatus = "Update not installed. Save or discard preference changes, then check for updates again.";
                SelfUpdateInstallAvailable = true;
                return;
            }
            SelfUpdateStatus = "Installing DegenHub " + package.Version + "...";
            using (var transaction = SelfUpdateInstaller.LockInstall(host.AppDirectory))
            {
                await Task.Run(() =>
                {
                    if (inventory is not null)
                        SelfUpdateInstaller.InitializePortableOwnership(inventory, host.AppDirectory, host.CurrentVersion, transaction);
                    SelfUpdateInstaller.Apply(extracted, host.AppDirectory, host.CurrentVersion, package.Version, transaction);
                }, CancellationToken.None);
            }
            SelfUpdateStatus = "Restarting into DegenHub " + package.Version + "...";
            OperationBusy = false; restarting = true;
            Restart(host, host.CurrentVersion);
        }
        catch (OperationCanceledException) { SelfUpdateStatus = "Update cancelled. Nothing was installed."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        { SelfUpdateStatus = "Update not installed: " + ex.Message; }
        finally
        {
            if (extracted is not null) TryDelete(() => Directory.Delete(extracted, true));
            if (package is not null) TryDelete(() => File.Delete(package.Path));
            if (inventory is not null) TryDelete(() => File.Delete(inventory.Path));
            DownloadIndeterminate = false;
            if (!restarting) { OperationBusy = false; RefreshRollbackState(); }
        }
    }
    // Mirror self-update progress to the Downloads page and the status line, not only the Settings panel.
    partial void OnSelfUpdateStatusChanged(string value)
    {
        if (OperationBusy && OperationName == "DegenHub update") OperationStatus = value;
        Status = value;
    }
    private async Task RollbackSelfUpdateAsync(CancellationToken token)
    {
        if (SelfUpdateHost is not { } host || OperationBusy) { RefreshRollbackState(); return; }
        SelfUpdateInstaller.Journal? journal;
        try { journal = SelfUpdateInstaller.ReadJournal(host.AppDirectory); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        { RefreshRollbackState(); return; }
        if (journal is null) { RefreshRollbackState(); return; }
        if (!await host.ConfirmSelfUpdateAsync("Restore DegenHub " + journal.FromVersion + "?",
            "DegenHub will put back the program files of version " + journal.FromVersion + " and restart. Your settings and managed apps are not changed.", "Restore and restart")) return;
        // The tray stays usable while the dialog is open, so an app operation may have started meanwhile.
        if (OperationBusy) { SelfUpdateStatus = "Finish the current app operation before restoring DegenHub."; return; }
        if (HasPendingPreferenceWork) { SelfUpdateStatus = "Save or discard preference changes before restarting DegenHub."; return; }
        try { SelfUpdateInstaller.RestorePrevious(host.AppDirectory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { SelfUpdateStatus = "Restore failed: " + ex.Message; RefreshRollbackState(); return; }
        Restart(host, host.CurrentVersion, restoreOnFailure: false);
    }
    private void Restart(ISelfUpdateHost host, string previousVersion, bool restoreOnFailure = true)
    {
        try { host.RestartIntoInstalled(previousVersion); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            UiErrors.Log(ex, "self-update restart");
            if (!restoreOnFailure)
                SelfUpdateStatus = "The previous version was restored, but DegenHub could not restart. Close DegenHub and open it again. " + ex.Message;
            else
            {
                // The new files could not be launched: put the old ones back so this install keeps working.
                try
                {
                    SelfUpdateInstaller.RestorePrevious(host.AppDirectory);
                    SelfUpdateStatus = "The updated app could not be started, so the previous version was restored. " + ex.Message;
                }
                catch (Exception restore) when (restore is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    UiErrors.Log(restore, "self-update restore");
                    SelfUpdateStatus = "The updated app could not be started, and putting the previous version back also failed, so DegenHub's program files may be mixed. " +
                        "Close DegenHub and reinstall it with DegenHub Setup; your settings are kept. The details were saved to " + UiErrors.LogName + ".";
                }
            }
            OperationBusy = false; RefreshRollbackState();
        }
    }
    private static void TryDelete(Action delete)
    {
        try { delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
