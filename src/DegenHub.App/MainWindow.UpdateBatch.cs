using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using DegenHub.Core;
namespace DegenHub.App;

public sealed partial class MainWindow
{
    public async Task<bool> ConfirmUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps) =>
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ConfirmUpdateBatchOnUiAsync(steps));
    private Task<bool> ConfirmUpdateBatchOnUiAsync(IReadOnlyList<UpdateBatchStep> steps)
    {
        bool install = steps.Any(s => s.Plan.Action == AppAction.Install);
        var dialog = new Window { Title = install ? "Review app setup — DegenHub" : "Review update plan — DegenHub", Width = 720, Height = 620, MinWidth = 480, MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = true };
        var body = Stack(Text(install ? "Review selected app setup" : "Review updates", "title"), Text("Apps are set up one at a time. Each installer still requires its own trust confirmation. Cancelling, an unconfirmed outcome or a required restart stops the remaining plan. Completed changes are not rolled back together.", "muted"));
        foreach (var step in steps)
        {
            var plan = step.Plan;
            body.Children.Add(Panel(Stack(Text(plan.App.Name, "heading"),
                Text($"{plan.Installation?.Version ?? "Not installed"} to {plan.Release?.Version} - {step.Channel} channel", "gold"),
                Text($"Repository: {plan.App.Repository}\nInstaller: {plan.Release?.Installer?.Name}\nSize: {plan.Release?.Installer?.Size / 1048576d:N1} MB", "muted"))));
        }
        body.Children.Add(Text("Each installer must match its publisher's signed checksum list before it runs. Releases made before an app signed its releases are checked only by GitHub's checksum. Review only releases you trust.", "muted"));
        var acknowledge = new CheckBox { Content = Text("I reviewed this plan. Ask me before starting each app's setup.") };
        var cancel = new Button { Content = "Cancel", IsCancel = true, IsDefault = true }; cancel.Click += (_, _) => dialog.Close(false);
        var proceed = new Button { Content = "Continue one app at a time", Classes = { "primary" } };
        proceed.Bind(IsEnabledProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = acknowledge }); proceed.Click += (_, _) => dialog.Close(true);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal }; buttons.Children.Add(cancel); proceed.Margin = new(8, 0, 0, 0); buttons.Children.Add(proceed);
        var controls = Stack(acknowledge, buttons); controls.Margin = new(24, 12, 24, 24);
        var grid = new Grid { RowDefinitions = new("*,Auto") }; grid.Children.Add(new ScrollViewer { Content = body, Margin = new(24) });
        Grid.SetRow(controls, 1); grid.Children.Add(controls); dialog.Content = grid;
        return dialog.ShowDialog<bool>(this);
    }
}
