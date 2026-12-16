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
    public async Task<bool> ConfirmQuietUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps, IReadOnlyList<UpdateBatchOutcome> skipped) =>
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ConfirmUpdateBatchOnUiAsync(steps, skipped));
    private Task<bool> ConfirmUpdateBatchOnUiAsync(IReadOnlyList<UpdateBatchStep> steps, IReadOnlyList<UpdateBatchOutcome>? skipped = null)
    {
        bool quiet = skipped is not null;
        bool install = steps.Any(s => s.Plan.Action == AppAction.Install);
        var dialog = new Window { Title = quiet ? "Review quiet updates - DegenHub" : install ? "Review app setup — DegenHub" : "Review update plan — DegenHub", Width = 720, Height = 620, MinWidth = 480, MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = true };
        var body = Stack(Text(quiet ? "Review quiet updates" : install ? "Review selected app setup" : "Review updates", "title"), Text(quiet ? "Only the exact updates below will be attempted. No installer windows, fresh installs or automatic relaunches. Windows still asks for administrator permission when required. Busy or unsupported apps are skipped, and restart needs or unconfirmed results stop the plan." : "Apps are set up one at a time. Each installer still requires its own trust confirmation. Cancelling, an unconfirmed outcome or a required restart stops the remaining plan. Completed changes are not rolled back together.", "muted"));
        foreach (var step in steps)
        {
            var plan = step.Plan;
            body.Children.Add(Panel(Stack(Text(plan.App.Name, "heading"),
                Text($"{plan.Installation?.Version ?? "Not installed"} to {plan.Release?.Version} - {step.Channel} channel", "gold"),
                Text($"Repository: {plan.App.Repository}\nInstaller: {plan.Release?.Installer?.Name}\nSize: {plan.Release?.Installer?.Size / 1048576d:N1} MB" +
                    (quiet ? $"\nCurrent executable: {plan.Installation?.Path}\nSHA-256: {plan.Release?.Installer?.Sha256}" : ""), "muted"))));
        }
        if (skipped is { Count: > 0 })
        {
            body.Children.Add(Text("Not included in quiet mode", "heading"));
            foreach (var outcome in skipped) body.Children.Add(Text(outcome.Details, "muted"));
        }
        body.Children.Add(Text("Every installer in this plan must match its publisher's signed checksum list before it runs. Review only releases you trust.", "muted"));
        var acknowledge = new CheckBox { Content = Text(quiet ? "I approve these exact quiet updates without separate DegenHub prompts." : "I reviewed this plan. Ask me before starting each app's setup.") };
        var cancel = new Button { Content = "Cancel", IsCancel = true, IsDefault = true }; cancel.Click += (_, _) => dialog.Close(false);
        var proceed = new Button { Content = quiet ? "Start reviewed quiet updates" : "Continue one app at a time", Classes = { "primary" } };
        proceed.Bind(IsEnabledProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = acknowledge }); proceed.Click += (_, _) => dialog.Close(true);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal }; buttons.Children.Add(cancel); proceed.Margin = new(8, 0, 0, 0); buttons.Children.Add(proceed);
        var controls = Stack(acknowledge, buttons); controls.Margin = new(24, 12, 24, 24);
        var grid = new Grid { RowDefinitions = new("*,Auto") }; grid.Children.Add(new ScrollViewer { Content = body, Margin = new(24) });
        Grid.SetRow(controls, 1); grid.Children.Add(controls); dialog.Content = grid;
        return dialog.ShowDialog<bool>(this);
    }
}
