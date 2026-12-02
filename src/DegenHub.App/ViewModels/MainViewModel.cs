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
    public static readonly string[] Pages = ["Home", "All Applications", "Installed", "Updates", "Downloads", "Settings", "Themes", "Help", "About"];
    [ObservableProperty] private string page = "Home";
    [ObservableProperty] private string search = "";
    [ObservableProperty] private string filter = "All";
    [ObservableProperty] private string sort = "Name";
    [ObservableProperty] private string theme = "Degenerates Gold";
    [ObservableProperty] private string accent = "#EAC75F";
    [ObservableProperty] private string sidebarSide = "Left";
    [ObservableProperty] private bool compactNavigation;
    [ObservableProperty] private bool trayEnabled;
    [ObservableProperty] private bool closeToTray;
    [ObservableProperty] private string trayStatus = "Tray is off. Save preferences to enable it.";
    public bool SavedTrayEnabled => saved.TrayEnabled;
    public bool SavedCloseToTray => saved.TrayEnabled && saved.CloseToTray;
    [ObservableProperty] private string status = "Ready. Choose an app to install or manage.";
    [ObservableProperty] private string saveStatus = "Preferences are saved on this PC only.";
    [ObservableProperty] private string lastChecked = "Not checked";
    public IAsyncRelayCommand ScanCommand { get; }
    public IAsyncRelayCommand CheckCommand { get; }
    public IAsyncRelayCommand SaveCommand { get; }
    public IRelayCommand DiscardCommand { get; }
    public IRelayCommand CancelCommand { get; }
    public string InstalledCount => Applications.Count(a => a.IsDetected).ToString();
    public string UpdateCount => Applications.Count(a => a.HasUpdate).ToString();
    public string SelectedText => $"{Applications.Count(a => a.Selected)} selected";
    public string ResultsText => $"{VisibleApplications.Count} applications";
    public bool EmptyResults => VisibleApplications.Count == 0;
    public bool IsDirty => Theme != saved.Theme || Accent != saved.Accent || SidebarSide != saved.SidebarSide ||
        CompactNavigation != saved.CompactNavigation || TrayEnabled != saved.TrayEnabled || CloseToTray != saved.CloseToTray || AutomaticSelfUpdateChecks != saved.AutomaticSelfUpdateChecks ||
        SelfUpdateChannel != saved.SelfUpdateChannel || Applications.Any(a => a.Channel != saved.Channels.GetValueOrDefault(a.Definition.Id));
    public string DirtyText => IsDirty ? "Unsaved changes" : "All changes saved";
    public MainViewModel(IInstallationInventory inventory, IReleaseDiscovery releases, IPreferencesStore store, ISelfUpdateService? selfUpdates = null, IAppManagement? management = null)
    {
        this.inventory = inventory; this.releases = releases; this.store = store;
        this.management = management;
        ConfigureSelfUpdates(selfUpdates);
        foreach (var app in BuiltInCatalog.Applications) Applications.Add(new(app, CardsChanged));
        ScanCommand = new AsyncRelayCommand(ScanAsync);
        CheckCommand = new AsyncRelayCommand(CheckAsync);
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        DiscardCommand = new RelayCommand(() => Apply(saved));
        CancelCommand = new RelayCommand(() => { operationCancellation?.Cancel(); CheckCommand.Cancel(); ScanCommand.Cancel(); SelfUpdateCheckCommand.Cancel(); SelfUpdateDownloadCommand.Cancel(); });
        RefreshVisible();
    }
    public async Task InitializeAsync(CancellationToken token)
    {
        var (preferences, warning) = await store.LoadAsync(token);
        saved = preferences; Apply(preferences);
        SaveStatus = warning ?? (saved.AutomaticSelfUpdateChecks ? "Preferences loaded. Automatic DegenHub checks are enabled." : "Preferences loaded. Automatic DegenHub checks are off.");
        await ScanCommand.ExecuteAsync(null);
        await RefreshActivityAsync();
        PreferencesSaved?.Invoke();
        if (saved.AutomaticSelfUpdateChecks) await SelfUpdateCheckCommand.ExecuteAsync(null);
    }
    partial void OnPageChanged(string value) => RefreshVisible();
    partial void OnSearchChanged(string value) => RefreshVisible();
    partial void OnFilterChanged(string value) => RefreshVisible();
    partial void OnSortChanged(string value) => RefreshVisible();
    partial void OnThemeChanged(string value) => ChangedAppearance();
    partial void OnAccentChanged(string value) => ChangedAppearance();
    partial void OnSidebarSideChanged(string value) => ChangedAppearance();
    partial void OnCompactNavigationChanged(bool value) => ChangedAppearance();
    partial void OnTrayEnabledChanged(bool value) { if (!value) CloseToTray = false; ChangedAppearance(); }
    partial void OnCloseToTrayChanged(bool value) { if (value) TrayEnabled = true; ChangedAppearance(); }
    private void ChangedAppearance()
    {
        if (loading) return;
        OnPropertyChanged(nameof(IsDirty)); OnPropertyChanged(nameof(DirtyText)); AppearanceChanged?.Invoke();
    }
    private void CardsChanged()
    {
        if (loading) return;
        foreach (var property in new[] { nameof(InstalledCount), nameof(UpdateCount), nameof(SelectedText), nameof(IsDirty), nameof(DirtyText) })
            OnPropertyChanged(property);
        RefreshVisible();
    }
    public void RefreshVisible()
    {
        IEnumerable<AppCardViewModel> items = Applications;
        if (Page == "Installed" || Filter == "Detected") items = items.Where(a => a.IsDetected);
        if (Page == "Updates" || Filter == "Updates") items = items.Where(a => a.HasUpdate);
        if (Filter == "Not detected") items = items.Where(a => !a.IsDetected);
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
            foreach (var app in Applications) app.Installations = result.Installations.Where(i => i.AppId == app.Definition.Id).ToArray();
            Status = result.Warnings.Count == 0 ? "Inventory refreshed. Detected files have not been authenticated."
                : string.Join(" ", result.Warnings);
        }
        catch (OperationCanceledException) { Status = "Inventory scan cancelled."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { Status = "Inventory could not be read. No system changes were made."; }
    }
    private async Task CheckAsync(CancellationToken token)
    {
        Status = "Checking official GitHub release metadata…";
        int failures = 0;
        try
        {
            foreach (var app in Applications)
            {
                token.ThrowIfCancellationRequested();
                var channel = app.Channel;
                app.ReleaseStatus = "Checking…";
                try
                {
                    var result = await releases.FindAsync(app.Definition, channel, token);
                    if (app.Channel != channel) continue; // A changed channel invalidates the in-flight result.
                    app.Release = result.Release; app.ReleaseStatus = result.Status;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or System.Text.Json.JsonException or TaskCanceledException)
                {
                    token.ThrowIfCancellationRequested();
                    app.Release = null; app.ReleaseStatus = "Check failed or timed out. Try again later."; failures++;
                }
            }
            LastChecked = DateTimeOffset.Now.ToString("g");
            Status = failures == 0 ? "Release checks completed. Each app operation requires your confirmation."
                : $"{failures} release check(s) failed. No packages were downloaded.";
        }
        catch (OperationCanceledException)
        {
            foreach (var app in Applications.Where(a => a.ReleaseStatus == "Checking…")) app.ReleaseStatus = "Cancelled";
            Status = "Release checks cancelled.";
        }
    }
    private async Task SaveAsync(CancellationToken token)
    {
        try
        {
            var next = new Preferences { Theme = Theme, Accent = Accent, SidebarSide = SidebarSide,
                CompactNavigation = CompactNavigation, TrayEnabled = TrayEnabled, CloseToTray = CloseToTray, AutomaticSelfUpdateChecks = AutomaticSelfUpdateChecks,
                SelfUpdateChannel = SelfUpdateChannel, Channels = Applications.ToDictionary(a => a.Definition.Id, a => a.Channel) }.Validate();
            await store.SaveAsync(next, token); saved = next; Accent = next.Accent;
            SaveStatus = "Preferences saved."; ChangedAppearance(); PreferencesSaved?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { SaveStatus = "Could not save preferences. Use a six-digit hexadecimal accent and a writable local settings folder."; }
        catch (OperationCanceledException) { SaveStatus = "Save cancelled."; }
    }
    private void Apply(Preferences value)
    {
        loading = true;
        try
        {
            Theme = value.Theme; Accent = value.Accent; SidebarSide = value.SidebarSide; CompactNavigation = value.CompactNavigation;
            TrayEnabled = value.TrayEnabled; CloseToTray = value.CloseToTray;
            AutomaticSelfUpdateChecks = value.AutomaticSelfUpdateChecks; SelfUpdateChannel = value.SelfUpdateChannel;
            foreach (var app in Applications) app.Channel = value.Channels.GetValueOrDefault(app.Definition.Id);
        }
        finally { loading = false; }
        SaveStatus = "Saved preferences restored."; ChangedAppearance(); CardsChanged();
    }
}
