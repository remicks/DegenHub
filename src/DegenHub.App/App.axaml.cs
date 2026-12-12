using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using DegenHub.App.ViewModels;
using DegenHub.Infrastructure;
using DegenHub.Windows;

namespace DegenHub.App;
public partial class App : Application
{
    private HttpClient? http;
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Explicit composition root: every side-effect boundary is constructor-injected.
            http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(10) });
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DegenHub");
            var store = new PreferencesStore(directory);
            using var trustStream = AssetLoader.Open(new Uri("avares://DegenHub.App/Assets/update-trust.json"));
            using var trustBuffer = new MemoryStream(); trustStream.CopyTo(trustBuffer);
            var keys = StrictJson.Read<UpdateKeySet>(trustBuffer.ToArray(), 32768);
            var current = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(App).Assembly)!.InformationalVersion.Split('+')[0];
            if (!DegenHub.Core.AppVersion.TryParse(current, out var version)) throw new InvalidDataException("Application version is invalid.");
            var selfUpdates = new SelfUpdateService(new GitHubUpdateTransport(http), new UpdateManifestVerifier(keys.Keys),
                UpdateCheckpointStore.ForStable(directory), version!, Path.Combine(directory, "Updates"),
                betaCheckpoints: UpdateCheckpointStore.ForBeta(directory));
            var inventory = new WindowsInventory();
            var releases = new GitHubReleaseDiscovery(http);
            var management = new WindowsAppManagement(inventory, releases, new ManagedPackageDownload(http, Path.Combine(directory, "Packages")), new NativeRunner(), new OperationHistoryStore(directory));
            var model = new MainViewModel(inventory, releases, store, selfUpdates, management);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
            timer.Tick += async (_, _) => { if (model.SavedAutomaticSelfUpdateChecks && model.SavedSelfUpdateChannelIsSelected && !model.SelfUpdateCheckCommand.IsRunning) await model.SelfUpdateCheckCommand.ExecuteAsync(null); };
            model.PreferencesSaved += () => { if (model.SavedAutomaticSelfUpdateChecks) timer.Start(); else timer.Stop(); };
            var window = new MainWindow(model, DegenHub.Core.SetupAppRequest.ParseArguments(desktop.Args ?? []), new WorkspaceStore(directory));
            window.EnableSelfUpdates(version!.ToString());
            if (SelfUpdateRestart.UpdatedFrom is { } previous) model.ShowSelfUpdateResult(previous);
            // Keeps the version in Windows Installed apps right after in-app updates and restores.
            try { new HubInstallation().RefreshVersion(AppContext.BaseDirectory, version!.ToString()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            if (SelfUpdateRestart.RecoveryMessage is { } recovery) model.SelfUpdateStatus = recovery;
            desktop.MainWindow = window;
            Program.Instance?.StartRouting(ids => Dispatcher.UIThread.InvokeAsync(() => window.RouteActivationAsync(ids)));
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            var tray = new TrayController(model, window, () => new AvaloniaTrayHost(this));
            var appChecks = new InstalledUpdateScheduler(model, new DispatcherAppCheckTimer());
            desktop.Exit += (_, _) => { appChecks.Dispose(); tray.Dispose(); timer.Stop(); model.AutomaticAppCheckCommand.Cancel(); model.CheckCommand.Cancel(); model.ScanCommand.Cancel(); model.SelfUpdateCheckCommand.Cancel(); model.SelfUpdateInstallCommand.Cancel(); http.Dispose(); };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
