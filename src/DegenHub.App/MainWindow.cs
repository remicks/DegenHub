using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using DegenHub.App.ViewModels;
using DegenHub.Core;

namespace DegenHub.App;

public sealed class MainWindow : Window
{
    private static string DisplayVersion => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(MainWindow).Assembly)?.InformationalVersion.Split('+')[0] ?? "Development";
    private readonly MainViewModel model;
    private readonly Grid layout = new();
    private readonly Border rail = new() { Classes = { "rail" } };
    private readonly ContentControl pageContent = new();
    private readonly TextBlock heading = Text("Home", "title");
    private readonly TextBlock subheading = Text("", "muted");
    private readonly Border saveFooter = new() { Classes = { "panel" }, Margin = new(0, 12, 0, 0) };
    private readonly CancellationTokenSource lifetime = new();
    public MainWindow(MainViewModel model)
    {
        this.model = model; DataContext = model;
        Title = "DegenHub"; Width = 1240; Height = 860; MinWidth = 800; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        layout.ColumnDefinitions = new("230,*"); Content = layout;
        BuildRail();
        var main = new Grid { RowDefinitions = new("Auto,*,Auto,Auto"), Margin = new(28, 24) };
        var header = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new(0, 0, 0, 20) };
        var titles = new StackPanel { Spacing = 6 }; titles.Children.Add(heading); titles.Children.Add(subheading);
        header.Children.Add(titles);
        var headerActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        headerActions.Children.Add(CommandButton("Refresh inventory", model.ScanCommand));
        headerActions.Children.Add(CommandButton("Check for updates", model.CheckCommand, primary: true));
        headerActions.Children.Add(CommandButton("Cancel", model.CancelCommand));
        Grid.SetColumn(headerActions, 1); header.Children.Add(headerActions);
        main.Children.Add(header);
        var scroll = new ScrollViewer { Content = pageContent, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1); main.Children.Add(scroll);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        footer.Children.Add(CommandButton("Save settings", model.SaveCommand, true));
        footer.Children.Add(CommandButton("Discard preview", model.DiscardCommand));
        var dirty = BoundText(nameof(model.DirtyText), model); dirty.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(dirty);
        var saveBox = new StackPanel { Spacing = 8 }; saveBox.Children.Add(footer);
        saveBox.Children.Add(BoundText(nameof(model.SaveStatus), model, "muted")); saveFooter.Child = saveBox;
        Grid.SetRow(saveFooter, 2); main.Children.Add(saveFooter);
        var status = BoundText(nameof(model.Status), model, "muted"); status.Margin = new(0, 12, 0, 0);
        status.FontSize = 12; Grid.SetRow(status, 3); main.Children.Add(status);
        layout.Children.Add(rail); layout.Children.Add(main); Grid.SetColumn(main, 1);
        model.PropertyChanged += ModelChanged; model.AppearanceChanged += ApplyAppearance;
        Closed += (_, _) => { lifetime.Cancel(); model.CheckCommand.Cancel(); model.ScanCommand.Cancel(); model.SaveCommand.Cancel(); model.SelfUpdateCheckCommand.Cancel(); model.SelfUpdateDownloadCommand.Cancel();
            model.PropertyChanged -= ModelChanged; model.AppearanceChanged -= ApplyAppearance; lifetime.Dispose(); };
        Opened += async (_, _) =>
        {
            var screen = Screens.ScreenFromWindow(this);
            if (screen is not null)
            {
                var width = screen.WorkingArea.Width / screen.Scaling - 32;
                var height = screen.WorkingArea.Height / screen.Scaling - 32;
                MinWidth = Math.Min(MinWidth, width); MinHeight = Math.Min(MinHeight, height);
                Width = Math.Min(Width, width); Height = Math.Min(Height, height);
            }
            try { await model.InitializeAsync(lifetime.Token); }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { model.Status = "Startup preferences or inventory could not be read. Defaults remain available."; }
        };
        ApplyAppearance(); ShowPage();
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(model.Page)) { BuildRail(); ShowPage(); }
    }
    private void BuildRail()
    {
        var dock = new DockPanel { LastChildFill = true };
        var brand = new StackPanel { Spacing = 8, Margin = new(6, 12, 0, 26) };
        brand.Children.Add(Text(model.CompactNavigation ? "DH" : "DegenHub", "title"));
        if (!model.CompactNavigation)
        {
            brand.Children.Add(Text("Bad Decisions.\nGreat Software.", "gold"));
            var attribution = Text("A Degenerates Inc. Project", "muted"); attribution.FontSize = 11; brand.Children.Add(attribution);
        }
        DockPanel.SetDock(brand, Dock.Top); dock.Children.Add(brand);
        var bottom = new StackPanel { Spacing = 8 };
        var collapse = new Button { Content = model.CompactNavigation ? "›" : "Collapse navigation", HorizontalAlignment = HorizontalAlignment.Stretch };
        ToolTip.SetTip(collapse, "Toggle compact navigation"); collapse.Click += (_, _) => model.CompactNavigation = !model.CompactNavigation;
        bottom.Children.Add(collapse);
        var quit = new Button { Content = model.CompactNavigation ? "×" : "Quit DegenHub", HorizontalAlignment = HorizontalAlignment.Stretch };
        ToolTip.SetTip(quit, "Quit DegenHub"); quit.Click += (_, _) => Close(); bottom.Children.Add(quit);
        if (!model.CompactNavigation) bottom.Children.Add(Text(DisplayVersion + " · Development", "muted"));
        DockPanel.SetDock(bottom, Dock.Bottom); dock.Children.Add(bottom);
        var navigation = new StackPanel { Spacing = 2 };
        var symbols = new[] { "H", "A", "I", "U", "D", "S", "T", "?", "DI" };
        for (int i = 0; i < MainViewModel.Pages.Length; i++)
        {
            var page = MainViewModel.Pages[i];
            var button = new Button { Content = model.CompactNavigation ? symbols[i] : page, Classes = { "nav" } };
            if (page == model.Page) button.Classes.Add("selected");
            ToolTip.SetTip(button, page); Avalonia.Automation.AutomationProperties.SetName(button, page);
            button.Click += (_, _) => model.Page = page;
            navigation.Children.Add(button);
        }
        dock.Children.Add(new ScrollViewer { Content = navigation }); rail.Child = dock;
    }
    private void ShowPage()
    {
        heading.Text = model.Page;
        subheading.Text = model.Page switch {
            "Home" => "Your Degenerates Inc. software, in one place.",
            "All Applications" => "Browse the family. Choose a channel for each application.",
            "Installed" => "Known Windows registrations. Detected files remain unverified.",
            "Updates" => "Available version changes in your selected channels.",
            "Downloads" => "Verified package downloads will appear here.",
            "Settings" => "Preferences stay on this PC. Save changes using the fixed bar below.",
            "Themes" => "Preview your appearance, then save it.",
            "Help" => "Get started with this foundation build.",
            _ => "Bad Decisions. Great Software."
        };
        saveFooter.IsVisible = model.Page is "Settings" or "Themes";
        pageContent.Content = model.Page switch {
            "Home" => CatalogPage(true),
            "All Applications" or "Installed" or "Updates" => CatalogPage(false),
            "Downloads" => DownloadsPage(),
            "Settings" => SettingsPage(),
            "Themes" => ThemesPage(),
            "Help" => HelpPage(),
            _ => AboutPage()
        };
    }
    private Control CatalogPage(bool home)
    {
        var stack = new StackPanel { Spacing = 18 };
        if (home)
        {
            var stats = new UniformGrid { Columns = 3 };
            stats.Children.Add(Stat("Detected apps", nameof(model.InstalledCount)));
            stats.Children.Add(Stat("Available updates", nameof(model.UpdateCount)));
            stats.Children.Add(Panel(Stack(Text("0", "title"), Text("Active downloads", "muted"))));
            stack.Children.Add(stats);
            var featured = new Grid { ColumnDefinitions = new("*,Auto") };
            featured.Children.Add(Stack(Text("Welcome to your software hub", "heading"),
                Text("Explore your apps and check their latest releases. Installation will unlock once publisher authentication is configured.", "muted")));
            var update = DisabledButton("Update all", ExecutionPolicy.BlockReason);
            Grid.SetColumn(update, 1); featured.Children.Add(update); stack.Children.Add(Panel(featured));
        }
        var toolbar = new Grid { ColumnDefinitions = new("*,160,160"), ColumnSpacing = 10 };
        var search = new TextBox { PlaceholderText = "Search applications", Name = "ApplicationSearch" };
        search.Bind(TextBox.TextProperty, new Binding(nameof(model.Search)) { Source = model, Mode = BindingMode.TwoWay });
        toolbar.Children.Add(search);
        var filter = Choice(["All", "Detected", "Not detected", "Updates"], nameof(model.Filter), model);
        Grid.SetColumn(filter, 1); toolbar.Children.Add(filter);
        var sort = Choice(["Name", "Detected first", "Updates first"], nameof(model.Sort), model);
        Grid.SetColumn(sort, 2); toolbar.Children.Add(sort); stack.Children.Add(toolbar);
        var counts = new Grid { ColumnDefinitions = new("*,Auto") };
        counts.Children.Add(BoundText(nameof(model.ResultsText), model, "muted"));
        var selected = BoundText(nameof(model.SelectedText), model, "muted"); Grid.SetColumn(selected, 1); counts.Children.Add(selected);
        stack.Children.Add(counts);
        var apps = new ItemsControl { ItemsSource = model.VisibleApplications,
            ItemTemplate = new FuncDataTemplate<AppCardViewModel>((app, _) => app is null ? new Border() : AppCard(app)) };
        stack.Children.Add(apps);
        var empty = Panel(Stack(Text("Nothing to show here yet", "heading"),
            Text("Try another filter, refresh inventory, or check releases. Stable-only channels never include beta releases.", "muted")));
        empty.Bind(IsVisibleProperty, new Binding(nameof(model.EmptyResults)) { Source = model }); stack.Children.Add(empty);
        var batch = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        batch.Children.Add(DisabledButton("Install selected", ExecutionPolicy.BlockReason));
        batch.Children.Add(DisabledButton("Update selected", ExecutionPolicy.BlockReason)); stack.Children.Add(batch);
        return stack;
    }
    private Control AppCard(AppCardViewModel app)
    {
        var card = new Grid { ColumnDefinitions = new("64,*,Auto"), ColumnSpacing = 18, Margin = new(0) };
        try
        {
            using var source = AssetLoader.Open(new Uri(app.IconUri));
            var icon = new Image { Source = new Bitmap(source), Width = 52, Height = 52, VerticalAlignment = VerticalAlignment.Top };
            card.Children.Add(icon);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException) { card.Children.Add(Text("DH", "gold")); }
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(Text(app.Name, "heading")); body.Children.Add(Text(app.Description, "muted"));
        var versions = new WrapPanel { Orientation = Orientation.Horizontal };
        versions.Children.Add(LabeledValue("Installed: ", nameof(app.InstalledText), app));
        versions.Children.Add(LabeledValue("Latest: ", nameof(app.LatestText), app)); body.Children.Add(versions);
        body.Children.Add(BoundText(nameof(app.StatusText), app, "gold"));
        body.Children.Add(BoundText(nameof(app.ReleaseStatus), app, "muted"));
        body.Children.Add(BoundText(nameof(app.SizeText), app, "muted"));
        Grid.SetColumn(body, 1); card.Children.Add(body);
        var actions = new StackPanel { Width = 180, Spacing = 8 };
        var select = new CheckBox { Content = "Select application" };
        select.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(app.Selected)) { Source = app, Mode = BindingMode.TwoWay });
        actions.Children.Add(select);
        var channel = new ComboBox { ItemsSource = Enum.GetValues<ReleaseChannel>(), HorizontalAlignment = HorizontalAlignment.Stretch };
        channel.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(app.Channel)) { Source = app, Mode = BindingMode.TwoWay });
        ToolTip.SetTip(channel, "Beta includes stable and prerelease versions. Changing channel requires a new check.");
        Avalonia.Automation.AutomationProperties.SetName(channel, app.Name + " release channel"); actions.Children.Add(channel);
        var action = DisabledButton("", ExecutionPolicy.BlockReason + " Local launch is also disabled until executable identity is verified.");
        action.Bind(ContentControl.ContentProperty, new Binding(nameof(app.ActionText)) { Source = app }); actions.Children.Add(action);
        var details = new Button { Content = "Details & release notes" };
        details.Click += async (_, _) => await ShowDetailsAsync(app); actions.Children.Add(details);
        var repository = new Button { Content = "GitHub repository" };
        repository.Click += (_, _) => OpenRepository(app); actions.Children.Add(repository);
        Grid.SetColumn(actions, 2); card.Children.Add(actions);
        var panel = Panel(card); panel.Margin = new(0, 0, 0, 14); return panel;
    }
    private async Task ShowDetailsAsync(AppCardViewModel app)
    {
        var details = Stack(Text(app.Name, "title"), Text(app.ChannelText + " channel", "gold"),
            Text(app.DetectionDetails, "muted"), Text("Release notes", "heading"),
            Text(app.Release?.Notes is { Length: > 0 } notes ? notes : "Check releases to load notes.", "muted"),
            Text(ExecutionPolicy.BlockReason, "muted"));
        var dialog = new Window { Title = app.Name + " · DegenHub", Width = 680, Height = 600,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = details, Margin = new(24) } };
        await dialog.ShowDialog(this);
    }
    private void OpenRepository(AppCardViewModel app)
    {
        try
        {
            if (!BuiltInCatalog.Applications.Contains(app.Definition)) return;
            Process.Start(new ProcessStartInfo(app.Definition.RepositoryUri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { model.Status = "Could not open the official repository in your browser."; }
    }
    private static Control DownloadsPage() => Panel(Stack(Text("Your queue is clear", "heading"),
        Text("No package downloads are enabled in this foundation build.", "muted"),
        Text("The next stage adds compact download rows, progress, speed, remaining time, cancellation and safe resume after authenticated package verification is ready.", "muted")));
    private Control SettingsPage()
    {
        var stack = new StackPanel { Spacing = 18 };
        var selfChannel = new ComboBox { ItemsSource = Enum.GetValues<ReleaseChannel>(), HorizontalAlignment = HorizontalAlignment.Stretch };
        selfChannel.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(model.SelfUpdateChannel)) { Source = model, Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(selfChannel, "DegenHub update channel");
        var manualDownloads = new Button { Content = "Open manual beta downloads" };
        manualDownloads.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("https://github.com/remicks/DegenHub/releases") { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { model.Status = "Could not open the beta downloads page."; }
        };
        stack.Children.Add(Panel(Stack(Text("DegenHub updates", "heading"),
            LabeledValue("Latest: ", nameof(model.SelfUpdateLatest), model),
            Text("Release channel", "muted"), selfChannel,
            BoundCheck("Check for DegenHub updates at launch and every six hours while open", nameof(model.AutomaticSelfUpdateChecks)),
            CommandButton("Check DegenHub updates", model.SelfUpdateCheckCommand, true),
            CommandButton("Download verified update", model.SelfUpdateDownloadCommand),
            manualDownloads,
            BoundText(nameof(model.SelfUpdateStatus), model, "muted"),
            Text("Automatic checks are off by default. Saving enables checks only. Downloaded packages are staged; installation remains disabled.", "muted"))));
        stack.Children.Add(Panel(Stack(Text("Window & navigation", "heading"),
            LabelChoice("Sidebar placement", ["Left", "Right"], nameof(model.SidebarSide)),
            BoundCheck("Compact navigation", nameof(model.CompactNavigation)),
            Text("Appearance previews immediately. Save settings keeps your choices.", "muted"))));
        stack.Children.Add(Panel(Stack(Text("Update preferences", "heading"),
            Text("Checks run manually using the official GitHub API. DegenHub stores no GitHub credentials. Choose Stable or Beta separately on each application card.", "muted"),
            LabeledValue("Last check this session: ", nameof(model.LastChecked), model),
            Text("Automatic checking for managed apps, unattended installation, tray operation and startup registration will be added in later stages.", "muted"))));
        stack.Children.Add(Panel(Stack(Text("Security", "heading"), Text(ExecutionPolicy.BlockReason, "muted"),
            Text("Inventory reads known registrations without changing Windows. Detected executables are not publisher-verified; launch, repair and uninstall remain unavailable.", "muted"))));
        return stack;
    }
    private Control ThemesPage() => Stack(
        Panel(Stack(Text("Appearance", "heading"),
            LabelChoice("Theme", Preferences.Themes, nameof(model.Theme)),
            Text("Accent color · #RRGGBB", "muted"), AccentEditor(),
            Text("Controls keep readable text on custom accents. Invalid values use the default preview and cannot be saved.", "muted"))),
        Panel(Stack(Text("Family styling", "heading"),
            Text("Near-black surfaces, metallic gold accents, official application icons and clear typography.", "muted"),
            Text("The DH lettermark is temporary. Final DegenHub artwork will incorporate the verified official Degenerates Inc. crown.", "muted"))));
    private Control AccentEditor()
    {
        var box = new TextBox { MaxLength = 7, Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        box.Bind(TextBox.TextProperty, new Binding(nameof(model.Accent)) { Source = model, Mode = BindingMode.TwoWay }); return box;
    }
    private static Control HelpPage() => Stack(
        Panel(Stack(Text("Getting started", "heading"), Text("1. Refresh inventory to read supported standalone installation registrations.\n2. Browse apps and choose a release channel.\n3. Check for updates to retrieve official release information.\n4. Save your preferences from Settings or Themes.", "muted"))),
        Panel(Stack(Text("What this build can do", "heading"), Text("Browse, search, filter and select applications; detect known registered installs; inspect release metadata and notes; preview and save appearance.", "muted"),
            Text("Remote signed catalogs, installation, portable-copy adoption, repairs, self-updates, tray mode and automation are planned. No system changes occur from inventory or release checks.", "muted"))));
    private static Control AboutPage() => Panel(Stack(Text("DegenHub", "title"), Text("Bad Decisions. Great Software.", "gold"),
        Text("A Degenerates Inc. Project.", "heading"), Text("Version " + DisplayVersion + " · Development preview", "muted"),
        Text("An optional home for Rusty's PC Toolkit, LootDrop, RustyLlama and future applications. Every application retains its own repository, release cycle and independent operation.", "muted"),
        Text("No telemetry. No embedded credentials. No package execution in this build.", "muted")));
    private Control LabelChoice(string label, string[] values, string property) => Stack(Text(label, "muted"), Choice(values, property, model));
    private Control BoundCheck(string label, string property)
    {
        var check = new CheckBox { Content = label };
        check.Bind(ToggleButton.IsCheckedProperty, new Binding(property) { Source = model, Mode = BindingMode.TwoWay }); return check;
    }
    private static ComboBox Choice(string[] values, string property, object source)
    {
        var box = new ComboBox { ItemsSource = values, HorizontalAlignment = HorizontalAlignment.Stretch };
        box.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(property) { Source = source, Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(box, property); return box;
    }
    private Control Stat(string label, string property) => Panel(Stack(BoundText(property, model, "title"), Text(label, "muted")));
    private static Control LabeledValue(string label, string property, object source)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new(0, 0, 18, 0) };
        row.Children.Add(Text(label, "muted")); row.Children.Add(BoundText(property, source)); return row;
    }
    private static StackPanel Stack(params Control[] controls)
    {
        var stack = new StackPanel { Spacing = 12 };
        foreach (var control in controls) stack.Children.Add(control); return stack;
    }
    private static Border Panel(Control child) => new() { Child = child, Classes = { "panel" } };
    private static TextBlock Text(string text, string? style = null)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (style is not null) block.Classes.Add(style); return block;
    }
    private static TextBlock BoundText(string property, object source, string? style = null)
    {
        var block = Text("", style); block.Bind(TextBlock.TextProperty, new Binding(property) { Source = source }); return block;
    }
    private static Button CommandButton(string label, System.Windows.Input.ICommand command, bool primary = false)
    {
        var button = new Button { Content = label, Command = command };
        if (primary) button.Classes.Add("primary"); return button;
    }
    private static Button DisabledButton(string label, string reason)
    {
        var button = new Button { Content = label, IsEnabled = false };
        ToolTip.SetTip(button, reason); return button;
    }
    private void ApplyAppearance()
    {
        var app = Application.Current;
        if (app is null) return;
        bool light = model.Theme == "Light", amoled = model.Theme == "AMOLED Black";
        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        var colors = new Dictionary<string, string> {
            ["Canvas"] = light ? "#F4F5F7" : amoled ? "#000000" : model.Theme == "Dark" ? "#16191F" : "#050607",
            ["Rail"] = light ? "#E8EBEF" : "#0C0E11", ["Panel"] = light ? "#FFFFFF" : "#14171B",
            ["Edge"] = light ? "#B7BFCB" : "#34383E", ["Ink"] = light ? "#18202A" : "#F4F4F5",
            ["Muted"] = light ? "#4C5868" : "#B6BCC5" };
        var accent = model.Accent is { Length: 7 } value && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit)
            ? value : "#EAC75F";
        colors["Gold"] = accent;
        colors["OnGold"] = Contrast(accent, "#000000") >= Contrast(accent, "#FFFFFF") ? "#000000" : "#FFFFFF";
        colors["AccentText"] = new[] { colors["Panel"], colors["Rail"], colors["Canvas"] }.All(c => Contrast(accent, c) >= 4.5)
            ? accent : light ? "#785A0A" : "#F4DB8C";
        foreach (var (key, hex) in colors) app.Resources[key] = SolidColorBrush.Parse(hex);
        bool right = model.SidebarSide == "Right";
        var width = model.CompactNavigation ? "78" : "230";
        layout.ColumnDefinitions = new(right ? "*," + width : width + ",*");
        Grid.SetColumn(rail, right ? 1 : 0);
        if (layout.Children.Count > 1) Grid.SetColumn(layout.Children[1], right ? 0 : 1);
        BuildRail();
    }
    private static double Contrast(string first, string second)
    {
        static double L(string value)
        {
            var color = Color.Parse(value);
            static double C(byte v) { double n = v / 255d; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); }
            return .2126 * C(color.R) + .7152 * C(color.G) + .0722 * C(color.B);
        }
        var a = L(first); var b = L(second); return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
}
