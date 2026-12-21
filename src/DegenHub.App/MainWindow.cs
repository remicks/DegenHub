using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Windows;

namespace DegenHub.App;

public sealed partial class MainWindow : Window, IManagementConsent, IUpdateBatchConsent, IQuietUpdateBatchConsent
{
    private static string DisplayVersion => HubVersion.Current ?? "Development";
    private readonly MainViewModel model;
    private readonly Grid layout = new();
    private readonly Border rail = new() { Classes = { "rail" } };
    private readonly ContentControl pageContent = new();
    private readonly TextBlock heading = Text("Home", "title");
    private readonly TextBlock subheading = Text("", "muted");
    private readonly Border saveFooter = new() { Classes = { "panel" }, Margin = new(0, 12, 0, 0) };
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<string, Bitmap> imageAssets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Button Button, StackPanel Label)> navigationButtons = new(StringComparer.Ordinal);
    private bool exitRequested;
    private bool exitDraftApproved;
    private bool exitPromptOpen;
    private bool updateRestart;
    private bool startupStarted;
    private readonly bool hideOnLaunch;
    private bool explicitlyRevealed;
    private readonly IWindowsStartup? windowsStartup;
    public bool IsTrayAvailable { get; set; }
    public void Reveal()
    {
        explicitlyRevealed = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = lastUnminimizedMaximized ? WindowState.Maximized : WindowState.Normal;
        Activate();
    }
    public void RequestExit()
    {
        if (model.OperationBusy) { Reveal(); model.Status = "Finish or cancel the current operation before exiting DegenHub."; return; }
        exitRequested = true; Close();
    }
    private async Task ConfirmDraftExitAsync()
    {
        if (exitPromptOpen) return;
        exitPromptOpen = true;
        try
        {
            if (!await ConfirmSelfUpdateOnUiAsync("Unsaved changes",
                "Go back to save your Settings or Themes changes, or discard them and exit.", "Discard and exit", "Exit DegenHub"))
            { exitRequested = false; return; }
            exitDraftApproved = true;
            RequestExit();
        }
        finally { exitPromptOpen = false; }
    }
    public MainWindow(MainViewModel model, IReadOnlyList<string>? setupApps = null, IWorkspaceStore? workspace = null,
        IWindowsStartup? startup = null, bool startInTray = false)
    {
        workspaceStore = workspace;
        windowsStartup = startup; hideOnLaunch = startInTray;
        this.model = model; DataContext = model;
        var setupIds = setupApps is { Count: > 0 } ? SetupAppRequest.ParseArguments(["--setup-apps", string.Join(",", setupApps)]) : [];
        model.ManagementConsent = this;
        model.UpdateBatchConsent = this;
        using (var icon = AssetLoader.Open(new Uri("avares://DegenHub.App/Assets/degenhub.ico"))) Icon = new WindowIcon(icon);
        Title = "DegenHub"; Width = 1240; Height = 860; MinWidth = 800; MinHeight = 560;
        Avalonia.Automation.AutomationProperties.SetHeadingLevel(heading, 1);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        layout.ColumnDefinitions = new("230,*"); Content = layout;
        BuildRail();
        var main = new Grid { RowDefinitions = new("Auto,Auto,*,Auto,Auto"), Margin = new(28, 24) };
        var header = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new(0, 0, 0, 20) };
        var titles = new StackPanel { Spacing = 6 }; titles.Children.Add(heading); titles.Children.Add(subheading);
        header.Children.Add(titles);
        var headerActions = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var refreshInventory = CommandButton("Refresh inventory", model.ScanCommand);
        var checkUpdates = CommandButton("Check app updates", model.CheckCommand, primary: true);
        Avalonia.Automation.AutomationProperties.SetName(refreshInventory, "Refresh inventory");
        Avalonia.Automation.AutomationProperties.SetName(checkUpdates, "Check managed app updates");
        ToolTip.SetTip(refreshInventory, "Refresh supported installation registrations (Ctrl+R)");
        ToolTip.SetTip(checkUpdates, "Check managed app releases (F5). DegenHub itself has a separate check on Updates.");
        KeyDown += HandleShortcut;
        headerActions.Children.Add(refreshInventory);
        headerActions.Children.Add(checkUpdates);
        var cancelWork = CommandButton("Cancel", model.CancelCommand); ToolTip.SetTip(cancelWork, "Stop the current check, scan or download");
        headerActions.Children.Add(cancelWork);
        foreach (var action in headerActions.Children) action.Margin = new(0, 0, 8, 8);
        Grid.SetColumn(headerActions, 1); header.Children.Add(headerActions);
        bool headerNarrow = false;
        header.SizeChanged += (_, e) => {
            bool narrow = e.NewSize.Width < 720;
            if (narrow == headerNarrow) return; headerNarrow = narrow;
            refreshInventory.Content = narrow ? "Refresh" : "Refresh inventory";
            checkUpdates.Content = narrow ? "App updates" : "Check app updates";
            header.ColumnDefinitions = new(narrow ? "*" : "*,Auto"); header.RowDefinitions = new(narrow ? "Auto,Auto" : "Auto");
            Grid.SetColumn(headerActions, narrow ? 0 : 1); Grid.SetRow(headerActions, narrow ? 1 : 0); headerActions.Margin = new(0, narrow ? 12 : 0, 0, 0);
        };
        main.Children.Add(header);
        SizeChanged += (_, e) => { subheading.IsVisible = e.NewSize.Height >= 680; TrackNormalPlacement(); };
        PositionChanged += (_, _) => TrackNormalPlacement();
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty && WindowState != WindowState.Minimized) lastUnminimizedMaximized = WindowState == WindowState.Maximized; };
        model.PreferencesSaved += WorkspacePreferencesSaved;
        var noticeActions = new WrapPanel { Orientation = Orientation.Horizontal };
        var installSelf = CommandButton("Install DegenHub update", model.SelfUpdateInstallCommand, true);
        installSelf.Name = "NoticeInstallSelfUpdate"; installSelf.Margin = new(0, 0, 8, 0);
        installSelf.Bind(IsVisibleProperty, new Binding(nameof(model.HasSelfUpdateNotice)) { Source = model }); noticeActions.Children.Add(installSelf);
        var reviewUpdates = new Button { Content = "Review updates", Name = "ReviewUpdates", Margin = new(0, 0, 8, 0) };
        reviewUpdates.Bind(IsVisibleProperty, new Binding(nameof(model.HasAppUpdateNotices)) { Source = model });
        reviewUpdates.Click += (_, _) => model.ReviewUpdates(); noticeActions.Children.Add(reviewUpdates);
        var dismissUpdates = new Button { Content = "Dismiss notice", Name = "DismissUpdateNotice" };
        dismissUpdates.Click += (_, _) => UiErrors.Fire(() => model.DismissUpdateNoticesAsync()); noticeActions.Children.Add(dismissUpdates);
        var notice = Panel(Stack(BoundText(nameof(model.UpdateNoticeText), model), noticeActions));
        notice.Name = "UpdateNotice"; notice.Margin = new(0, 0, 0, 12);
        notice.Bind(IsVisibleProperty, new Binding(nameof(model.HasUpdateNotices)) { Source = model });
        Grid.SetRow(notice, 1); main.Children.Add(notice);
        var scroll = new ScrollViewer { Name = "PageScroll", Content = pageContent, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 2); main.Children.Add(scroll);
        var footer = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 12, LineSpacing = 8 };
        Button ScopedButton(string label, System.Windows.Input.ICommand command, string page, bool primary = false)
        {
            var button = CommandButton(label, command, primary);
            button.IsVisible = model.Page == page;
            model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(model.Page)) button.IsVisible = model.Page == page; };
            return button;
        }
        footer.Children.Add(ScopedButton("Save settings", model.SaveSettingsCommand, "Settings", true));
        footer.Children.Add(ScopedButton("Discard settings", model.DiscardSettingsCommand, "Settings"));
        footer.Children.Add(ScopedButton("Save appearance", model.SaveAppearanceCommand, "Themes", true));
        footer.Children.Add(ScopedButton("Discard preview", model.DiscardAppearanceCommand, "Themes"));
        var dirty = BoundText(nameof(model.ScopedDirtyText), model); dirty.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(dirty);
        var saveBox = new StackPanel { Spacing = 8 }; saveBox.Children.Add(footer);
        saveBox.Children.Add(Announced(BoundText(nameof(model.SaveStatus), model, "muted")));
        saveBox.Children.Add(SetAsideButton(StateFile.Settings, "Set aside unreadable settings", nameof(model.SettingsUnreadable)));
        saveFooter.Child = saveBox;
        Grid.SetRow(saveFooter, 3); main.Children.Add(saveFooter);
        // The status line is the main feedback channel, so screen readers announce each new result without moving focus.
        var status = Announced(BoundText(nameof(model.Status), model, "muted")); status.Margin = new(0, 12, 0, 0);
        status.MaxLines = 3; status.TextTrimming = TextTrimming.CharacterEllipsis;
        var fullStatus = BoundText(nameof(model.Status), model); fullStatus.MaxWidth = 480; ToolTip.SetTip(status, fullStatus);
        status.Classes.Add("small"); Grid.SetRow(status, 4); main.Children.Add(status);
        layout.Children.Add(rail); layout.Children.Add(main); Grid.SetColumn(main, 1);
        Grid.SetColumnSpan(themeBackdrop, 2); layout.Children.Add(themeBackdrop);
        model.PropertyChanged += ModelChanged; model.AppearanceChanged += ApplyAppearance;
        if (Application.Current?.PlatformSettings is { } platformColors) platformColors.ColorValuesChanged += SystemColorValuesChanged;
        if (Application.Current is { } application) application.PropertyChanged += ApplicationThemeChanged;
        Closing += (_, e) => {
            if (e.CloseReason == WindowCloseReason.OSShutdown) return;
            if (model.OperationBusy) { e.Cancel = true; model.Status = "Finish or cancel the current operation before closing DegenHub."; return; }
            if (!exitRequested && e.CloseReason != WindowCloseReason.ApplicationShutdown && model.SavedCloseToTray && IsTrayAvailable) { e.Cancel = true; Hide(); }
            if (e.Cancel) return;
            if (!updateRestart && (model.SaveSettingsCommand.IsRunning || model.SaveAppearanceCommand.IsRunning))
            { e.Cancel = true; exitRequested = false; model.Status = "Wait for the current save before closing DegenHub."; return; }
            if (!updateRestart && !exitDraftApproved && model.IsDirty)
            { e.Cancel = true; UiErrors.Fire(ConfirmDraftExitAsync); return; }
            if (workspaceStore is not null && !workspaceSaved) { e.Cancel = true; _ = PersistWorkspaceAndCloseAsync(); }
        };
        Closed += (_, _) => { lifetime.Cancel(); model.AutomaticAppCheckCommand.Cancel(); model.CheckCommand.Cancel(); model.ScanCommand.Cancel(); model.SaveCommand.Cancel(); model.SaveSettingsCommand.Cancel(); model.SaveAppearanceCommand.Cancel(); model.SelfUpdateCheckCommand.Cancel(); model.SelfUpdateInstallCommand.Cancel();
            model.PropertyChanged -= ModelChanged; model.AppearanceChanged -= ApplyAppearance;
            if (Application.Current?.PlatformSettings is { } closingColors) closingColors.ColorValuesChanged -= SystemColorValuesChanged;
            appearanceWindowClosed = true;
            ReleaseThemeBackground();
            model.PreferencesSaved -= WorkspacePreferencesSaved; startupReady.TrySetCanceled();
            if (Application.Current is { } application) application.PropertyChanged -= ApplicationThemeChanged;
            foreach (var bitmap in imageAssets.Values) bitmap.Dispose(); imageAssets.Clear();
            lifetime.Dispose(); };
        Opened += (_, _) => UiErrors.Fire(async () =>
        {
            if (startupStarted) return; startupStarted = true;
            var screen = Screens.ScreenFromWindow(this);
            if (screen is not null)
            {
                var width = screen.WorkingArea.Width / screen.Scaling - 32;
                var height = screen.WorkingArea.Height / screen.Scaling - 32;
                MinWidth = Math.Min(MinWidth, width); MinHeight = Math.Min(MinHeight, height);
                Width = Math.Min(Width, width); Height = Math.Min(Height, height);
            }
            try
            {
                await model.InitializeAsync(lifetime.Token, checkOnStartup: false); await RestoreWorkspaceAsync();
                if ((hideOnLaunch || model.SavedStartInTray) && !explicitlyRevealed && IsTrayAvailable &&
                    !model.OperationBusy && OwnedWindows.All(w => !w.IsVisible) && setupIds.Count == 0) Hide();
                startupReady.TrySetResult();
                if (setupIds.Count > 0) await ShowSetupAppsAsync(setupIds);
                if (!lifetime.IsCancellationRequested) UiErrors.Fire(() => model.RunStartupChecksAsync(lifetime.Token));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            { model.Status = "Startup preferences or inventory could not be read. Defaults remain available."; }
            finally { startupReady.TrySetResult(); }
        });
        ApplyAppearance(); ShowPage();
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(model.Page)) { UpdateNavigationSelection(); ShowPage(); }
    }
    private bool? railCompact;
    private void BuildRail()
    {
        // Selection is restyled in place by UpdateNavigationSelection; only compact mode changes the rail's structure.
        if (railCompact == model.CompactNavigation) return;
        railCompact = model.CompactNavigation;
        navigationButtons.Clear();
        var dock = new DockPanel { LastChildFill = true };
        var brand = new StackPanel { Spacing = 8, Margin = new(6, 12, 0, 22) };
        var brandRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        brandRow.Children.Add(BrandImage("degenhub.png", model.CompactNavigation ? 38 : 42));
        if (!model.CompactNavigation) { var name = Text("DegenHub", "heading"); name.VerticalAlignment = VerticalAlignment.Center; brandRow.Children.Add(name); }
        brand.Children.Add(brandRow);
        if (!model.CompactNavigation)
        {
            brand.Children.Add(Text("Bad Decisions.\nGreat Software.", "gold"));
            var attribution = Text("A Degenerates Inc. Project", "muted"); attribution.Classes.Add("small"); brand.Children.Add(attribution);
        }
        DockPanel.SetDock(brand, Dock.Top); dock.Children.Add(brand);
        var bottom = new StackPanel { Spacing = 8 };
        var collapse = new Button { Content = model.CompactNavigation ? "›" : "Collapse navigation", HorizontalAlignment = HorizontalAlignment.Stretch };
        Avalonia.Automation.AutomationProperties.SetName(collapse, "Toggle compact navigation");
        ToolTip.SetTip(collapse, "Toggle compact navigation"); collapse.Click += (_, _) => model.CompactNavigation = !model.CompactNavigation;
        bottom.Children.Add(collapse);
        var quit = new Button { Content = model.CompactNavigation ? "×" : "Quit DegenHub", HorizontalAlignment = HorizontalAlignment.Stretch };
        Avalonia.Automation.AutomationProperties.SetName(quit, "Quit DegenHub");
        ToolTip.SetTip(quit, "Quit DegenHub"); quit.Click += (_, _) => RequestExit(); bottom.Children.Add(quit);
        if (!model.CompactNavigation) bottom.Children.Add(Text("Version " + DisplayVersion, "muted"));
        DockPanel.SetDock(bottom, Dock.Bottom); dock.Children.Add(bottom);
        var navigation = new StackPanel { Spacing = 2 };
        var symbols = new[] { "\uE80F", "\uE71D", "\uE8B7", "\uE895", "\uE896", "\uE713", "\uE790", "\uE897", "\uE946" };
        for (int i = 0; i < MainViewModel.Pages.Length; i++)
        {
            var page = MainViewModel.Pages[i];
            var glyph = new TextBlock { Text = symbols[i], Classes = { "navglyph" }, Width = 24, VerticalAlignment = VerticalAlignment.Center };
            if (page == model.Page) glyph.Classes.Add("gold");
            var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 }; label.Children.Add(glyph);
            if (!model.CompactNavigation) label.Children.Add(Text(page, page == model.Page ? "gold" : null));
            var button = new Button { Content = label, Classes = { "nav" } };
            if (page == model.Page) button.Classes.Add("selected");
            ToolTip.SetTip(button, $"{page} (Ctrl+{i + 1})"); Avalonia.Automation.AutomationProperties.SetName(button, page);
            button.Click += (_, _) => model.Page = page;
            navigation.Children.Add(button);
            navigationButtons[page] = (button, label);
        }
        dock.Children.Add(new ScrollViewer { Content = navigation }); rail.Child = dock;
    }
    private void UpdateNavigationSelection()
    {
        foreach (var (page, entry) in navigationButtons)
        {
            entry.Button.Classes.Set("selected", page == model.Page);
            foreach (var text in entry.Label.Children.OfType<TextBlock>()) text.Classes.Set("gold", page == model.Page);
        }
    }
    private void ShowPage()
    {
        heading.Text = model.Page;
        subheading.Text = model.Page switch {
            "Home" => "Your Degenerates Inc. software, in one place.",
            "All Applications" => "Browse the family. Choose a channel for each application.",
            "Installed" => "Known Windows registrations. Detected files remain unverified.",
            "Updates" => "Check managed apps and DegenHub separately. Nothing installs without your approval.",
            "Downloads" => "Progress of the current operation and a history of past ones.",
            "Settings" => "Preferences stay on this PC. Save changes using the fixed bar below.",
            "Themes" => "Preview your appearance, then save it.",
            "Help" => "Install and manage the Degenerates Inc. app family.",
            _ => "Bad Decisions. Great Software."
        };
        saveFooter.IsVisible = model.Page is "Settings" or "Themes";
        // Pages are bound to the view model, so each is built once and reused. Downloads depends on the setup selection and is rebuilt.
        if (model.Page == "Downloads") { pageContent.Content = DownloadsPage(); return; }
        if (!pages.TryGetValue(model.Page, out var content))
        {
            content = model.Page switch {
                "Home" => CatalogPage(true),
                "All Applications" or "Installed" => CatalogPage(false),
                "Updates" => UpdatesPage(),
                "Settings" => SettingsPage(),
                "Themes" => ThemesPage(),
                "Help" => HelpPage(),
                _ => AboutPage()
            };
            pages[model.Page] = content;
        }
        pageContent.Content = content;
    }
    private readonly Dictionary<string, Control> pages = new(StringComparer.Ordinal);
    private void HandleShortcut(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        var modifiers = e.KeyModifiers;
        if (e.Key == Avalonia.Input.Key.F5 && modifiers == Avalonia.Input.KeyModifiers.None) { if (model.CheckCommand.CanExecute(null)) model.CheckCommand.Execute(null); }
        else if (modifiers != Avalonia.Input.KeyModifiers.Control) return;
        else if (e.Key == Avalonia.Input.Key.R) { if (model.ScanCommand.CanExecute(null)) model.ScanCommand.Execute(null); }
        else if (e.Key == Avalonia.Input.Key.S && model.Page is "Settings" or "Themes")
        {
            var save = model.Page == "Themes" ? model.SaveAppearanceCommand : model.SaveSettingsCommand;
            if (save.CanExecute(null)) save.Execute(null);
        }
        else if (e.Key == Avalonia.Input.Key.F)
        {
            if (!model.ShowCatalogFilter && model.Page is not ("Installed" or "Updates" or "Help" or "About")) model.Page = "All Applications";
            var searchName = model.Page == "Help" ? "HelpSearch" : model.Page == "About" ? "AboutSearch" : "ApplicationSearch";
            Avalonia.Threading.Dispatcher.UIThread.Post(() => pageContent.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Name == searchName)?.Focus());
        }
        else if (e.Key is >= Avalonia.Input.Key.D1 and <= Avalonia.Input.Key.D9 && e.Key - Avalonia.Input.Key.D1 < MainViewModel.Pages.Length)
            model.Page = MainViewModel.Pages[e.Key - Avalonia.Input.Key.D1];
        else return;
        e.Handled = true;
    }
    private Control CatalogPage(bool home)
    {
        var stack = new StackPanel { Spacing = 18 };
        if (home)
        {
            var stats = new UniformGrid { Columns = 3 };
            stats.Children.Add(Stat("Detected apps", nameof(model.InstalledCount)));
            stats.Children.Add(Stat("Available updates", nameof(model.UpdateCount)));
            stats.Children.Add(Stat("Active operations", nameof(model.ActiveOperations)));
            stack.Children.Add(stats);
            var featured = new Grid { ColumnDefinitions = new("*,Auto") };
            featured.Children.Add(Stack(Text("Welcome to your software hub", "heading"),
                Text("Install, update and manage your apps. Choose Beta on an app card to get its testing releases. Each change opens its own native setup after you confirm it.", "muted")));
            stack.Children.Add(Panel(featured));
        }
        // Installed and Updates are already filtered pages, so they get search and sort only.
        bool showFilter = model.ShowCatalogFilter;
        string wideColumns = showFilter ? "*,160,160" : "*,160";
        var toolbar = new Grid { ColumnDefinitions = new(wideColumns), ColumnSpacing = 10 };
        var search = new TextBox { PlaceholderText = "Search applications", Name = "ApplicationSearch" };
        search.Bind(TextBox.TextProperty, new Binding(nameof(model.Search)) { Source = model, Mode = BindingMode.TwoWay });
        toolbar.Children.Add(search);
        Avalonia.Automation.AutomationProperties.SetName(search, "Search applications (Ctrl+F)");
        var filter = Choice(WorkspaceState.Filters, nameof(model.Filter), model);
        Avalonia.Automation.AutomationProperties.SetName(filter, "Filter applications");
        filter.IsVisible = showFilter; Grid.SetColumn(filter, 1); if (showFilter) toolbar.Children.Add(filter);
        var sort = Choice(WorkspaceState.Sorts, nameof(model.Sort), model);
        Avalonia.Automation.AutomationProperties.SetName(sort, "Sort applications");
        int sortColumn = showFilter ? 2 : 1;
        Grid.SetColumn(sort, sortColumn); toolbar.Children.Add(sort); stack.Children.Add(toolbar);
        bool toolbarNarrow = false;
        toolbar.SizeChanged += (_, e) => {
            bool narrow = e.NewSize.Width < 570;
            if (narrow == toolbarNarrow) return; toolbarNarrow = narrow;
            toolbar.ColumnDefinitions = new(narrow ? "*" : wideColumns); toolbar.RowDefinitions = new(narrow ? "Auto,Auto,Auto" : "Auto");
            Grid.SetColumn(filter, narrow ? 0 : 1); Grid.SetRow(filter, narrow ? 1 : 0); Grid.SetColumn(sort, narrow ? 0 : sortColumn); Grid.SetRow(sort, narrow ? (showFilter ? 2 : 1) : 0); toolbar.RowSpacing = narrow ? 8 : 0;
        };
        var counts = new Grid { ColumnDefinitions = new("*,Auto") };
        counts.Children.Add(BoundText(nameof(model.ResultsText), model, "muted"));
        var updateAll = new Button { Content = "Review all updates", Name = "ReviewUpdateAll" };
        updateAll.Bind(IsEnabledProperty, new Binding(nameof(model.CanReviewUpdateBatch)) { Source = model });
        updateAll.Click += (_, _) => UiErrors.Fire(() => model.ReviewUpdateBatchAsync()); Grid.SetColumn(updateAll, 1); counts.Children.Add(updateAll);
        stack.Children.Add(counts);
        var quietUpdateAll = new Button { Content = "Review quiet updates", Name = "ReviewQuietUpdates", HorizontalAlignment = HorizontalAlignment.Right };
        quietUpdateAll.Bind(IsEnabledProperty, new Binding(nameof(model.CanReviewQuietUpdateBatch)) { Source = model });
        quietUpdateAll.Click += (_, _) => UiErrors.Fire(() => model.ReviewQuietUpdateBatchAsync());
        stack.Children.Add(Stack(BoundText(nameof(model.QuietUpdateSummary), model, "muted"), quietUpdateAll));
        var apps = new ItemsControl { ItemsSource = model.VisibleApplications,
            ItemTemplate = new FuncDataTemplate<AppCardViewModel>((app, _) => app is null ? new Border() : AppCard(app)) };
        stack.Children.Add(apps);
        var empty = Panel(Stack(Text("Nothing to show here yet", "heading"),
            Text("Try another filter, refresh inventory, or check releases. Stable-only channels never include beta releases.", "muted")));
        empty.Bind(IsVisibleProperty, new Binding(nameof(model.EmptyResults)) { Source = model }); stack.Children.Add(empty);
        return stack;
    }
    private Control AppCard(AppCardViewModel app)
    {
        var card = new Grid { ColumnDefinitions = new("64,*,Auto"), ColumnSpacing = 18, Margin = new(0) };
        try
        {
            var icon = new Image { Source = ImageAsset(app.Definition.IconFile), Width = 52, Height = 52, VerticalAlignment = VerticalAlignment.Top };
            card.Children.Add(icon);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException) { card.Children.Add(Text("DH", "gold")); }
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(Text(app.Name, "heading")); body.Children.Add(Text(app.Description, "muted"));
        var versions = new WrapPanel { Orientation = Orientation.Horizontal };
        versions.Children.Add(LabeledValue("Installed: ", nameof(app.InstalledText), app));
        versions.Children.Add(LabeledValue("Latest: ", nameof(app.LatestText), app)); body.Children.Add(versions);
        body.Children.Add(BoundText(nameof(app.StatusText), app, "gold"));
        body.Children.Add(BoundText(nameof(app.ReleaseStatus), app, "muted"));
        body.Children.Add(BoundText(nameof(app.SizeText), app, "muted"));
        var skipped = BoundText(nameof(app.SkippedText), app, "muted"); skipped.Bind(IsVisibleProperty, new Binding(nameof(app.HasSkippedRelease)) { Source = app }); body.Children.Add(skipped);
        Grid.SetColumn(body, 1); card.Children.Add(body);
        var actions = new StackPanel { Width = 230, Spacing = 6 };
        var channel = new ComboBox { ItemsSource = Enum.GetValues<ReleaseChannel>(), HorizontalAlignment = HorizontalAlignment.Stretch };
        channel.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(app.Channel)) { Source = app, Mode = BindingMode.TwoWay });
        ToolTip.SetTip(channel, "Beta includes stable and prerelease versions. A new channel is saved at once; check for updates to see its releases.");
        Avalonia.Automation.AutomationProperties.SetName(channel, app.Name + " release channel"); actions.Children.Add(channel);
        // Cards have no save bar, so a channel change is saved straight away instead of leaving unsaved settings out of sight.
        channel.SelectionChanged += (_, _) => UiErrors.Fire(() => model.SaveAppChannelAsync(app));
        var action = new Button { Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Stretch, Name = "ManagePrimary" };
        action.Bind(IsEnabledProperty, new Binding(nameof(app.CanManage)) { Source = app });
        action.Click += (_, _) => UiErrors.Fire(() => model.ManageAsync(app, app.PrimaryAction));
        action.Bind(ContentControl.ContentProperty, new Binding(nameof(app.ActionText)) { Source = app });
        action.Bind(Avalonia.Automation.AutomationProperties.NameProperty, new Binding(nameof(app.ActionAccessibleName)) { Source = app }); actions.Children.Add(action);
        var maintenance = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var kind in new[] { AppAction.Launch, AppAction.Repair, AppAction.Uninstall })
        {
            var button = new Button { Content = kind.ToString(), Classes = { "small" }, Padding = new(8, 6), MinHeight = 32, Margin = new(0, 0, 4, 4) };
            button.Bind(IsEnabledProperty, new Binding(nameof(app.CanMaintain)) { Source = app });
            if (kind == AppAction.Launch) button.Bind(IsVisibleProperty, new Binding(nameof(app.ShowLaunchShortcut)) { Source = app });
            Avalonia.Automation.AutomationProperties.SetName(button, kind + " " + app.Name);
            button.Click += (_, _) => UiErrors.Fire(() => model.ManageAsync(app, kind)); maintenance.Children.Add(button);
        }
        actions.Children.Add(maintenance);
        var details = new Button { Name = "Details-" + app.Definition.Id, Content = "Details & release notes", Classes = { "small" }, MinHeight = 30, Padding = new(8, 4) };
        Avalonia.Automation.AutomationProperties.SetName(details, app.Name + " details and release notes");
        details.Click += (_, _) => UiErrors.Fire(() => ShowDetailsAsync(app)); actions.Children.Add(details);
        Grid.SetColumn(actions, 2); card.Children.Add(actions);
        bool cardNarrow = false;
        card.SizeChanged += (_, e) => {
            bool narrow = e.NewSize.Width < 650;
            if (narrow == cardNarrow) return; cardNarrow = narrow;
            card.ColumnDefinitions = new(narrow ? "64,*" : "64,*,Auto"); card.RowDefinitions = new(narrow ? "Auto,Auto" : "Auto");
            Grid.SetColumn(actions, narrow ? 0 : 2); Grid.SetRow(actions, narrow ? 1 : 0); Grid.SetColumnSpan(actions, narrow ? 2 : 1);
            actions.Width = narrow ? double.NaN : 230; actions.Margin = new(0, narrow ? 12 : 0, 0, 0);
        };
        var panel = Panel(card); panel.Margin = new(0, 0, 0, 14); return panel;
    }
    private async Task ShowDetailsAsync(AppCardViewModel app)
    {
        var details = Stack(Text(app.Name, "title"), Text(app.ChannelText + " channel", "gold"),
            BoundText(nameof(app.HealthSummary), app, "gold"), Text(app.DetectionDetails, "muted"), Text("Repair readiness", "heading"),
            BoundText(nameof(app.RepairReadiness), app, "muted"), Text("Release notes", "heading"),
            Text(app.Release?.Notes is { Length: > 0 } notes ? notes : "Check releases to load notes.", "muted"),
            Text("Every install, update, repair and uninstall asks for your confirmation before anything runs.", "muted"));
        var repository = new Button { Content = "GitHub repository" }; repository.Click += (_, _) => OpenRepository(app); details.Children.Add(repository);
        var health = new Button { Content = "Check exact-version repair readiness", Name = "CheckRepairReadiness" };
        health.Click += (_, _) => UiErrors.Fire(() => model.CheckRepairReadinessAsync(app)); details.Children.Add(health);
        details.Children.Add(BoundText(nameof(app.SkippedText), app, "muted"));
        var skip = new Button { Content = "Skip this update version" }; skip.Bind(IsEnabledProperty, new Binding(nameof(app.CanSkipRelease)) { Source = app });
        skip.Click += (_, _) => UiErrors.Fire(() => model.SetSkippedReleaseAsync(app, false)); details.Children.Add(skip);
        var clearSkip = new Button { Content = "Clear skipped version" }; clearSkip.Bind(IsEnabledProperty, new Binding(nameof(app.HasSkippedRelease)) { Source = app });
        clearSkip.Click += (_, _) => UiErrors.Fire(() => model.SetSkippedReleaseAsync(app, true)); details.Children.Add(clearSkip);
        var dialog = new Window { Title = app.Name + " — DegenHub", Width = 680, Height = 600,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = details, Margin = new(24) } };
        var close = new Button { Content = "Close", IsCancel = true, IsDefault = true }; close.Click += (_, _) => dialog.Close(); details.Children.Add(close);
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
    private Control DownloadsPage()
    {
        var progress = new ProgressBar { Minimum = 0, Maximum = 100, Height = 6 };
        Avalonia.Automation.AutomationProperties.SetName(progress, "Current operation progress");
        progress.Bind(ProgressBar.ValueProperty, new Binding(nameof(model.DownloadPercent)) { Source = model });
        progress.Bind(ProgressBar.IsIndeterminateProperty, new Binding(nameof(model.DownloadIndeterminate)) { Source = model });
        var current = Panel(Stack(BoundText(nameof(model.OperationName), model, "heading"), BoundText(nameof(model.OperationStatus), model, "muted"), progress,
            CommandButton("Cancel download or preparation", model.CancelCommand),
            Text("One operation runs at a time. Once native setup opens, use its window to cancel safely. Installer downloads are removed when the operation finishes.", "muted")));
        if (setupAppSelection.Count > 0)
        {
            var chooseAgain = new Button { Content = "Review selected apps again", Name = "RetrySetupApps" };
            chooseAgain.Click += (_, _) => UiErrors.Fire(() => ShowSetupAppsAsync(setupAppSelection));
            ((StackPanel)current.Child!).Children.Add(chooseAgain);
        }
        var refresh = new Button { Content = "Refresh saved activity" }; refresh.Click += (_, _) => UiErrors.Fire(() => model.RefreshActivityAsync());
        var records = new ItemsControl { ItemsSource = model.OperationHistory, ItemTemplate = new FuncDataTemplate<OperationEntry>((entry, _) =>
        {
            if (entry is null) return new Border();
            var body = Stack(Text(entry.Heading, "heading"), Text(entry.Details, "muted"));
            if (!entry.IsFinal)
            {
                var review = new Button { Content = "Review unfinished operation" };
                review.Click += (_, _) => UiErrors.Fire(() => ReviewOperationAsync(entry)); body.Children.Add(review);
            }
            var panel = Panel(body); panel.Margin = new(0, 0, 0, 10); return panel;
        }) };
        var batch = new ItemsControl { ItemsSource = model.UpdateBatchOutcomes, ItemTemplate = new FuncDataTemplate<UpdateBatchOutcome>((outcome, _) => Text(outcome?.Details ?? "", "muted")) };
        var receiptFeedback = Text("", "muted");
        var copyReceipt = new Button { Name = "CopyUpdateReceipt", Content = "Copy local update receipt" };
        copyReceipt.Bind(IsEnabledProperty, new Binding(nameof(model.CanCopyUpdateReceipt)) { Source = model });
        copyReceipt.Click += (_, _) => UiErrors.Fire(async () =>
        {
            if (!model.CanCopyUpdateReceipt) return;
            if (Clipboard is not { } clipboard) { receiptFeedback.Text = "Clipboard unavailable."; return; }
            await clipboard.SetTextAsync(model.CopyableUpdateBatchReceipt());
            receiptFeedback.Text = "Copied. No paths or diagnostic messages are included.";
        });
        return Stack(current, Text("Latest app plan", "heading"), batch, copyReceipt, receiptFeedback, Text("Saved operation history", "heading"), BoundText(nameof(model.HistoryStatus), model, "muted"), refresh,
            SetAsideButton(StateFile.OperationHistory, "Set aside unreadable history", nameof(model.HistoryUnreadable),
                "DegenHub keeps the unreadable history file under a new name and starts a new one, so apps can be managed again. " +
                "If an install or update was interrupted, it won't be listed for review any more: check that app on the Installed page before you manage it."),
            records);
    }
    private async Task ReviewOperationAsync(OperationEntry entry)
    {
        if (model.OperationBusy) return;
        var app = model.Applications.Single(a => a.Definition.Id == entry.AppId);
        var dialog = new Window { Title = "Review interrupted operation — DegenHub", Width = 620, Height = 460, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var cancel = new Button { Content = "Cancel", IsDefault = true, IsCancel = true }; cancel.Click += (_, _) => dialog.Close(false);
        var acknowledge = new CheckBox { Content = "I reviewed native setup and the current app state." };
        var reviewed = new Button { Content = "Mark reviewed", Classes = { "primary" } };
        reviewed.Bind(IsEnabledProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = acknowledge }); reviewed.Click += (_, _) => dialog.Close(true);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 }; row.Children.Add(cancel); row.Children.Add(reviewed);
        dialog.Content = new ScrollViewer { Margin = new(24), Content = Stack(Text(entry.Heading, "heading"), Text(entry.Details, "muted"),
            Text("Close or finish native setup, then review the app in Windows Settings. Marking reviewed records your acknowledgment; it does not claim success, resume setup, repair files or undo changes. A new action requires a new confirmation.", "muted"),
            Text("Last detected version: " + app.InstalledText + ". Refresh inventory for the latest state.", "muted"), acknowledge, row) };
        if (await dialog.ShowDialog<bool>(this)) await model.ReviewOperationAsync(entry);
    }
    private Bitmap ImageAsset(string file)
    {
        if (imageAssets.TryGetValue(file, out var existing)) return existing;
        using var stream = AssetLoader.Open(new Uri("avares://DegenHub.App/Assets/" + file));
        var bitmap = new Bitmap(stream); imageAssets.Add(file, bitmap); return bitmap;
    }
    private Image BrandImage(string file, double size) => new() { Source = ImageAsset(file), Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Left };
    public async Task<bool> ConfirmAsync(ManagementPlan plan, string details) =>
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ConfirmOnUiAsync(plan, details));
    private Task<bool> ConfirmOnUiAsync(ManagementPlan plan, string details)
    {
        var dialog = new Window { Title = plan.Summary + " — DegenHub", Width = 700, Height = 610, MinWidth = 480, MinHeight = 400, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = true };
        var cancel = new Button { Content = "Cancel", IsCancel = true, IsDefault = true };
        var proceed = new Button { Content = "Confirm " + plan.Action.ToString().ToLowerInvariant(), Classes = { "primary" } };
        var acknowledge = new CheckBox { Content = "I trust this program and approve this operation." };
        proceed.Bind(IsEnabledProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = acknowledge });
        cancel.Click += (_, _) => dialog.Close(false); proceed.Click += (_, _) => dialog.Close(true);
        var controls = new StackPanel { Spacing = 12, Margin = new(24, 12, 24, 24) }; controls.Children.Add(acknowledge);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 }; row.Children.Add(cancel); row.Children.Add(proceed); controls.Children.Add(row);
        var grid = new Grid { RowDefinitions = new("*,Auto") };
        grid.Children.Add(new ScrollViewer { Content = Stack(Text(plan.Summary, "title"), Text(details, "muted")), Margin = new(24) });
        Grid.SetRow(controls, 1); grid.Children.Add(controls); dialog.Content = grid;
        return dialog.ShowDialog<bool>(this);
    }
    private Control SettingsPage()
    {
        var stack = new StackPanel { Spacing = 18 };
        var selfChannel = new ComboBox { ItemsSource = Enum.GetValues<ReleaseChannel>(), HorizontalAlignment = HorizontalAlignment.Stretch };
        selfChannel.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(model.SelfUpdateChannel)) { Source = model, Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(selfChannel, "DegenHub update channel");
        stack.Children.Add(Panel(Stack(Text("General", "heading"),
            BoundCheck("Remember window position, size, page, filters and sorting", nameof(model.RememberWorkspace)),
            BoundText(nameof(model.WorkspaceStatus), model, "muted"), WorkspaceBackupActions(),
            Text("Save applies this option. Turning it off clears remembered window and view data. Search text and unsaved settings are never included. Navigation side and compact navigation are on the Themes page.", "muted"))));
        stack.Children.Add(Panel(Stack(Text("Startup & tray", "heading"),
            BoundCheck("Show DegenHub in the system tray", nameof(model.TrayEnabled)),
            BoundCheck("Start in tray", nameof(model.StartInTray)),
            BoundCheck("Keep DegenHub running in the tray when I close its window", nameof(model.CloseToTray)),
            BoundText(nameof(model.TrayStatus), model, "muted"),
            Text("Save to apply tray changes. Start in tray applies to a fresh launch or Windows sign-in and does not enable Windows startup. If the tray is unavailable, DegenHub opens normally. Quit and tray Exit fully close the hub after active work finishes.", "muted"))));
        if (windowsStartup is not null) stack.Children.Add(StartupPanel(windowsStartup));
        var appInterval = new ComboBox { ItemsSource = Preferences.AppCheckIntervals, HorizontalAlignment = HorizontalAlignment.Stretch };
        appInterval.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(model.AppCheckIntervalHours)) { Source = model, Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(appInterval, "Installed-app check interval in hours");
        var updatePreferences = Panel(Stack(Text("Update preferences", "heading"),
            Text("Managed app channels", "muted"),
            Navigate("Choose channels on app cards", "All Applications"),
            BoundCheck("Check installed applications at launch and periodically while DegenHub is open", nameof(model.AutomaticAppUpdateChecks)),
            Text("Hours between checks", "muted"), appInterval,
            BoundText(nameof(model.AutomaticAppCheckStatus), model, "muted"),
            LabeledValue("Last check this session: ", nameof(model.LastChecked), model),
            Text("DegenHub's own update channel", "muted"), selfChannel,
            BoundCheck("Check for DegenHub updates at launch and every six hours while open", nameof(model.AutomaticSelfUpdateChecks)),
            Navigate("Open DegenHub updates", "Updates", "HubUpdates"),
            Text("Save settings to apply automatic checks. They read official release information only and never download or run an installer.", "muted")));
        updatePreferences.Name = "UpdatePreferences"; stack.Children.Add(updatePreferences);
        stack.Children.Add(Panel(Stack(Text("Security", "heading"), Text(ExecutionPolicy.BlockReason, "muted"),
            Text("Manual app operations check official release metadata, size and SHA-256, and the publisher's offline signature on the release's checksum list, then ask you before execution. Releases made before an app signed its releases are marked as not publisher-signed. Launch and maintenance use validated local registrations. No credentials are stored.", "muted"))));
        var diagnostics = new Button { Content = "Preview diagnostic report", Name = "PreviewDiagnostics" };
        diagnostics.Click += (_, _) => UiErrors.Fire(() => ShowDiagnosticReportAsync());
        stack.Children.Add(Panel(Stack(Text("Diagnostics & support", "heading"),
            Navigate("Open Help", "Help"),
            Text("Preview a report containing app versions, registration counts and operation outcomes. Paths, usernames, release notes, raw errors and credentials are excluded. Nothing is uploaded.", "muted"), diagnostics)));
        return stack;
    }
    private Control LabelChoice(string label, string[] values, string property)
    {
        var choice = Choice(values, property, model);
        Avalonia.Automation.AutomationProperties.SetName(choice, label);
        return Stack(Text(label, "muted"), choice);
    }
    private Control BoundCheck(string label, string property)
    {
        var check = new CheckBox { Content = Text(label) };
        Avalonia.Automation.AutomationProperties.SetName(check, label);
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
        // Section headings are exposed as headings, so screen readers can move between them.
        if (style == "heading") Avalonia.Automation.AutomationProperties.SetHeadingLevel(block, 2);
        if (style is not null) block.Classes.Add(style); return block;
    }
    /// <summary>Makes a status text a polite live region: screen readers read each new message without moving focus.</summary>
    private static TextBlock Announced(TextBlock block)
    {
        Avalonia.Automation.AutomationProperties.SetLiveSetting(block, Avalonia.Automation.AutomationLiveSetting.Polite); return block;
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

}
