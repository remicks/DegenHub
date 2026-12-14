using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Layout;
using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.App;

public sealed partial class MainWindow : ISelfUpdateHost
{
    private string currentVersion = "0.0.0";
    public string AppDirectory => Path.GetFullPath(AppContext.BaseDirectory);
    public string CurrentVersion => currentVersion;
    /// <summary>Connects verified self-update installation to this window. Hosts without a real install folder never call this.</summary>
    public void EnableSelfUpdates(string version) { currentVersion = version; model.SelfUpdateHost = this; }
    public async Task<bool> ConfirmSelfUpdateAsync(string title, string message, string action) =>
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ConfirmSelfUpdateOnUiAsync(title, message, action));
    private Task<bool> ConfirmSelfUpdateOnUiAsync(string title, string message, string action, string windowTitle = "Update — DegenHub")
    {
        Reveal();
        // Same shape as the other consent dialogs: scrolling body, fixed footer, Cancel first and default.
        var dialog = new Window { Title = windowTitle, Width = 560, Height = 300, MinWidth = 420, MinHeight = 240, CanResize = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var cancel = new Button { Content = "Cancel", IsCancel = true, IsDefault = true }; cancel.Click += (_, _) => dialog.Close(false);
        var proceed = new Button { Content = action, Classes = { "primary" } }; proceed.Click += (_, _) => dialog.Close(true);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8, Margin = new(24, 12, 24, 24) };
        buttons.Children.Add(cancel); buttons.Children.Add(proceed);
        var grid = new Grid { RowDefinitions = new("*,Auto") };
        grid.Children.Add(new ScrollViewer { Content = Stack(Text(title, "title"), Text(message, "muted")), Margin = new(24) });
        Grid.SetRow(buttons, 1); grid.Children.Add(buttons); dialog.Content = grid;
        return dialog.ShowDialog<bool>(this);
    }
    private WrapPanel SelfUpdateActions(Button manualDownloads)
    {
        var install = CommandButton("Install update", model.SelfUpdateInstallCommand, true);
        install.Name = "InstallSelfUpdate";
        install.Bind(IsVisibleProperty, new Avalonia.Data.Binding(nameof(model.SelfUpdateInstallAvailable)) { Source = model });
        var rollback = CommandButton("Restore previous version", model.SelfUpdateRollbackCommand);
        rollback.Bind(ContentProperty, new Avalonia.Data.Binding(nameof(model.SelfUpdateRollbackLabel)) { Source = model });
        rollback.Bind(IsVisibleProperty, new Avalonia.Data.Binding(nameof(model.SelfUpdateRollbackAvailable)) { Source = model });
        var row = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8 };
        row.Children.Add(CommandButton("Check DegenHub updates", model.SelfUpdateCheckCommand));
        row.Children.Add(install); row.Children.Add(rollback); row.Children.Add(manualDownloads);
        row.Children.Add(SetAsideButton(StateFile.UpdateCheckpoint, "Reset update checkpoint", nameof(model.CheckpointUnreadable),
            "The checkpoint remembers the newest signed DegenHub release this PC has seen, so an older signed release can't be passed off as an update. " +
            "Resetting it gives up that protection until the next check records a new one. The unreadable file is renamed and kept, not deleted. " +
            "Signatures, expiry dates and the rule that an update must be newer than this version still apply."));
        return row;
    }
    private Control UpdatesPage()
    {
        var hub = Panel(Stack(Text("DegenHub updates", "heading"),
            Text("These updates replace the hub itself. Its Beta and Stable channels are separate from the channels on app cards.", "muted"),
            Text("Installed: " + DisplayVersion),
            LabeledValue("Selected channel: ", nameof(model.SelfUpdateChannel), model),
            LabeledValue("Latest: ", nameof(model.SelfUpdateLatest), model),
            BoundText(nameof(model.SelfUpdateStatus), model, "muted"),
            SelfUpdateActions(OpenOfficialLink("Open DegenHub releases", "https://github.com/remicks/DegenHub/releases")),
            Navigate("DegenHub update settings", "Settings", "UpdatePreferences"),
            Text("In-app updates require a verified publisher-signed manifest and matching download, plus confirmation. DegenHub's downloadable beta installer is not Windows code-signed.", "muted")));
        hub.Name = "HubUpdates";
        var managed = Stack(Text("Installed app updates", "heading"),
            Text("App cards use their own saved channels. Review all updates builds a plan; each installer still requires approval.", "muted"),
            CommandButton("Check managed app updates", model.CheckCommand), CatalogPage(false));
        managed.Name = "ManagedAppUpdates";
        var health = Panel(Stack(Text("Update Health", "heading"),
            Text("Check history shown below is for this session only.", "muted"),
            LabeledValue("Managed-app last successful metadata check: ", nameof(model.ManagedUpdateLastSuccess), model),
            BoundText(nameof(model.ManagedUpdateHealth), model, "muted"),
            BoundText(nameof(model.AutomaticAppCheckStatus), model, "muted"),
            CommandButton("Retry managed app checks", model.CheckCommand),
            LabeledValue("DegenHub last successful check: ", nameof(model.HubUpdateLastSuccess), model),
            LabeledValue("DegenHub last verified manifest: ", nameof(model.HubUpdateLastVerifiedManifest), model),
            BoundText(nameof(model.SelfUpdateStatus), model, "muted"),
            CommandButton("Retry DegenHub check", model.SelfUpdateCheckCommand),
            Text("Manual managed-app retry checks the whole catalog; scheduled checks only look at detected installed apps. Metadata checks do not authenticate a managed installer. Signed manifests and package hashes verify updates separately from Windows publisher signing. The DegenHub beta installer is not Windows code-signed.", "muted")));
        health.Name = "UpdateHealth";
        return Stack(health, Navigate("Go to DegenHub updates", "Updates", "HubUpdates"), managed, hub);
    }
    public void RestartIntoInstalled(string previousVersion)
    {
        var info = new ProcessStartInfo(Path.Combine(AppDirectory, SelfUpdateInstaller.ExecutableName)) { UseShellExecute = false, WorkingDirectory = AppDirectory };
        info.ArgumentList.Add(SelfUpdateRestart.AfterUpdate); info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        info.ArgumentList.Add(SelfUpdateRestart.PreviousVersion); info.ArgumentList.Add(previousVersion);
        using var started = Process.Start(info) ?? throw new InvalidOperationException("Windows did not start the updated app.");
        updateRestart = true;
        RequestExit();
    }
}
