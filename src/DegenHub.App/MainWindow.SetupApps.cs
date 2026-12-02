using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using DegenHub.Core;
namespace DegenHub.App;

public sealed partial class MainWindow
{
    private IReadOnlyList<string> setupAppSelection = [];
    public async Task ShowSetupAppsAsync(IReadOnlyList<string> ids)
    {
        if (model.OperationBusy) { model.Status = "Finish the active operation before reviewing setup choices."; return; }
        var selected = SetupAppRequest.ParseArguments(["--setup-apps", string.Join(",", ids)]);
        setupAppSelection = selected;
        var dialog = new Window { Title = "Choose your apps - DegenHub", Width = 720, Height = 620, MinWidth = 480, MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = Stack(Text("Your software, together", "title"), Text("Review the apps selected during DegenHub setup. Installed apps will be left in place. Choose a release channel for each new app; Beta includes stable releases too.", "muted"));
        var rows = new List<(string Id, CheckBox Selected, ComboBox Channel)>();
        foreach (var app in model.Applications.Where(a => selected.Contains(a.Definition.Id)))
        {
            var check = new CheckBox { Content = Text(app.Name, "heading"), IsChecked = true };
            var title = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 12 };
            title.Children.Add(BrandImage(app.Definition.IconFile, 40)); Grid.SetColumn(check, 1); title.Children.Add(check);
            var channel = new ComboBox { ItemsSource = Enum.GetValues<ReleaseChannel>(), SelectedItem = app.Channel, HorizontalAlignment = HorizontalAlignment.Stretch };
            Avalonia.Automation.AutomationProperties.SetName(channel, app.Name + " setup release channel");
            body.Children.Add(Panel(Stack(title, Text(app.Description, "muted"), Text("Release channel (RMPCS/LootDrop testing builds may need Beta)", "muted"), channel)));
            rows.Add((app.Definition.Id, check, channel));
        }
        body.Children.Add(Text("The hub installs first. Each selected app then uses its own verified download and native setup, with your individual confirmation. No app is silently installed.", "muted"));
        var cancel = new Button { Content = "Cancel", IsDefault = true, IsCancel = true }; cancel.Click += (_, _) => dialog.Close(false);
        var proceed = new Button { Content = "Review selected apps", Classes = { "primary" }, Margin = new(8, 0, 0, 0) };
        void RefreshProceed() => proceed.IsEnabled = rows.Any(r => r.Selected.IsChecked == true) &&
            rows.Where(r => r.Selected.IsChecked == true).All(r => r.Channel.SelectedItem is ReleaseChannel channel && Enum.IsDefined(channel));
        proceed.Click += (_, _) => { RefreshProceed(); if (proceed.IsEnabled) dialog.Close(true); };
        foreach (var row in rows)
        {
            row.Selected.IsCheckedChanged += (_, _) => RefreshProceed();
            row.Channel.SelectionChanged += (_, _) => RefreshProceed();
        }
        RefreshProceed();
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new(24) }; buttons.Children.Add(cancel); buttons.Children.Add(proceed);
        var layout = new Grid { RowDefinitions = new("*,Auto") }; layout.Children.Add(new ScrollViewer { Content = body, Margin = new(24) });
        Grid.SetRow(buttons, 1); layout.Children.Add(buttons); dialog.Content = layout;
        if (await dialog.ShowDialog<bool>(this))
        {
            model.Page = "Downloads";
            await model.ReviewSetupAppsAsync(rows.Where(r => r.Selected.IsChecked == true).Select(r => new SetupAppChoice(r.Id, (ReleaseChannel)r.Channel.SelectedItem!)).ToArray());
        }
    }
}
