using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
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
            var store = new PreferencesStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DegenHub"));
            var model = new MainViewModel(new WindowsInventory(), new GitHubReleaseDiscovery(http), store);
            desktop.MainWindow = new MainWindow(model);
            desktop.Exit += (_, _) => { model.CheckCommand.Cancel(); model.ScanCommand.Cancel(); http.Dispose(); };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
