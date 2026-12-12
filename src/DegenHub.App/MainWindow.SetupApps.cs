using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using DegenHub.Core;
namespace DegenHub.App;

public sealed partial class MainWindow
{
    private IReadOnlyList<string> setupAppSelection = [];
    private bool setupReviewOpen;
    public async Task ShowSetupAppsAsync(IReadOnlyList<string> ids)
    {
        var selected = SetupAppRequest.ParseArguments(["--setup-apps", string.Join(",", ids)]);
        setupAppSelection = setupAppSelection.Concat(selected).Distinct(StringComparer.Ordinal).ToArray();
        if (model.OperationBusy || setupReviewOpen)
        {
            model.Status = "Setup choices were kept for later review in Downloads. Finish the current operation or setup review first.";
            if (!setupReviewOpen) { model.Page = "Downloads"; ShowPage(); }
            return;
        }
        setupReviewOpen = true;
        try { await ShowSetupAppsCoreAsync(selected); }
        finally { setupReviewOpen = false; }
    }
    private async Task ShowSetupAppsCoreAsync(IReadOnlyList<string> ids)
    {
        if (model.OperationBusy) { model.Status = "Finish the active operation before reviewing setup choices."; return; }
        var selected = SetupAppRequest.ParseArguments(["--setup-apps", string.Join(",", ids)]);
        using var checks = new CancellationTokenSource();
        var dialog = new Window { Title = "Choose your apps — DegenHub", Width = 720, Height = 620, MinWidth = 480, MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = Stack(Text("Your software, together", "title"), Text("Review the apps selected during DegenHub setup. Installed apps will be left in place. Choose a release channel for each new app; Beta includes stable releases too.", "muted"));
        var rows = new List<(string Id, CheckBox Selected, ComboBox Channel, TextBlock Status)>();
        var available = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var app in model.Applications.Where(a => selected.Contains(a.Definition.Id)))
        {
            var check = new CheckBox { Content = Text(app.Name, "heading"), IsChecked = true };
            var title = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 12 };
            title.Children.Add(BrandImage(app.Definition.IconFile, 40)); Grid.SetColumn(check, 1); title.Children.Add(check);
            var channel = new ComboBox { ItemsSource = Enum.GetValues<ReleaseChannel>(), SelectedItem = app.Channel, HorizontalAlignment = HorizontalAlignment.Stretch };
            Avalonia.Automation.AutomationProperties.SetName(channel, app.Name + " setup release channel");
            var status = Text("Checking release availability...", "muted");
            body.Children.Add(Panel(Stack(title, Text(app.Description, "muted"), Text("Release channel", "muted"), channel, status)));
            rows.Add((app.Definition.Id, check, channel, status));
        }
        body.Children.Add(Text("The hub installs first. Each selected app then uses its own verified download and native setup, with your individual confirmation. No app is silently installed.", "muted"));
        var cancel = new Button { Content = "Cancel", IsDefault = true, IsCancel = true }; cancel.Click += (_, _) => dialog.Close(false);
        var proceed = new Button { Content = "Review selected apps", Classes = { "primary" }, Margin = new(8, 0, 0, 0) };
        void RefreshProceed() => proceed.IsEnabled = rows.Any(r => r.Selected.IsChecked == true) &&
            rows.Where(r => r.Selected.IsChecked == true).All(r => r.Channel.SelectedItem is ReleaseChannel channel && Enum.IsDefined(channel) && available.GetValueOrDefault(r.Id));
        int revision = 0;
        CancellationTokenSource? activeCheck = null;
        async Task RefreshAvailabilityAsync()
        {
            if (checks.IsCancellationRequested) return;
            int request = ++revision;
            activeCheck?.Cancel();
            using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(checks.Token);
            activeCheck = requestCancellation;
            available.Clear(); RefreshProceed();
            var choices = rows.Where(r => r.Selected.IsChecked == true && r.Channel.SelectedItem is ReleaseChannel)
                .Select(r => new SetupAppChoice(r.Id, (ReleaseChannel)r.Channel.SelectedItem!)).ToArray();
            if (choices.Length == 0) { activeCheck = null; return; }
            foreach (var row in rows.Where(r => r.Selected.IsChecked == true)) row.Status.Text = "Checking release availability...";
            try
            {
                var results = await model.CheckSetupAvailabilityAsync(choices, requestCancellation.Token);
                if (request != revision || checks.IsCancellationRequested) return;
                foreach (var result in results)
                { available[result.AppId] = result.Available; rows.Single(r => r.Id == result.AppId).Status.Text = result.Message; }
                RefreshProceed();
            }
            catch (OperationCanceledException) when (requestCancellation.IsCancellationRequested) { }
            finally { if (ReferenceEquals(activeCheck, requestCancellation)) activeCheck = null; }
        }
        proceed.Click += (_, _) => { RefreshProceed(); if (proceed.IsEnabled) dialog.Close(true); };
        foreach (var row in rows)
        {
            row.Selected.IsCheckedChanged += (_, _) => UiErrors.Fire(() => RefreshAvailabilityAsync());
            row.Channel.SelectionChanged += (_, _) => UiErrors.Fire(() => RefreshAvailabilityAsync());
        }
        RefreshProceed();
        var retry = new Button { Content = "Retry availability check", Margin = new(8, 0, 0, 0) };
        retry.Click += (_, _) => UiErrors.Fire(() => RefreshAvailabilityAsync());
        dialog.Opened += (_, _) => UiErrors.Fire(() => RefreshAvailabilityAsync());
        dialog.Closed += (_, _) => checks.Cancel();
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8, Margin = new(24) }; buttons.Children.Add(cancel); buttons.Children.Add(proceed); buttons.Children.Add(retry);
        var layout = new Grid { RowDefinitions = new("*,Auto") }; layout.Children.Add(new ScrollViewer { Content = body, Margin = new(24) });
        Grid.SetRow(buttons, 1); layout.Children.Add(buttons); dialog.Content = layout;
        if (await dialog.ShowDialog<bool>(this))
        {
            model.Page = "Downloads";
            await model.ReviewSetupAppsAsync(rows.Where(r => r.Selected.IsChecked == true).Select(r => new SetupAppChoice(r.Id, (ReleaseChannel)r.Channel.SelectedItem!)).ToArray());
        }
    }
}
