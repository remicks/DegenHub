using Avalonia.Controls;
using DegenHub.Windows;

namespace DegenHub.App;

public sealed partial class MainWindow
{
    private Control StartupPanel(IWindowsStartup startup)
    {
        var enabled = new CheckBox { Content = "Start DegenHub with Windows", Name = "StartWithWindows" };
        var apply = new Button { Content = "Apply startup options", Name = "ApplyStartupOptions" };
        var feedback = Announced(Text("", "muted"));
        bool storedEnabled = false, available = false;
        void Refresh()
        {
            apply.IsEnabled = available && (enabled.IsChecked == true) != storedEnabled;
        }
        void Read()
        {
            try
            {
                storedEnabled = startup.Read();
                available = true;
                enabled.IsChecked = storedEnabled;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
            { available = false; feedback.Text = "Startup options could not be read. " + ex.Message; }
            enabled.IsEnabled = available; Refresh();
        }
        enabled.IsCheckedChanged += (_, _) => Refresh();
        apply.Click += (_, _) =>
        {
            try
            {
                var start = enabled.IsChecked == true;
                startup.Save(start);
                feedback.Text = start ? "DegenHub is registered to start at sign-in for this account." : "Windows sign-in startup is off.";
                Read();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
            { feedback.Text = "Could not apply startup options. " + ex.Message; }
        };
        Read();
        return Panel(Stack(Text("Windows startup", "heading"), enabled, apply, feedback,
            Text("Off by default. Apply changes for this Windows account only. Start in tray is a separate option above. Add --tray to your own shortcut to start in the tray on demand.", "muted")));
    }
}
