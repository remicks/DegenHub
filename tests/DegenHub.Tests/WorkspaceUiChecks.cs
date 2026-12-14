using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DegenHub.App;
using DegenHub.App.ViewModels;
using DegenHub.Core;
namespace DegenHub.Tests;

internal static class WorkspaceUiChecks
{
    public static void Run(Action<bool, string> check, bool screenshots)
    {
        void Pump() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
        var preferences = new PreferencesFixture();
        var state = new StateFixture { Value = new() { Window = new(40, 30, 1024, 700), Page = "Installed", Filter = "Detected", Sort = "Updates first" } };
        var model = Model(preferences); var window = new MainWindow(model, workspace: state); window.Show(); Pump();
        check(model.Page == "Installed" && model.Filter == "Detected" && model.Sort == "Updates first" && model.Search.Length == 0,
            "Opening a workspace restores the saved view without restoring search text");
        model.Theme = "Forest Mist"; model.Search = "private search"; model.Page = "Themes";
        window.Hide(); window.RouteActivationAsync([]).GetAwaiter().GetResult(); Pump();
        check(window.IsVisible && model.Theme == "Forest Mist" && model.Search == "private search" && model.Page == "Themes" && preferences.Loads == 1,
            "Relaunch activation reveals the existing window without reloading preferences or losing the current preview");
        window.WindowState = WindowState.Maximized; window.WindowState = WindowState.Minimized;
        window.RouteActivationAsync([]).GetAwaiter().GetResult(); Pump();
        check(window.WindowState == WindowState.Maximized, "Activating a minimized maximized window restores its maximized state");
        window.WindowState = WindowState.Normal; Pump();
        model.OperationBusy = true;
        window.RouteActivationAsync(["lootdrop"]).GetAwaiter().GetResult(); Pump();
        check(window.OwnedWindows.Count == 0 && model.Page == "Downloads" && window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "RetrySetupApps"),
            "A setup handoff during app work is retained for explicit later review instead of opening another installer");
        model.OperationBusy = false;
        var review = window.ShowSetupAppsAsync(["lootdrop"]); Pump();
        window.RouteActivationAsync(["rmpcs"]).GetAwaiter().GetResult(); Pump();
        check(window.OwnedWindows.Count == 1 && model.Status.Contains("kept for later review"), "An incoming selection never creates overlapping setup dialogs");
        window.OwnedWindows.Single().Close(false); Pump(); check(review.IsCompletedSuccessfully, "The original setup review can still close normally after another handoff");
        model.Page = "Settings"; model.Filter = "Not detected"; model.Sort = "Detected first";
        if (screenshots)
        {
            Pump();
            var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "PageScroll"); scroll.Offset = new(0, 550); Pump();
            using var frame = window.CaptureRenderedFrame(); frame!.Save("artifacts/previews/Remember-Workspace.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            scroll.Offset = default; Pump();
        }
        window.RequestExit(); Pump();
        var draftPrompt = window.OwnedWindows.Single();
        check(window.IsVisible && state.Saves == 0 &&
            draftPrompt.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Cancel" && b.IsDefault),
            "Real exit with an unsaved draft pauses with Cancel as the default");
        draftPrompt.Close(false); Pump();
        check(window.IsVisible && model.IsDirty && state.Saves == 0, "Cancelling exit preserves the draft without saving workspace");
        window.RequestExit(); Pump();
        var discard = window.OwnedWindows.Single().GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Discard and exit");
        discard.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Pump();
        check(!window.IsVisible && state.Saves == 1 && state.Value?.Page == "Settings" && state.Value.Filter == "Not detected" && state.Value.Sort == "Detected first",
            "Normal exit writes the current view and waits for workspace persistence before closing");
        check(preferences.Writes == 0 && preferences.Value.Theme == "Degenerates Gold", "Workspace persistence cannot commit unsaved theme or app preferences");
        var restored = Model(preferences); var reopened = new MainWindow(restored, workspace: state); reopened.Show(); Pump();
        check(restored.Page == "Settings" && restored.Search.Length == 0 && restored.Theme == "Degenerates Gold", "A later window restores only persisted workspace and saved settings");
        var remember = reopened.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Content is TextBlock text && text.Text == "Remember window position, size, page, filters and sorting");
        check(remember.IsChecked == true, "The rendered workspace option reflects the saved enabled preference");
        remember.IsChecked = false; Pump();
        check(restored.SavedRememberWorkspace && restored.IsDirty && state.Clears == 0, "Disabling remembered state in preview has no persistence effect until Save");
        restored.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult(); Pump();
        check(!restored.SavedRememberWorkspace && state.Clears > 0 && state.Value is null, "Saving the opt-out clears remembered data independently of other preferences");
        int saves = state.Saves; reopened.RequestExit(); Pump(); check(state.Saves == saves, "Exiting after opting out does not recreate workspace data");

        var bad = new StateFixture { RejectLoad = true }; var badModel = Model(new PreferencesFixture()); var badWindow = new MainWindow(badModel, workspace: bad); badWindow.Show(); Pump();
        check(badModel.WorkspaceStatus.Contains("original file was retained") && badModel.Page == "Home", "A corrupt workspace uses defaults with an actionable retained-data warning");
        badWindow.RequestExit(); Pump(); check(bad.Saves == 0 && bad.Clears == 0, "Automatic close does not overwrite an unreadable workspace with defaults");

        var failedWrite = new StateFixture { RejectSave = true }; var failWindow = new MainWindow(Model(new PreferencesFixture()), workspace: failedWrite); failWindow.Show(); Pump();
        failWindow.RequestExit(); Pump(); check(!failWindow.IsVisible, "An unavailable workspace file does not prevent the user from exiting the hub");
    }
    internal static MainViewModel Model(PreferencesFixture preferences) => new(new Inventory(), new Releases(), preferences);
    internal sealed class PreferencesFixture : IPreferencesStore
    {
        public Preferences Value = new(); public int Writes, Loads;
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) { Loads++; return Task.FromResult((Value, (string?)null)); }
        public Task SaveAsync(Preferences value, CancellationToken token) { Value = value.Validate(); Writes++; return Task.CompletedTask; }
    }
    private sealed class StateFixture : IWorkspaceStore
    {
        public WorkspaceState? Value; public int Saves, Clears; public bool RejectLoad, RejectSave;
        public Task<WorkspaceState?> LoadAsync(CancellationToken token) => RejectLoad ? throw new InvalidDataException("Fixture corrupted state") : Task.FromResult(Value);
        public Task SaveAsync(WorkspaceState value, CancellationToken token) { if (RejectSave) throw new IOException("Fixture unavailable state"); Value = value; Saves++; return Task.CompletedTask; }
        public Task ClearAsync(CancellationToken token) { Value = null; Clears++; return Task.CompletedTask; }
    }
    private sealed class Inventory : IInstallationInventory
    { public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult([], [])); }
    private sealed class Releases : IReleaseDiscovery
    { public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => Task.FromResult(new ReleaseResult(null, "Fixture")); }
}
