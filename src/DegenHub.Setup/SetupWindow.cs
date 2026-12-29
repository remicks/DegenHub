using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using DegenHub.App;
using DegenHub.Core;
using DegenHub.Infrastructure;
using DegenHub.Windows;

namespace DegenHub.Setup;

/// <summary>Per-user DegenHub installer in the family style: welcome, options, optional apps, progress and finish.</summary>
public sealed class SetupWindow : Window
{
    public enum Step { Welcome, Options, Apps, Installing, Done }
    public const string PayloadName = "DegenHub-app.zip";
    public static readonly string Version = DegenHub.Core.HubVersion.Current ?? "0.0.0";
    public static Stream? EmbeddedPayload() => typeof(SetupWindow).Assembly.GetManifestResourceStream(PayloadName);
    // Names and descriptions come from the app's catalog, so Setup and DegenHub describe each app the same way.
    private static readonly (string Id, string Name, string Logo, string Summary)[] FamilyApps =
        BuiltInCatalog.Applications.Select(a => (a.Id, a.Name, a.IconFile, a.Description)).ToArray();

    private readonly HubInstallation install;
    private readonly Func<Stream?> payload;
    private readonly bool launchAllowed;
    private readonly string? existingFolder;
    private readonly HubInstallation.RemovalRecoveryReport? removalRecovery;
    private readonly Dictionary<Step, Control> pages = [];
    private readonly Panel host = new();
    private readonly TextBlock heading = new() { FontSize = 26, FontWeight = FontWeight.SemiBold, Margin = new(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock intro = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 18), Classes = { "muted" } };
    private readonly Button back = new() { Content = "Back", Width = 110, HorizontalContentAlignment = HorizontalAlignment.Center },
        next = new() { Content = "Next", Width = 110, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "primary" } },
        cancel = new() { Content = "Cancel", Classes = { "quiet" } };
    private readonly TextBox folder = new();
    private readonly TextBlock folderProblem = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0), IsVisible = false, Classes = { "gold" } };
    private readonly ToggleSwitch startMenu = new() { IsChecked = true, OnContent = null, OffContent = null },
        desktop = new() { OnContent = null, OffContent = null };
    private readonly CheckBox launch = new() { Content = "Open DegenHub", IsChecked = true, Margin = new(0, 18, 0, 0) };
    private readonly Dictionary<string, CheckBox> apps = [];
    private readonly ProgressBar bar = new() { Height = 8, Maximum = 100, Margin = new(0, 4, 0, 10) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox log = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Height = 220, Margin = new(0, 12, 0, 0), FontSize = 12, AcceptsReturn = true };
    private readonly TextBlock doneText = new() { TextWrapping = TextWrapping.Wrap };
    private CancellationTokenSource? work;
    private bool succeeded;

    public Step CurrentStep { get; private set; } = Step.Welcome;
    public string InstalledFolder { get; private set; } = "";
    public string LogText => log.Text ?? "";
    public string HeadingText => heading.Text ?? "";
    public string DoneText => doneText.Text ?? "";

    public SetupWindow(HubInstallation install, string defaultFolder, Func<Stream?> payload, bool launchAllowed)
    {
        this.install = install; this.payload = payload; this.launchAllowed = launchAllowed;
        removalRecovery = install.FindRegisteredRemovalRecovery();
        existingFolder = removalRecovery is null ? install.ExistingFolder() : null;
        Title = "DegenHub " + Version + " setup"; Width = 760; Height = 600; MinWidth = 640; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        using (var icon = AssetLoader.Open(new Uri("avares://DegenHub.Setup/Assets/degenhub.ico"))) Icon = new WindowIcon(icon);
        heading.Bind(TextBlock.FontFamilyProperty, heading.GetResourceObservable("HeadingFont"));
        folder.Text = removalRecovery?.Folder ?? existingFolder ?? defaultFolder;
        Avalonia.Automation.AutomationProperties.SetName(folder, "Install folder");
        Avalonia.Automation.AutomationProperties.SetName(log, "Setup log");
        Avalonia.Automation.AutomationProperties.SetName(bar, "Setup progress");
        Avalonia.Automation.AutomationProperties.SetLiveSetting(status, Avalonia.Automation.AutomationLiveSetting.Polite);
        folder.IsReadOnly = existingFolder is not null || removalRecovery is not null;
        if (existingFolder is not null) startMenu.IsChecked = install.HasOwnedStartMenuShortcut(existingFolder);
        desktop.IsChecked = existingFolder is not null && HubInstallation.IsOwnedShortcut(install.DesktopShortcut, existingFolder);
        folder.TextChanged += (_, _) => { if (folder.Text != problemText) folderProblem.IsVisible = false; };
        pages[Step.Welcome] = Welcome(); pages[Step.Options] = Options(); pages[Step.Apps] = AppsPage(); pages[Step.Installing] = Installing(); pages[Step.Done] = Done();
        foreach (var page in pages.Values) host.Children.Add(page);

        // Left brand panel and right content, like the app's navigation rail.
        var brand = new Border { Width = 210, Padding = new(22, 28, 18, 22), BorderThickness = new(0, 0, 1, 0) };
        brand.Bind(Border.BackgroundProperty, brand.GetResourceObservable("Rail")); brand.Bind(Border.BorderBrushProperty, brand.GetResourceObservable("Edge"));
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "DEGENERATES INC.", FontSize = 12, FontWeight = FontWeight.Bold, LetterSpacing = 1, Margin = new(2, 0, 0, 0), Classes = { "gold" } });
        var name = new TextBlock { Text = "DegenHub", FontSize = 34, FontWeight = FontWeight.SemiBold, Margin = new(0, -2, 0, 3) };
        name.Bind(TextBlock.FontFamilyProperty, name.GetResourceObservable("HeadingFont"));
        stack.Children.Add(name);
        stack.Children.Add(new TextBlock { Text = "Bad Decisions.\nGreat Software.", FontSize = 11, Margin = new(2, 0, 0, 24), Classes = { "muted" } });
        using (var logo = AssetLoader.Open(new Uri("avares://DegenHub.Setup/Assets/degenhub.png")))
            stack.Children.Add(new Image { Source = new Bitmap(logo), Width = 150, Height = 150, HorizontalAlignment = HorizontalAlignment.Left });
        stack.Children.Add(new TextBlock { Text = "Version " + Version + "\nInstalls for this Windows user.\nNo administrator rights needed.", FontSize = 11, LineHeight = 17, Margin = new(2, 22, 0, 0), Classes = { "muted" } });
        brand.Child = stack;

        var buttons = new DockPanel { Margin = new(0, 16, 0, 0), LastChildFill = false };
        DockPanel.SetDock(cancel, Dock.Left); DockPanel.SetDock(next, Dock.Right); DockPanel.SetDock(back, Dock.Right);
        back.Margin = new(0, 0, 8, 0);
        buttons.Children.Add(cancel); buttons.Children.Add(next); buttons.Children.Add(back);
        back.Click += (_, _) => Go(CurrentStep - 1);
        next.Click += async (_, _) =>
        {
            // An async void handler: an error that escaped here would close setup without a word.
            try { await NextAsync(); }
            catch (Exception ex) when (ex is not (OutOfMemoryException or AccessViolationException or SEHException))
            { Log("Setup hit an unexpected problem: " + ex.Message); doneText.Text = "Setup hit an unexpected problem:\n" + ex.Message + "\n\nRun setup again to finish."; Go(Step.Done); }
        };
        // Enter moves on and Esc cancels, like the app's own dialogs.
        next.IsDefault = true; cancel.IsCancel = true;
        cancel.Click += (_, _) => { if (CurrentStep == Step.Installing) work?.Cancel(); else Close(); };
        var content = new DockPanel { Margin = new(30, 26, 30, 22) };
        var top = new StackPanel(); top.Children.Add(heading); top.Children.Add(intro);
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(buttons, Dock.Bottom);
        // The page scrolls when the window is smaller than its content, so the buttons always stay in view.
        content.Children.Add(top); content.Children.Add(buttons); content.Children.Add(new ScrollViewer { Content = host, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        var root = new DockPanel(); DockPanel.SetDock(brand, Dock.Left); root.Children.Add(brand); root.Children.Add(content);
        Content = root;
        // Closing mid-install asks the install to stop instead; it finishes or rolls back first.
        // Fit the window to the screen's work area, so it never opens taller than a small or scaled display.
        Opened += (_, _) =>
        {
            if (Screens.ScreenFromWindow(this) is not { } screen) return;
            var width = screen.WorkingArea.Width / screen.Scaling - 32;
            var height = screen.WorkingArea.Height / screen.Scaling - 32;
            MinWidth = Math.Min(MinWidth, width); MinHeight = Math.Min(MinHeight, height);
            Width = Math.Min(Width, width); Height = Math.Min(Height, height);
        };
        Closing += (_, e) => { if (CurrentStep == Step.Installing && work is not null) { e.Cancel = true; work.Cancel(); } };
        Go(Step.Welcome);
    }

    /// <summary>The family look with DegenHub's default theme. Fonts load from this setup EXE.</summary>
    public static void ApplyLook(Application app) =>
        FamilyTheme.Apply(app, "Studio Gold", light: false, "#EAC75F", "Source Sans 3", "Outfit", 14, compact: false, rounded: true);

    private static TextBlock Muted(string text, double top = 6) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new(0, top, 0, 0), Classes = { "muted" } };
    private Control Welcome()
    {
        var panel = new StackPanel();
        if (removalRecovery is not null)
        {
            panel.Children.Add(new TextBox { Text = removalRecovery.Describe(), IsReadOnly = true, AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap, MinHeight = 200, MaxHeight = 360 });
            return panel;
        }
        foreach (var line in new[] {
            "Install " + string.Join(", ", FamilyApps[..^1].Select(a => a.Name)) + " and " + FamilyApps[^1].Name + " from one place, and keep them up to date.",
            "Every download must match its official release size and SHA-256 hash before it runs.",
            "DegenHub updates itself in one click, only from releases signed with its publisher key.",
            "Each app's own installer still asks before it changes anything." })
            panel.Children.Add(new TextBlock { Text = "•  " + line, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 8) });
        if (existingFolder is not null)
            panel.Children.Add(Muted("DegenHub is already installed in " + existingFolder + ". Setup will update it and keep your settings." +
                (install.HasLegacyRegistration() ? " It also moves the install over from the previous installer, so Windows shows one DegenHub entry." : ""), 14));
        panel.Children.Add(Muted("The setup file isn't code-signed yet, so Windows may show an unknown-publisher warning.", 14));
        return panel;
    }
    private Control Options()
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Install folder", Margin = new(0, 0, 0, 6) });
        var browse = new Button { Content = "Browse…", Margin = new(8, 0, 0, 0) };
        browse.Click += async (_, _) =>
        {
            try
            {
                var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose where to install DegenHub", AllowMultiple = false });
                if (picked.Count == 1 && picked[0].TryGetLocalPath() is { } path) folder.Text = Path.Combine(path, "DegenHub");
            }
            catch (Exception ex) when (ex is not (OutOfMemoryException or AccessViolationException or SEHException))
            { Problem("The folder picker could not open: " + ex.Message + " Type the folder instead."); }
        };
        var row = new DockPanel(); DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse); row.Children.Add(folder);
        panel.Children.Add(row); panel.Children.Add(folderProblem);
        if (existingFolder is not null) panel.Children.Add(Muted("This update keeps the current install folder."));
        panel.Children.Add(Muted("Settings and history are stored separately and are kept when you update or uninstall."));
        Control SwitchRow(string label, ToggleSwitch toggle, double top)
        {
            Avalonia.Automation.AutomationProperties.SetName(toggle, label);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new(0, top, 0, 0) };
            row.Children.Add(toggle);
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }
        panel.Children.Add(SwitchRow("Start menu shortcut", startMenu, 20));
        panel.Children.Add(SwitchRow("Desktop shortcut", desktop, 10));
        return panel;
    }
    private Control AppsPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        foreach (var (id, title, logo, summary) in FamilyApps)
        {
            var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
            Avalonia.Automation.AutomationProperties.SetName(box, "Set up " + title);
            apps[id] = box;
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
            text.Children.Add(new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap, Classes = { "muted", "small" } });
            var line = new DockPanel();
            DockPanel.SetDock(box, Dock.Left);
            Bitmap bitmap;
            using (var stream = AssetLoader.Open(new Uri("avares://DegenHub.Setup/Assets/" + logo))) bitmap = new Bitmap(stream);
            var image = new Image { Source = bitmap, Width = 40, Height = 40, Margin = new(0, 0, 14, 0) };
            DockPanel.SetDock(image, Dock.Left);
            line.Children.Add(box); line.Children.Add(image); line.Children.Add(text);
            var card = new Border { Child = line, Padding = new(14, 10), Classes = { "panel" }, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
            card.PointerReleased += (_, e) => { if (e.Source is not CheckBox) box.IsChecked = box.IsChecked != true; };
            panel.Children.Add(card);
        }
        panel.Children.Add(Muted("Nothing is installed yet. When setup finishes, DegenHub opens a review where you choose each app's channel and approve its own installer. Apps that are already installed are left in place, and uninstalling DegenHub never removes them.", 6));
        return panel;
    }
    private Control Installing() { var p = new StackPanel(); p.Children.Add(status); p.Children.Add(bar); p.Children.Add(log); return p; }
    private Control Done() { var p = new StackPanel(); p.Children.Add(doneText); p.Children.Add(launch); return p; }

    private IReadOnlyList<string> SelectedApps => FamilyApps.Select(a => a.Id).Where(id => apps[id].IsChecked == true).ToList();
    private void Go(Step target)
    {
        CurrentStep = target;
        foreach (var (key, page) in pages) page.IsVisible = key == target;
        (heading.Text, intro.Text) = target switch
        {
            Step.Welcome => removalRecovery is not null ? ("Review interrupted removal", "Recovery is read-only. Setup will not install over the unresolved files.") :
                (existingFolder is null ? "Install DegenHub " + Version : "Update DegenHub to " + Version, "Your Degenerates Inc. apps, together: install, update and launch them from one place."),
            Step.Options => ("Where and how", "Choose the install folder and shortcuts."),
            Step.Apps => ("Your apps", "Pick any apps you'd like to set up next. You can also add them later from DegenHub."),
            Step.Installing => ("Installing", "This takes a few seconds."),
            _ => succeeded ? ("All set", "") : ("Setup didn't finish", ""),
        };
        back.IsVisible = target is Step.Options or Step.Apps;
        next.Content = target switch { Step.Welcome => removalRecovery is not null ? "Close" : "Get started", Step.Apps => existingFolder is null ? "Install" : "Update", Step.Done => "Finish", _ => "Next" };
        next.IsEnabled = target != Step.Installing;
        cancel.IsVisible = target != Step.Done;
        launch.IsVisible = target == Step.Done && succeeded && launchAllowed;
        launch.Content = SelectedApps.Count > 0 ? "Open DegenHub and review my selected apps" : "Open DegenHub";
    }

    public async Task NextAsync()
    {
        switch (CurrentStep)
        {
            case Step.Welcome: if (removalRecovery is not null) Close(); else Go(Step.Options); break;
            case Step.Options:
                var path = existingFolder ?? (folder.Text ?? "").Trim();
                if (!HubInstallation.IsSafeTarget(path)) { Problem("Choose a dedicated local folder for DegenHub, for example " + HubInstallation.DefaultFolder + "."); return; }
                bool usable;
                try { usable = HubInstallation.IsEmptyOrExistingInstall(Path.GetFullPath(path)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
                { Problem("That folder can't be used: " + ex.Message + " Choose another folder."); return; }
                if (!usable) { Problem("That folder already has other files in it. Choose an empty folder or an existing DegenHub folder."); return; }
                Go(Step.Apps); break;
            case Step.Apps: Go(Step.Installing); await InstallAsync(); break;
            case Step.Done:
                if (succeeded && launchAllowed && launch.IsChecked == true) Launch();
                Close(); break;
        }
    }
    public void SetApp(string id, bool selected) => apps[id].IsChecked = selected;
    public void SetFolder(string path) { if (existingFolder is null) folder.Text = path; }
    private string? problemText;
    private void Problem(string text) { problemText = folder.Text; folderProblem.Text = text; folderProblem.IsVisible = true; }

    private void Log(string line) { log.Text += line + Environment.NewLine; log.CaretIndex = log.Text.Length; status.Text = line; }
    private static List<Process> RunningCopies(string target)
    {
        var root = target.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var found = new List<Process>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(HubInstallation.ExecutableName)))
        {
            try { if (process.MainModule?.FileName is { } file && file.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { found.Add(process); continue; } }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            process.Dispose();
        }
        return found;
    }
    private async Task InstallAsync()
    {
        work = new CancellationTokenSource();
        var target = existingFolder ?? Path.GetFullPath((folder.Text ?? "").Trim()).TrimEnd(Path.DirectorySeparatorChar);
        var temp = Path.Combine(Path.GetTempPath(), "DegenHub-setup-" + Guid.NewGuid().ToString("N"));
        var problems = new List<string>();
        bool filesChanged = false, registered = false;
        try
        {
            while (true)
            {
                var running = RunningCopies(target);
                if (running.Count == 0) break;
                foreach (var process in running) process.Dispose();
                if (Ask("DegenHub is running from " + target + ".\n\nChoose Exit from its tray menu, then press OK. Press Cancel to stop setup.") != 1) throw new OperationCanceledException();
            }
            if (File.Exists(Path.Combine(target, HubInstallation.ExecutableName)) &&
                !string.Equals(install.ExistingFolder(), target, StringComparison.OrdinalIgnoreCase))
                Log("App files are already present, but Setup could not confirm matching Windows registration. Continue to verify and finish Setup.");
            Directory.CreateDirectory(temp);
            Log("Unpacking DegenHub " + Version + "…"); bar.Value = 10;
            var zip = Path.Combine(temp, "app.zip");
            await using (var source = payload() ?? throw new InvalidOperationException("This setup file does not contain DegenHub. Download DegenHub-Setup again from the releases page."))
            await using (var output = File.Create(zip)) await source.CopyToAsync(output, work.Token);
            work.Token.ThrowIfCancellationRequested();
            Log(existingFolder is null ? "Copying files to " + target + "…" : "Updating the files in " + target + " (your previous version is kept until this finishes)…"); bar.Value = 30;
            // Past this point the copy runs to the end or rolls itself back, so it is not cancelled part-way.
            var parent = Path.GetDirectoryName(target)!;
            UpdateCheckpointStore.SafePath(parent);
            Directory.CreateDirectory(parent);
            using var instance = HubInstance.TryCreate(HubInstance.InstanceName) ?? throw new IOException("DegenHub is running. Close it before Setup.");
            using var registration = install.LockRegistration();
            using var transaction = SelfUpdateInstaller.LockInstall(target);
            // A removal may have stopped after this wizard opened. Recheck under the same registration
            // and install leases before mutating files or registration.
            if (install.FindRegisteredRemovalRecovery() is { } recovery)
                throw new IOException(recovery.Describe());
            install.RequireRegistrationAvailable(target);
            filesChanged = true;
            await Task.Run(() => HubInstallation.InstallFiles(zip, target, temp, Version, transaction));
            InstalledFolder = target; bar.Value = 75;
            Log("Adding the Installed apps entry…");
            bool legacy = install.HasLegacyRegistration();
            install.Register(target, Version, registration);
            registered = true;
            if (legacy)
            {
                try { install.RemoveLegacyRegistration(target, registration); Log("Moved the install over from the previous installer."); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { problems.Add("Previous installer entry: " + ex.Message); Log("The previous installer's entry could not be removed: " + ex.Message); }
            }
            bar.Value = 85;
            Log("Adding shortcuts…");
            try { install.CreateShortcuts(target, startMenu.IsChecked == true, desktop.IsChecked == true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException) { problems.Add("Shortcuts: " + ex.Message); Log("Shortcuts could not be created: " + ex.Message); }
            bar.Value = 100; succeeded = true;
            Log("DegenHub " + Version + " is ready.");
            var selected = SelectedApps;
            doneText.Text = "DegenHub " + Version + " is installed in " + target + "." +
                (problems.Count == 0 ? "" : "\n\nSome optional parts didn't work:\n• " + string.Join("\n• ", problems)) +
                (selected.Count > 0 ? "\n\nDegenHub opens with a review of the apps you picked. Nothing is installed until you approve each one." : "") +
                "\n\nDegenHub updates itself from Settings. Uninstall any time from Windows Settings > Apps > Installed apps.";
            Go(Step.Done);
        }
        catch (OperationCanceledException)
        {
            Log("Setup was cancelled.");
            doneText.Text = "Setup was cancelled. " + SetupRecovery.Describe(filesChanged, InstalledFolder.Length > 0, registered);
            Go(Step.Done);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or System.Security.SecurityException)
        {
            Log("Setup failed: " + ex.Message);
            doneText.Text = "DegenHub could not be installed:\n" + ex.Message + "\n\n" +
                SetupRecovery.Describe(filesChanged, InstalledFolder.Length > 0, registered);
            Go(Step.Done);
        }
        finally
        {
            work.Dispose(); work = null;
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    private void Launch()
    {
        var exe = Path.Combine(InstalledFolder, HubInstallation.ExecutableName);
        if (!File.Exists(exe)) return;
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = InstalledFolder };
        var selected = SelectedApps;
        if (selected.Count > 0) { start.ArgumentList.Add("--setup-apps"); start.ArgumentList.Add(string.Join(",", selected)); }
        try { Process.Start(start)?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }
    private int Ask(string message) => MessageBoxW(TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, message, "Close DegenHub", 0x1 | 0x40);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr owner, string message, string caption, uint type);
}
