using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Layout;
using DegenHub.App.ViewModels;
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
    private Task<bool> ConfirmSelfUpdateOnUiAsync(string title, string message, string action)
    {
        Reveal();
        var dialog = new Window { Title = "DegenHub update", Width = 520, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var cancel = new Button { Content = "Cancel", IsCancel = true }; cancel.Click += (_, _) => dialog.Close(false);
        var proceed = new Button { Content = action, IsDefault = true, Classes = { "primary" }, Margin = new(8, 0, 0, 0) }; proceed.Click += (_, _) => dialog.Close(true);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel); buttons.Children.Add(proceed);
        var body = Stack(Text(title, "title"), Text(message, "muted"), buttons); body.Margin = new(24);
        dialog.Content = body;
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
        row.Children.Add(CommandButton("Check DegenHub updates", model.SelfUpdateCheckCommand, true));
        row.Children.Add(install); row.Children.Add(rollback); row.Children.Add(manualDownloads);
        return row;
    }
    public void RestartIntoInstalled(string previousVersion)
    {
        var info = new ProcessStartInfo(Path.Combine(AppDirectory, SelfUpdateInstaller.ExecutableName)) { UseShellExecute = false, WorkingDirectory = AppDirectory };
        info.ArgumentList.Add(SelfUpdateRestart.AfterUpdate); info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        info.ArgumentList.Add(SelfUpdateRestart.PreviousVersion); info.ArgumentList.Add(previousVersion);
        using var started = Process.Start(info) ?? throw new InvalidOperationException("Windows did not start the updated app.");
        RequestExit();
    }
}
