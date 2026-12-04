using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DegenHub.App;
using DegenHub.App.ViewModels;
using DegenHub.Core;
namespace DegenHub.Tests;

internal static class SetupAvailabilityUiChecks
{
    public static void Run(Action<bool, string> check, bool screenshots)
    {
        void Pump() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
        var releases = new Releases(); var model = new MainViewModel(new Inventory(), releases, new Store());
        var window = new MainWindow(model); window.Show(); Pump();
        var choose = window.ShowSetupAppsAsync(["lootdrop"]); Pump();
        var dialog = window.OwnedWindows.Single();
        var channel = dialog.GetVisualDescendants().OfType<ComboBox>().Single();
        var proceed = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Review selected apps");
        check(!proceed.IsEnabled, "Setup review stays disabled while release availability is pending");
        channel.SelectedItem = ReleaseChannel.Beta; Pump();
        check(!proceed.IsEnabled, "Changing setup channel clears availability from the previous selection");
        var app = BuiltInCatalog.Applications.Single(a => a.Id == "lootdrop"); AppVersion.TryParse("1.0.0-beta.1", out var version); var name = PackagePolicy.InstallerName(app, version!);
        releases.Beta.SetResult(new(new("v" + version, version!, true, DateTimeOffset.UnixEpoch, 1, "Fixture",
            new(name, $"https://github.com/{app.Repository}/releases/download/v{version}/{name}", 1, new string('a', 64))), "Available")); Pump();
        check(proceed.IsEnabled, "Verified availability enables review for the explicitly selected channel");
        // Deliberately ignore cancellation in this provider to exercise a late stale reply.
        releases.Stable.SetResult(new(null, "No stable installer")); Pump();
        check(proceed.IsEnabled && (ReleaseChannel)channel.SelectedItem! == ReleaseChannel.Beta, "A stale Stable reply cannot override a newer Beta availability result");
        channel.SelectedItem = ReleaseChannel.Stable; Pump();
        check(!proceed.IsEnabled && dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("Choose Beta explicitly") == true),
            "Beta-only guidance is rendered and does not enable a Stable-channel plan");
        if (screenshots)
        {
            using var frame = dialog.CaptureRenderedFrame(); frame!.Save("artifacts/previews/Setup-Channel-Availability.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        dialog.Close(false); Pump();
        check(choose.IsCompletedSuccessfully && model.Applications.All(a => a.Channel == ReleaseChannel.Stable) && !model.OperationBusy,
            "Cancelling setup availability closes cleanly without committing channel previews or starting operations");
        window.RequestExit(); Pump();
    }
    private sealed class Releases : IReleaseDiscovery
    {
        public readonly TaskCompletionSource<ReleaseResult> Stable = new(), Beta = new();
        public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => channel == ReleaseChannel.Stable ? Stable.Task : Beta.Task;
    }
    private sealed class Inventory : IInstallationInventory
    { public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult([], [])); }
    private sealed class Store : IPreferencesStore
    {
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((new Preferences(), (string?)null));
        public Task SaveAsync(Preferences value, CancellationToken token) => throw new InvalidOperationException("Availability UI must not save preferences.");
    }
}
