using System.Collections.ObjectModel;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DegenHub.Core;

namespace DegenHub.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IInstallationInventory inventory;
    private readonly IReleaseDiscovery releases;
    private readonly IPreferencesStore store;
    private Preferences saved = new();
    private bool loading;
    public event Action? AppearanceChanged;
    public ObservableCollection<AppCardViewModel> Applications { get; } = [];
    public ObservableCollection<AppCardViewModel> VisibleApplications { get; } = [];
    public static readonly string[] Pages = WorkspaceState.Pages;
    [ObservableProperty] private string page = "Home";
    [ObservableProperty] private string search = "";
    [ObservableProperty] private string filter = "All";
    [ObservableProperty] private string sort = "Name";
    [ObservableProperty] private string theme = "Studio Gold";
    [ObservableProperty] private string accent = "#EAC75F";
    [ObservableProperty] private string sidebarSide = "Left";
    [ObservableProperty] private bool compactNavigation;
    [ObservableProperty] private bool trayEnabled;
    [ObservableProperty] private bool startInTray;
    [ObservableProperty] private bool closeToTray;
    [ObservableProperty] private bool rememberWorkspace = true;
    [ObservableProperty] private string workspaceStatus = "Window and view choices are remembered on normal exit. Search text is never stored.";
    public bool SavedRememberWorkspace => saved.RememberWorkspace;
    partial void OnRememberWorkspaceChanged(bool value) => ChangedPreferences();
    [ObservableProperty] private string trayStatus = "Tray is off. Save preferences to enable it.";
    public bool SavedTrayEnabled => saved.TrayEnabled;
    public bool SavedStartInTray => saved.StartInTray;
    public bool SavedCloseToTray => saved.TrayEnabled && saved.CloseToTray;
    [ObservableProperty] private string status = "Ready. Choose an app to install or manage.";
    [ObservableProperty] private string saveStatus = "Preferences are saved on this PC only.";
    [ObservableProperty] private string lastChecked = "Not checked";
    public IAsyncRelayCommand ScanCommand { get; }
    public IAsyncRelayCommand CheckCommand { get; }
    public IAsyncRelayCommand SaveCommand { get; }
    public IAsyncRelayCommand SaveSettingsCommand { get; }
    public IAsyncRelayCommand SaveAppearanceCommand { get; }
    public IRelayCommand DiscardCommand { get; }
    public IRelayCommand DiscardSettingsCommand { get; }
    public IRelayCommand DiscardAppearanceCommand { get; }
    public IRelayCommand CancelCommand { get; }
    public string InstalledCount => Applications.Count(a => a.IsDetected).ToString();
    public string UpdateCount => Applications.Count(a => a.HasUpdate).ToString();
    
    /// <summary>True while there is something for Cancel to stop.</summary>
    public bool CanCancel => OperationBusy || ScanCommand.IsRunning || CheckCommand.IsRunning || AutomaticAppCheckCommand.IsRunning || SelfUpdateCheckCommand.IsRunning;
    private void CancellableWorkChanged() { OnPropertyChanged(nameof(CanCancel)); CancelCommand.NotifyCanExecuteChanged(); }
    /// <summary>The Installed and Updates pages are already filtered, so the filter box only appears on Home and All Applications.</summary>
    public bool ShowCatalogFilter => Page is "Home" or "All Applications";
    public string ResultsText => VisibleApplications.Count == 1 ? "1 application" : $"{VisibleApplications.Count} applications";
    public bool EmptyResults => VisibleApplications.Count == 0;
    public bool HasPendingPreferenceWork => IsDirty || SaveSettingsCommand.IsRunning || SaveAppearanceCommand.IsRunning;
    public bool IsDirty => AppearanceIsDirty || Theme != saved.Theme || Accent != saved.Accent || SidebarSide != saved.SidebarSide ||
        CompactNavigation != saved.CompactNavigation || TrayEnabled != saved.TrayEnabled || StartInTray != saved.StartInTray || CloseToTray != saved.CloseToTray || AutomaticSelfUpdateChecks != saved.AutomaticSelfUpdateChecks ||
        AutomaticAppUpdateChecks != saved.AutomaticAppUpdateChecks || AppCheckIntervalHours != saved.AppCheckIntervalHours ||
        RememberWorkspace != saved.RememberWorkspace || SelfUpdateChannel != saved.SelfUpdateChannel || Applications.Any(a => a.Channel != saved.Channels.GetValueOrDefault(a.Definition.Id));
    public string DirtyText => IsDirty ? "Unsaved changes" : "All changes saved";
    public bool ThemeChangesPending => AppearanceIsDirty || Theme != saved.Theme || Accent != saved.Accent ||
        SidebarSide != saved.SidebarSide || CompactNavigation != saved.CompactNavigation;
    public bool SettingsChangesPending => TrayEnabled != saved.TrayEnabled || StartInTray != saved.StartInTray || CloseToTray != saved.CloseToTray ||
        RememberWorkspace != saved.RememberWorkspace || AutomaticSelfUpdateChecks != saved.AutomaticSelfUpdateChecks ||
        AutomaticAppUpdateChecks != saved.AutomaticAppUpdateChecks || AppCheckIntervalHours != saved.AppCheckIntervalHours ||
        SelfUpdateChannel != saved.SelfUpdateChannel || Applications.Any(a => a.Channel != saved.Channels.GetValueOrDefault(a.Definition.Id));
    public string ScopedDirtyText => Page == "Themes" ? (ThemeChangesPending ? "Unsaved appearance preview" : "Appearance saved")
        : SettingsChangesPending ? "Unsaved settings" : "Settings saved";
    public MainViewModel(IInstallationInventory inventory, IReleaseDiscovery releases, IPreferencesStore store, ISelfUpdateService? selfUpdates = null, IAppManagement? management = null)
    {
        this.inventory = inventory; this.releases = releases; this.store = store;
        this.management = management;
        ConfigureSelfUpdates(selfUpdates);
        foreach (var app in BuiltInCatalog.Applications) Applications.Add(new(app, CardsChanged));
        ScanCommand = new AsyncRelayCommand(ScanAsync);
        CheckCommand = new AsyncRelayCommand(CheckAsync);
        AutomaticAppCheckCommand = new AsyncRelayCommand(CheckAutomaticAppsAsync);
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        SaveSettingsCommand = new AsyncRelayCommand(token => SaveAsync(token, false));
        SaveAppearanceCommand = new AsyncRelayCommand(token => SaveAsync(token, true));
        DiscardCommand = new RelayCommand(() => Apply(saved));
        DiscardSettingsCommand = new RelayCommand(() => RebasePreferences(saved, AppearanceOnly(saved, CapturePreferences())));
        DiscardAppearanceCommand = new RelayCommand(() => Apply(AppearanceOnly(CapturePreferences(), saved)));
        CancelCommand = new RelayCommand(() => { operationCancellation?.Cancel(); AutomaticAppCheckCommand.Cancel(); CheckCommand.Cancel(); ScanCommand.Cancel(); SelfUpdateCheckCommand.Cancel(); SelfUpdateInstallCommand.Cancel(); }, () => CanCancel);
        foreach (var command in new[] { ScanCommand, CheckCommand, AutomaticAppCheckCommand, SelfUpdateCheckCommand })
            command.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(IAsyncRelayCommand.IsRunning)) CancellableWorkChanged(); };
        RefreshVisible();
    }
    public async Task InitializeAsync(CancellationToken token, bool checkOnStartup = true)
    {
        var (preferences, warning) = await store.LoadAsync(token);
        saved = preferences; Apply(preferences); SettingsUnreadable = warning is not null;
        SaveStatus = warning ?? (saved.AutomaticSelfUpdateChecks ? "Preferences loaded. Automatic DegenHub checks are enabled." : "Preferences loaded. Automatic DegenHub checks are off.");
        await ScanCommand.ExecuteAsync(null);
        await RefreshActivityAsync();
        PreferencesSaved?.Invoke();
        if (checkOnStartup) await RunStartupChecksAsync(token);
    }
    public async Task RunStartupChecksAsync(CancellationToken token)
    {
        if (token.IsCancellationRequested) return;
        if (saved.AutomaticSelfUpdateChecks && !SelfUpdateCheckCommand.IsRunning) await SelfUpdateCheckCommand.ExecuteAsync(null);
        if (token.IsCancellationRequested) return;
        if (saved.AutomaticAppUpdateChecks && !AutomaticAppCheckCommand.IsRunning) await AutomaticAppCheckCommand.ExecuteAsync(null);
    }
    public string LastWorkspacePage { get; private set; } = "Home";
    partial void OnPageChanged(string value) { if (value != "Settings") LastWorkspacePage = value; OnPropertyChanged(nameof(ShowCatalogFilter)); OnPropertyChanged(nameof(ScopedDirtyText)); RefreshVisible(); }
    partial void OnSearchChanged(string value) => RefreshVisible();
    partial void OnFilterChanged(string value) => RefreshVisible();
    partial void OnSortChanged(string value) => RefreshVisible();
    partial void OnThemeChanged(string value)
    {
        if (!loading)
        {
            if (AppearanceCatalog.Theme(value).PrefersLight) ThemeMode = "Light"; else if (value is "Dark" or "AMOLED Black") ThemeMode = "Dark";
            UseCustomAccent = false; SetPresetAccent();
        }
        ChangedAppearance();
    }
    partial void OnAccentChanged(string value)
    {
        if (!loading && !syncingAccent) UseCustomAccent = true;
        SyncRgb(); ChangedAppearance();
    }
    partial void OnSidebarSideChanged(string value) => ChangedAppearance();
    partial void OnCompactNavigationChanged(bool value) => ChangedAppearance();
    partial void OnTrayEnabledChanged(bool value) { if (!value) CloseToTray = false; ChangedPreferences(); }
    partial void OnStartInTrayChanged(bool value) => ChangedPreferences();
    partial void OnCloseToTrayChanged(bool value) { if (value) TrayEnabled = true; ChangedPreferences(); }
    private void ChangedPreferences()
    {
        if (loading) return;
        OnPropertyChanged(nameof(IsDirty)); OnPropertyChanged(nameof(DirtyText)); OnPropertyChanged(nameof(ScopedDirtyText));
    }
    private void ChangedAppearance()
    {
        if (loading) return;
        OnPropertyChanged(nameof(AccentFeedback));
        OnPropertyChanged(nameof(IsDirty)); OnPropertyChanged(nameof(DirtyText)); OnPropertyChanged(nameof(ScopedDirtyText)); AppearanceChanged?.Invoke();
    }
    private void CardsChanged()
    {
        if (loading) return;
        foreach (var property in new[] { nameof(InstalledCount), nameof(UpdateCount), nameof(IsDirty), nameof(DirtyText), nameof(ScopedDirtyText) })
            OnPropertyChanged(property);
        OnPropertyChanged(nameof(CanReviewUpdateBatch)); RefreshUpdateNotices(); RefreshVisible();
    }
    public void RefreshVisible()
    {
        IEnumerable<AppCardViewModel> items = Applications;
        // The Installed and Updates pages ignore the saved filter so they never show a contradictory empty list.
        var filter = ShowCatalogFilter ? Filter : "All";
        if (Page == "Installed" || filter == "Detected") items = items.Where(a => a.IsDetected);
        if (Page == "Updates" || filter == "Updates") items = items.Where(a => a.HasUpdate);
        if (filter == "Not detected") items = items.Where(a => !a.IsDetected);
        if (!string.IsNullOrWhiteSpace(Search))
            items = items.Where(a => (a.Name + " " + a.Description).Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));
        items = Sort == "Updates first" ? items.OrderByDescending(a => a.HasUpdate).ThenBy(a => a.Name) :
            Sort == "Detected first" ? items.OrderByDescending(a => a.IsDetected).ThenBy(a => a.Name) : items.OrderBy(a => a.Name);
        var next = items.ToArray();
        if (!VisibleApplications.SequenceEqual(next))
        {
            VisibleApplications.Clear(); foreach (var app in next) VisibleApplications.Add(app);
        }
        OnPropertyChanged(nameof(ResultsText)); OnPropertyChanged(nameof(EmptyResults));
    }
    private async Task ScanAsync(CancellationToken token)
    {
        try
        {
            Status = "Reading supported Windows installation registrations…";
            var result = await inventory.ScanAsync(token);
            ApplyInventory(result);
            Status = result.Warnings.Count == 0 ? "Inventory refreshed. Detected files have not been authenticated."
                : string.Join(" ", result.Warnings);
        }
        catch (OperationCanceledException) { ApplyInventory(new([], ["Inventory scan cancelled."])); Status = "Inventory scan cancelled."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException)
        { ApplyInventory(new([], ["Inventory unavailable."])); Status = "Inventory could not be read. No system changes were made."; }
    }
    [ObservableProperty] private string managedUpdateHealth = "No managed-app check this session.";
    [ObservableProperty] private string managedUpdateLastSuccess = "None this session.";
    private Task CheckAsync(CancellationToken token) => CheckReleasesAsync(token, false);
    private async Task CheckReleasesAsync(CancellationToken token, bool automatic)
    {
        bool entered = false;
        var options = saved;
        int failures = 0, completed = 0;
        string scope = automatic ? "Detected installed apps" : "All managed catalog apps";
        try
        {
            entered = await releaseCheckGate.WaitAsync(0, token);
            if (!entered) return;
            Status = "Checking official GitHub release metadata.";
            foreach (var app in Applications)
            {
                token.ThrowIfCancellationRequested();
                if (automatic && !AutomaticOptionsCurrent(options)) { AutomaticAppCheckStatus = "Scheduled check paused while preferences change or app work is active."; return; }
                if (automatic && !app.IsDetected) continue;
                var channel = automatic ? options.Channels.GetValueOrDefault(app.Definition.Id) : app.Channel;
                app.ReleaseStatus = "Checking.";
                try
                {
                    var result = await releases.FindAsync(app.Definition, channel, token);
                    if (app.Channel != channel || automatic && !AutomaticOptionsCurrent(options)) continue;
                    app.Release = result.Release; app.ReleaseStatus = result.Status;
                    if (result.MetadataAvailable) completed++; else failures++;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or System.Text.Json.JsonException or TaskCanceledException)
                {
                    token.ThrowIfCancellationRequested();
                    if (app.Channel != channel || automatic && !AutomaticOptionsCurrent(options)) continue;
                    app.Release = null; app.ReleaseStatus = "Check failed or timed out. Try again later."; failures++;
                }
            }
            if (automatic && !AutomaticOptionsCurrent(options)) { AutomaticAppCheckStatus = "Scheduled check paused; saved preferences changed."; return; }
            LastChecked = DateTimeOffset.Now.ToString("g");
            ManagedUpdateHealth = failures > 0 ? $"{scope}: {failures} checks failed; retry this scope."
                : completed == 0 ? $"{scope}: no current release results were returned." : $"{scope}: {completed} metadata checks completed.";
            if (failures == 0 && completed > 0) ManagedUpdateLastSuccess = LastChecked + " (" + scope + ")";
            if (automatic) AutomaticAppCheckStatus = failures == 0 ? "Installed-app metadata checked: " + LastChecked : $"{failures} scheduled check(s) failed. The next attempt uses the saved interval.";
            Status = failures == 0 ? "Release checks completed. Each app operation requires your confirmation."
                : $"{failures} release check(s) failed. No packages were downloaded.";
        }
        catch (OperationCanceledException)
        {
            if (entered)
            {
                foreach (var app in Applications.Where(a => a.ReleaseStatus == "Checking.")) app.ReleaseStatus = "Cancelled";
                Status = "Release checks cancelled.";
                ManagedUpdateHealth = scope + ": cancelled.";
                if (automatic) AutomaticAppCheckStatus = "Scheduled check cancelled.";
            }
        }
        finally
        {
            if (entered)
            {
                if (automatic) foreach (var app in Applications.Where(a => a.ReleaseStatus == "Checking.")) app.ReleaseStatus = "Scheduled check paused.";
                releaseCheckGate.Release();
            }
        }
    }
    private Task SaveAsync(CancellationToken token) => SaveAsync(token, null);
    private async Task SaveAsync(CancellationToken token, bool? appearance)
    {
        bool entered = false;
        try
        {
            await preferenceWriteGate.WaitAsync(token); entered = true;
            if (appearance != false && UseCustomAccent && !AccentIsValid)
                throw new InvalidDataException("The RGB and hexadecimal accent must agree before saving.");
            var draft = CapturePreferences();
            var submitted = appearance switch { true => AppearanceOnly(saved, draft), false => AppearanceOnly(draft, saved), _ => draft };
            var next = await store.UpdateAsync(saved, submitted.Validate(), token);
            // Keep every post-submit edit, including changes on the page being saved.
            var pending = CapturePreferences();
            if (AppearanceCatalog.ValidHex(pending.Accent)) pending = pending with { Accent = pending.Accent.ToUpperInvariant() };
            RebasePreferences(next, pending, submitted);
            SaveStatus = appearance == true ? "Appearance saved." : "Settings saved.";
            ChangedAppearance(); OnPropertyChanged(nameof(CanReviewUpdateBatch)); PreferencesSaved?.Invoke();
        }
        catch (InvalidDataException ex) when (UnreadableState.Of(ex) == StateFile.Settings)
        { SettingsUnreadable = true; SaveStatus = "Could not save preferences because the saved settings file can't be read. Set it aside to start again from defaults; the file is kept."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { SaveStatus = "Could not save preferences. DegenHub's local settings folder could not be written: " + ex.Message; }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        { SaveStatus = "Could not save preferences. " + (ex.Message.Length > 0 ? ex.Message : "Check the appearance values."); }
        catch (OperationCanceledException) { SaveStatus = "Save cancelled."; }
        finally { if (entered) preferenceWriteGate.Release(); }
    }
    private Preferences CapturePreferences() => new Preferences { Theme = Theme, Accent = Accent, SidebarSide = SidebarSide,
            ThemeMode = ThemeMode, UseCustomAccent = UseCustomAccent, BodyFont = BodyFont, HeadingFont = HeadingFont, TextSize = TextSize,
            Density = Density, RoundedCorners = RoundedCorners, AlwaysOnTop = AlwaysOnTop, NavigationWidth = NavigationWidth,
            CompactNavigation = CompactNavigation, TrayEnabled = TrayEnabled, StartInTray = StartInTray, CloseToTray = CloseToTray, RememberWorkspace = RememberWorkspace, AutomaticSelfUpdateChecks = AutomaticSelfUpdateChecks,
            AutomaticAppUpdateChecks = AutomaticAppUpdateChecks, AppCheckIntervalHours = AppCheckIntervalHours,
            SkippedReleases = new(saved.SkippedReleases, StringComparer.Ordinal),
            AcknowledgedUpdates = new(saved.AcknowledgedUpdates, StringComparer.Ordinal), Animations = saved.Animations,
            SelfUpdateChannel = SelfUpdateChannel, Channels = Applications.ToDictionary(a => a.Definition.Id, a => a.Channel) };
    private static Preferences AppearanceOnly(Preferences target, Preferences appearance) => target with
    {
        Theme = appearance.Theme, Accent = appearance.Accent, ThemeMode = appearance.ThemeMode,
        UseCustomAccent = appearance.UseCustomAccent, BodyFont = appearance.BodyFont, HeadingFont = appearance.HeadingFont,
        TextSize = appearance.TextSize, Density = appearance.Density, RoundedCorners = appearance.RoundedCorners,
        AlwaysOnTop = appearance.AlwaysOnTop, SidebarSide = appearance.SidebarSide, NavigationWidth = appearance.NavigationWidth,
        CompactNavigation = appearance.CompactNavigation
    };
    private void RebasePreferences(Preferences latest, Preferences? pending = null, Preferences? baseline = null)
    {
        var preview = PreferenceChanges.RebasePreview(baseline ?? saved, pending ?? CapturePreferences(), latest);
        var rgb = (AccentRed, AccentGreen, AccentBlue);
        bool keepRgb = preview.UseCustomAccent == true && preview.Accent == Accent;
        saved = latest; Apply(preview);
        if (keepRgb)
        {
            syncingAccent = true;
            try { AccentRed = rgb.AccentRed; AccentGreen = rgb.AccentGreen; AccentBlue = rgb.AccentBlue; }
            finally { syncingAccent = false; }
        }
    }
    private void Apply(Preferences value)
    {
        loading = true;
        try
        {
            Theme = value.Theme; Accent = value.Accent; SidebarSide = value.SidebarSide; CompactNavigation = value.CompactNavigation;
            ApplyAppearancePreferences(value);
            TrayEnabled = value.TrayEnabled; StartInTray = value.StartInTray; CloseToTray = value.CloseToTray; RememberWorkspace = value.RememberWorkspace;
            AutomaticSelfUpdateChecks = value.AutomaticSelfUpdateChecks; SelfUpdateChannel = value.SelfUpdateChannel;
            AutomaticAppUpdateChecks = value.AutomaticAppUpdateChecks; AppCheckIntervalHours = value.AppCheckIntervalHours;
            foreach (var app in Applications) { app.Channel = value.Channels.GetValueOrDefault(app.Definition.Id); app.SkippedVersion = value.SkippedReleases.GetValueOrDefault(app.Definition.Id); }
        }
        finally { loading = false; }
        SaveStatus = "Saved preferences restored."; ChangedAppearance(); CardsChanged();
    }
}
