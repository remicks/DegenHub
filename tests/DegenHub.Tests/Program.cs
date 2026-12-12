using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DegenHub.App;
using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;

namespace DegenHub.Tests;

internal static class Program
{
    private static int passed;
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--instance-fixture") return InstanceChecks.Child(args);
        if (args.Length == 1 && args[0] == "--native-workspace-smoke") return NativeWorkspaceSmoke.Run();
        if (args.Length == 4 && args[0] == "--verify-release") return ReleaseSigningChecks.VerifyRelease(args[1], args[2], args[3]);
        try
        {
            if (args.Contains("--instance-checks")) { InstanceChecks.RunAsync(Check).GetAwaiter().GetResult(); return 0; }
            RunAsync().GetAwaiter().GetResult();
            SelfUpdateChecks.RunAsync(Check).GetAwaiter().GetResult();
            SelfUpdateInstallerChecks.RunAsync(Check).GetAwaiter().GetResult();
            HubInstallationChecks.RunAsync(Check).GetAwaiter().GetResult();
            ReleaseSigningChecks.Run(Check);
            ManagementChecks.RunAsync(Check).GetAwaiter().GetResult();
            FamilySignatureChecks.RunAsync(Check).GetAwaiter().GetResult();
            HistoryChecks.RunAsync(Check).GetAwaiter().GetResult();
            StateFileChecks.RunAsync(Check).GetAwaiter().GetResult();
            ScheduledCheckTests.RunAsync(Check).GetAwaiter().GetResult();
            MalformedDataTests.RunAsync(Check).GetAwaiter().GetResult();
            AppearanceChecks.RunAsync(Check).GetAwaiter().GetResult();
            SkippedReleaseChecks.RunAsync(Check).GetAwaiter().GetResult();
            UpdateNoticeChecks.RunAsync(Check).GetAwaiter().GetResult();
            UpdateBatchChecks.RunAsync(Check).GetAwaiter().GetResult();
            TransferChecks.RunAsync(Check).GetAwaiter().GetResult();
            ResumeTransferChecks.RunAsync(Check).GetAwaiter().GetResult();
            SetupAppChecks.RunAsync(Check).GetAwaiter().GetResult();
            AuditRegressionChecks.RunAsync(Check).GetAwaiter().GetResult();
            SupportFeatureChecks.RunAsync(Check).GetAwaiter().GetResult();
            WorkspaceChecks.RunAsync(Check).GetAwaiter().GetResult();
            if (!args.Contains("--skip-native-ipc")) InstanceChecks.RunAsync(Check).GetAwaiter().GetResult();
            else Console.WriteLine("SKIP: Native named-pipe checks explicitly omitted in this host; normal CI must run them without this option.");
            RunUi(args.Contains("--screenshots"), args.Contains("--performance"));
            HubInstallationChecks.RunUi(Check, args.Contains("--screenshots"));
            Console.WriteLine($"PASS: {passed} checks. No real installer, user settings, startup entry or cloud API was changed.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
        passed++; Console.WriteLine("PASS: " + message);
    }
    private static AppVersion V(string value) => AppVersion.TryParse(value, out var version) ? version! : throw new Exception("Bad fixture.");
    private static async Task RunAsync()
    {
        Check(V("1.10.0").CompareTo(V("1.9.99")) > 0, "Versions compare numerically");
        Check(V("1.0.0").CompareTo(V("1.0.0-rc.9")) > 0, "Stable follows prerelease");
        Check(V("1.0.0-beta.11").CompareTo(V("1.0.0-beta.2")) > 0, "Numeric prerelease identifiers compare numerically");
        Check(V("1.0.0+build.2").CompareTo(V("1.0.0+build.1")) == 0, "Build metadata does not cause upgrade");
        foreach (var bad in new[] { "01.0.0", "1.0", "1.0.0-beta.01", "1.0.0\n", "9999999999999.0.0", "../1.0.0", "1.0.0.1" })
            Check(!AppVersion.TryParse(bad, out _), "Reject malformed version: " + bad.Trim());
        Check(!ExecutionPolicy.CanExecutePackage, "Package execution fails closed");
        var app = BuiltInCatalog.Applications[0];
        byte[] response = Encoding.UTF8.GetBytes("""
        [
          {"tag_name":"v1.0.0","draft":false,"prerelease":false,"body":"stable notes","assets":[]},
          {"tag_name":"v2.0.0-beta.1","draft":false,"prerelease":true,"body":"beta notes","assets":[]},
          {"tag_name":"v9.0.0","draft":true,"prerelease":false,"assets":[]}
        ]
        """);
        Check(GitHubReleaseDiscovery.Parse(response, app, ReleaseChannel.Stable).Release?.Tag == "v1.0.0", "Stable channel excludes beta and drafts");
        Check(GitHubReleaseDiscovery.Parse(response, app, ReleaseChannel.Beta).Release?.Tag == "v2.0.0-beta.1", "Beta channel selects newest allowed release");
        var misleading = Encoding.UTF8.GetBytes("""[{"tag_name":"v3.0.0-beta.1","draft":false,"prerelease":false}]""");
        Check(GitHubReleaseDiscovery.Parse(misleading, app, ReleaseChannel.Stable).Release is null, "Prerelease tag cannot bypass stable filtering");
        Check(GitHubReleaseDiscovery.Parse("[]"u8.ToArray(), app, ReleaseChannel.Stable).Release is null, "Empty release history is honest");
        using var client = new HttpClient(new FixtureHandler(response));
        var discovery = new GitHubReleaseDiscovery(client);
        Check((await discovery.FindAsync(app, ReleaseChannel.Stable, default)).Release?.Tag == "v1.0.0", "Release discovery uses bounded fixture response");
        try { await discovery.FindAsync(app with { Repository = "attacker/substitute" }, ReleaseChannel.Stable, default); Check(false, "Repository substitution"); }
        catch (ArgumentException) { Check(true, "Reject repository substitution before network"); }
        using var rateClient = new HttpClient(new FixtureHandler([], HttpStatusCode.TooManyRequests));
        Check((await new GitHubReleaseDiscovery(rateClient).FindAsync(app, ReleaseChannel.Stable, default)).Status.Contains("rate limit"), "Rate limits produce a bounded retry-later result");
        using var redirectClient = new HttpClient(new FixtureHandler([], HttpStatusCode.Redirect));
        try { await new GitHubReleaseDiscovery(redirectClient).FindAsync(app, ReleaseChannel.Stable, default); Check(false, "Redirect"); }
        catch (InvalidDataException) { Check(true, "Unexpected API redirect is rejected"); }
        using var oversizedClient = new HttpClient(new FixtureHandler(new byte[4 * 1024 * 1024 + 1]));
        try { await new GitHubReleaseDiscovery(oversizedClient).FindAsync(app, ReleaseChannel.Stable, default); Check(false, "Oversize"); }
        catch (InvalidDataException) { Check(true, "Oversized response is rejected"); }

        var temp = Path.Combine(Path.GetTempPath(), "DegenHub-Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var store = new PreferencesStore(temp);
            Check((await store.LoadAsync(default)).Value.Theme == "Degenerates Gold", "Missing settings uses safe defaults");
            var value = new Preferences { Accent = "#123abc", SidebarSide = "Right", Channels = new() { ["rmpcs"] = ReleaseChannel.Beta } };
            await store.SaveAsync(value, default);
            var loaded = await store.LoadAsync(default);
            Check(loaded.Value.Accent == "#123ABC" && loaded.Value.SidebarSide == "Right" && loaded.Value.Channels["rmpcs"] == ReleaseChannel.Beta, "Settings round-trip channel and appearance");
            Check(!Directory.EnumerateFiles(temp, "*.tmp").Any(), "Atomic save leaves no staging file");
            var path = Path.Combine(temp, "settings.json");
            foreach (var corrupt in new[] { "{", """{"Theme":null,"Accent":null,"Channels":null}""",
                """{"SchemaVersion":2}""", """{"Accent":"#000000","Accent":"#FFFFFF"}""",
                """{"Command":"cmd.exe"}""", """{"Channels":{"rmpcs":99}}""" })
            {
                await File.WriteAllTextAsync(path, corrupt);
                var recovered = await store.LoadAsync(default);
                Check(recovered.Warning is not null && recovered.Value.Theme == "Degenerates Gold" && await File.ReadAllTextAsync(path) == corrupt,
                    "Corrupt/unsupported settings preserved with defaults");
            }
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try { await store.SaveAsync(value, cancelled.Token); Check(false, "Cancelled save"); }
            catch (OperationCanceledException) { Check(true, "Cancellation leaves original settings intact"); }
        }
        finally { Directory.Delete(temp, recursive: true); }

        var vm = MakeModel();
        await vm.InitializeAsync(default);
        Check(vm.Applications.Count == 3 && vm.InstalledCount == "1", "Inventory fixture maps registrations without installing");
        vm.Page = "Installed"; Check(vm.VisibleApplications.Count == 1, "Installed filter uses detected registrations");
        vm.Page = "All Applications"; vm.Search = "llama";
        Check(vm.VisibleApplications.Count == 1 && vm.VisibleApplications[0].Definition.Id == "rustyllama", "Search narrows app list");
        vm.Search = ""; vm.Applications[0].Channel = ReleaseChannel.Beta;
        Check(vm.IsDirty, "Per-app channel choice marks settings dirty");
        await vm.CheckCommand.ExecuteAsync(null);
        Check(vm.Applications[0].Release?.Version.ToString() == "1.0.0" && vm.UpdateCount == "1", "Release checks calculate available update");
        vm.Applications[0].Channel = ReleaseChannel.Stable;
        Check(vm.Applications[0].Release is null, "Changing channel invalidates cached release");
        vm.Accent = "#abcdef"; await vm.SaveCommand.ExecuteAsync(null);
        Check(!vm.IsDirty, "Successful settings save clears dirty state");
        vm.Theme = "Light"; vm.DiscardCommand.Execute(null);
        Check(vm.Theme == "Degenerates Gold", "Discard restores saved appearance");
        Check(!vm.SavedAutomaticSelfUpdateChecks && vm.SelfUpdateChannel == ReleaseChannel.Beta, "Automatic self-update checks default off, on the Beta channel that releases are published to");
        vm.AutomaticSelfUpdateChecks = true;
        Check(!vm.SavedAutomaticSelfUpdateChecks && vm.IsDirty, "Preview checkbox cannot enable scheduled network access before Save");
        await vm.SaveCommand.ExecuteAsync(null);
        Check(vm.SavedAutomaticSelfUpdateChecks, "Saving explicitly enables the automatic-check preference");
        vm.SelfUpdateChannel = ReleaseChannel.Stable;
        Check(!vm.SavedSelfUpdateChannelIsSelected, "Unsaved channel change cannot redirect scheduled checks");
        Check(!vm.TrayEnabled && !vm.CloseToTray && !vm.SavedTrayEnabled, "Tray and close-to-tray default off");
        vm.CloseToTray = true;
        Check(vm.TrayEnabled && vm.CloseToTray && !vm.SavedCloseToTray && vm.IsDirty, "Close-to-tray preview requires tray but does not enable saved background behavior");
        await vm.SaveCommand.ExecuteAsync(null);
        Check(vm.SavedTrayEnabled && vm.SavedCloseToTray, "Saving explicitly enables tray behavior");
        vm.TrayEnabled = false;
        Check(!vm.CloseToTray && vm.SavedCloseToTray, "Turning tray off in preview clears dependent option without changing saved behavior");
        vm.DiscardCommand.Execute(null);
        Check(vm.TrayEnabled && vm.CloseToTray, "Discard restores saved tray preferences");
    }
    private static MainViewModel MakeModel() => new(new FixtureInventory(), new FixtureRelease(), new MemoryStore());
    private static void RunUi(bool screenshots, bool performance)
    {
        AppBuilder.Configure<DegenHub.App.App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont().SetupWithoutStarting();
        var vm = MakeModel(); var window = new MainWindow(vm); window.Show();
        var historyTime = DateTimeOffset.UtcNow;
        vm.OperationHistory.Add(new(Guid.NewGuid(), "rmpcs", AppAction.Update, "0.9.0", "1.0.0", historyTime, historyTime,
            OperationStage.NeedsReview, "RMPCS-Setup-1.0.0-x64.exe", 0));
        vm.HistoryStatus = "Synthetic unfinished operation for UI validation; no setup was run.";
        void Settle() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        Settle();
        Check(window.Title == "DegenHub" && window.Bounds.Width > 0, "Headless window opens");
        foreach (var page in MainViewModel.Pages)
        {
            vm.Page = page; Settle();
            Check(window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == page), "Navigation renders " + page);
            if (screenshots && page is "Home" or "Settings" or "Downloads")
            {
                Directory.CreateDirectory("artifacts/previews");
                using var frame = window.CaptureRenderedFrame();
                if (frame is null) throw new Exception("No rendered frame.");
                frame.Save("artifacts/previews/" + page + ".png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
        }
        vm.Page = "Settings"; Settle();
        Check(window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Save settings" && b.IsVisible && !b.GetVisualAncestors().OfType<ScrollViewer>().Any()), "Settings Save control is outside scrolling content");
        vm.Theme = "Light"; vm.SidebarSide = "Right"; vm.CompactNavigation = true; Settle();
        Check(window.Content is Grid root && Grid.GetColumn(root.Children[0]) == 1 && root.ColumnDefinitions[1].Width.Value == 78, "Compact navigation moves to the right with fixed width");
        vm.Page = "All Applications"; vm.Search = ""; Settle();
        var actions = window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "ManagePrimary").ToArray();
        Check(actions.Length == 3 && actions.All(b => b.IsEnabled), "All three app cards expose interactive management actions");
        Check(window.GetVisualDescendants().OfType<Button>().Count(b => b.Content as string == "Repair") == 3, "Repair controls render on each application card");
        vm.Applications[0].Release = new("v1.0.0", V("1.0.0"), false, DateTimeOffset.UnixEpoch, 1, "Fixture notes"); Settle();
        var appDetails = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Details-rmpcs");
        appDetails.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        var detailsWindow = window.OwnedWindows.Single();
        var skipVersion = detailsWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Skip this update version");
        var clearVersion = detailsWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Clear skipped version");
        Check(skipVersion.IsEnabled && !clearVersion.IsEnabled, "Details offer skip only for a newer unskipped release");
        skipVersion.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        Check(vm.Applications[0].IsCurrentReleaseSkipped && !skipVersion.IsEnabled && clearVersion.IsEnabled && vm.Theme == "Light" && vm.IsDirty,
            "Rendered skip action saves its version while preserving the unsaved appearance preview");
        clearVersion.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        Check(vm.Applications[0].HasUpdate && !clearVersion.IsEnabled, "Rendered clear action restores the update recommendation");
        detailsWindow.Close(); Settle();
        var notice = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "UpdateNotice");
        Check(notice.IsVisible, "A checked update renders the in-app notice");
        if (screenshots)
        {
            using var frame = window.CaptureRenderedFrame();
            frame!.Save("artifacts/previews/Update-Notice.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        vm.Search = "no match";
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReviewUpdates").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        Check(vm.Page == "Updates" && vm.VisibleApplications.Count == 1, "Rendered review action opens the unfiltered Updates page");
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DismissUpdateNotice").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        Check(!notice.IsVisible && vm.Applications[0].HasUpdate, "Rendered dismissal hides only the notice");
        var selectedSetup = window.ShowSetupAppsAsync(["rmpcs", "lootdrop"]); Settle();
        var selectionWindow = window.OwnedWindows.Single();
        Check(selectionWindow.GetVisualDescendants().OfType<CheckBox>().Count(b => b.IsChecked == true) == 2 &&
            selectionWindow.GetVisualDescendants().OfType<ComboBox>().Count() == 2 && selectionWindow.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Cancel" && b.IsDefault), "Installer handoff renders selected apps/channels with default Cancel");
        foreach (var box in selectionWindow.GetVisualDescendants().OfType<CheckBox>()) box.IsChecked = false; Settle();
        Check(!selectionWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Review selected apps").IsEnabled, "Clearing every installer app choice disables setup review");
        foreach (var box in selectionWindow.GetVisualDescendants().OfType<CheckBox>()) box.IsChecked = true; Settle();
        var setupChannel = selectionWindow.GetVisualDescendants().OfType<ComboBox>().First(); setupChannel.SelectedItem = null; Settle();
        Check(!selectionWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Review selected apps").IsEnabled, "A missing setup channel cannot reach plan execution");
        setupChannel.SelectedItem = ReleaseChannel.Beta; Settle();
        if (screenshots) { using var frame = selectionWindow.CaptureRenderedFrame(); frame!.Save("artifacts/previews/Installer-App-Choices.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions()); }
        selectionWindow.Close(false); Settle();
        Check(selectedSetup.IsCompletedSuccessfully && !vm.OperationBusy, "Closing app selection does not prepare or run a setup plan");
        var planReview = window.ConfirmUpdateBatchAsync([new(UpdateBatchChecks.Plan(BuiltInCatalog.Applications[0]), ReleaseChannel.Stable)]); Settle();
        var planWindow = window.OwnedWindows.Single();
        Check(planWindow.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Cancel" && b.IsDefault) &&
            planWindow.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Continue one app at a time" && !b.IsEnabled), "Plan review defaults to cancel with explicit unchecked approval");
        Check(planWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Continue one app at a time").GetVisualAncestors().All(c => c is not ScrollViewer), "Plan review consent remains outside scrolling content");
        if (screenshots)
        {
            using var frame = planWindow.CaptureRenderedFrame();
            frame!.Save("artifacts/previews/Update-Plan.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        planWindow.Close(false); Settle();
        Check(planReview.IsCompletedSuccessfully && !planReview.Result, "Closing update plan review grants no consent");
        vm.Page = "Downloads"; Settle();
        var review = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Review unfinished operation");
        review.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        var recovery = window.OwnedWindows.Single();
        Check(recovery.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Mark reviewed" && !b.IsEnabled) &&
            recovery.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Cancel" && b.IsDefault), "Recovery dialog defaults to cancel and requires explicit review acknowledgment");
        recovery.Close(false); Settle();
        var confirmation = window.ConfirmAsync(new(BuiltInCatalog.Applications[0], AppAction.Launch, null, null, "Fixture launch"), "Fixture confirmation. No program will run.");
        Settle();
        var consentWindow = window.OwnedWindows.Single();
        var consentButtons = consentWindow.GetVisualDescendants().OfType<Button>().ToArray();
        Check(consentButtons.Any(b => b.Content as string == "Cancel" && b.IsDefault) && consentButtons.Any(b => b.Content as string == "Confirm launch" && !b.IsEnabled), "Execution dialog defaults to cancel and requires unchecked trust acknowledgment");
        consentWindow.Close(false); Settle();
        Check(confirmation.IsCompletedSuccessfully && !confirmation.Result, "Closing consent dialog declines execution");
        vm.OperationBusy = true; window.Close(); Settle();
        Check(window.IsVisible, "Window cannot close while native operation is active");
        vm.OperationBusy = false;
        window.Close(); Settle();
        RunTrayUi();
        AppearanceChecks.RunUi(Check, screenshots);
        SetupAvailabilityUiChecks.Run(Check, screenshots);
        WorkspaceUiChecks.Run(Check, screenshots);
        var cacheModel = MakeModel(); var cacheWindow = new MainWindow(cacheModel); cacheWindow.Show(); Settle();
        var images = new HashSet<object>(ReferenceEqualityComparer.Instance);
        for (int cycle = 0; cycle < 2; cycle++)
            foreach (var page in MainViewModel.Pages)
            {
                cacheModel.Page = page; Settle();
                foreach (var image in cacheWindow.GetVisualDescendants().OfType<Image>())
                    if (image.Source is { } source) images.Add(source);
            }
        Check(images.Count == BuiltInCatalog.Applications.Count + 2, "Repeated navigation reuses one decoded image per bundled app or brand asset");
        cacheWindow.RequestExit(); Settle();
        if (performance)
        {
            var benchmarkModel = MakeModel(); var benchmarkWindow = new MainWindow(benchmarkModel); benchmarkWindow.Show(); Settle();
            NavigationBenchmark.Run(benchmarkWindow, benchmarkModel); benchmarkWindow.RequestExit(); Settle();
        }
    }
    private static void RunTrayUi()
    {
        void Settle() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var vm = MakeModel(); var window = new MainWindow(vm); window.Show(); Settle();
        var host = new FixtureTray(); int created = 0;
        using var controller = new TrayController(vm, window, () => { created++; return host; });
        Check(created == 0 && !window.IsTrayAvailable, "Default startup creates no tray host");
        vm.CloseToTray = true; Settle();
        Check(created == 0 && !window.IsTrayAvailable, "Unsaved tray preview cannot create a hidden background window");
        vm.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult(); Settle();
        Check(created == 1 && window.IsTrayAvailable, "Saved opt-in creates an available injected tray host");
        var headers = host.Menu.Items.OfType<NativeMenuItem>().Select(i => i.Header?.ToString()).ToArray();
        Check(headers[^2] == "Check for updates" && headers[^1] == "Exit", "Tray Check for updates sits immediately above Exit");
        Check(headers.Contains("Launch Rusty's PC Toolkit"), "Tray offers detected installed-app shortcut");
        window.Close(); Settle();
        Check(!window.IsVisible && !host.Disposed, "Saved close-to-tray hides the window while retaining its tray host");
        host.Open(); Settle();
        Check(window.IsVisible, "Tray click restores the hidden window");
        vm.Theme = "Forest Mist";
        host.Open(); Settle();
        Check(!window.IsVisible && !host.Disposed && vm.IsDirty, "Single tray click hides a visible hub without exiting or saving a preview");
        host.Open(); Settle();
        Check(window.IsVisible && vm.Theme == "Forest Mist" && vm.IsDirty, "A second single tray click restores the existing window and its unsaved preview");
        window.WindowState = WindowState.Minimized; host.Open(); Settle();
        Check(window.IsVisible && window.WindowState == WindowState.Normal, "Tray click restores a minimized window instead of hiding it");
        window.WindowState = WindowState.Maximized; window.WindowState = WindowState.Minimized; host.Open(); Settle();
        Check(window.IsVisible && window.WindowState == WindowState.Maximized, "Tray restore retains a maximized window's state");
        window.WindowState = WindowState.Normal;
        var dialog = new Window { Width = 320, Height = 200 }; var modal = dialog.ShowDialog(window); Settle();
        host.Open(); Settle();
        Check(window.IsVisible && dialog.IsVisible, "Tray toggle keeps an owned dialog and its hub visible");
        dialog.Close(); Settle();
        vm.OperationBusy = true; controller.RefreshMenu(); window.RequestExit(); Settle();
        host.Open(); Settle();
        Check(window.IsVisible && vm.Status.Contains("before hiding"), "Active app work prevents hiding the hub through a tray click");
        Check(window.IsVisible && !host.Disposed && host.Menu.Items.OfType<NativeMenuItem>().Where(i => i.Header?.ToString() is "Exit" or "Check for updates").All(i => !i.IsEnabled),
            "Active operation blocks tray exit and execution-related menu actions");
        vm.OperationBusy = false; window.Close(); Settle();
        vm.TrayEnabled = false; vm.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult(); Settle();
        Check(window.IsVisible && !window.IsTrayAvailable && host.Disposed, "Disabling the saved tray restores a hidden window before removing its icon");
        window.RequestExit(); Settle();
        Check(!window.IsVisible, "Explicit Quit closes the hub instead of hiding it");
        var quitVm = MakeModel(); var quitWindow = new MainWindow(quitVm); quitWindow.Show(); Settle();
        var quitHost = new FixtureTray(); using var quitController = new TrayController(quitVm, quitWindow, () => quitHost);
        quitVm.CloseToTray = true; quitVm.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult(); Settle();
        quitVm.CloseToTray = false; quitVm.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult(); Settle();
        quitHost.Open(); Settle(); Check(!quitWindow.IsVisible && !quitHost.Disposed, "Tray click can hide the hub independently of the close-button preference");
        quitHost.Open(); Settle(); Check(quitWindow.IsVisible, "Tray click can restore the hub when close-to-tray is disabled");
        quitVm.CloseToTray = true; quitVm.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult(); Settle();
        quitWindow.RequestExit(); Settle();
        Check(quitHost.Disposed && !quitWindow.IsVisible, "Explicit Quit bypasses saved close-to-tray and disposes its host");
        var unavailableVm = MakeModel(); var unavailable = new MainWindow(unavailableVm); unavailable.Show(); Settle();
        using var unavailableController = new TrayController(unavailableVm, unavailable, () => new FixtureTray { IsAvailable = false });
        unavailableVm.CloseToTray = true; unavailableVm.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult(); Settle();
        unavailable.Close(); Settle();
        Check(!unavailable.IsVisible && !unavailable.IsTrayAvailable, "Unavailable tray cannot strand a background-only window");
    }
    private sealed class FixtureTray : ITrayHost
    {
        public bool IsAvailable { get; init; } = true;
        public bool Disposed;
        public NativeMenu Menu { get; } = new();
        public string? ToolTip { private get; set; }
        public event EventHandler? Clicked;
        public void Open() => Clicked?.Invoke(this, EventArgs.Empty);
        public void Dispose() => Disposed = true;
    }
    private sealed class FixtureHandler(byte[] bytes, HttpStatusCode code = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Check(request.RequestUri?.Host == "api.github.com" && request.RequestUri.AbsolutePath.StartsWith("/repos/remicks/"), "Network request uses official repository endpoint");
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(code) { Content = new ByteArrayContent(bytes) });
        }
    }
    private sealed class FixtureInventory : IInstallationInventory
    {
        public Task<InventoryResult> ScanAsync(CancellationToken cancellationToken) => Task.FromResult(new InventoryResult([
            new("rmpcs", "0.1.0", @"C:\fixture\RMPCS.exe", "Fixture", "Test only")], []));
    }
    private sealed class FixtureRelease : IReleaseDiscovery
    {
        public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken cancellationToken) =>
            Task.FromResult(new ReleaseResult(new("v1.0.0", V("1.0.0"), false, DateTimeOffset.UnixEpoch, 1024, "Fixture notes"), "Fixture"));
    }
    private sealed class MemoryStore : IPreferencesStore
    {
        private Preferences value = new();
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken cancellationToken) => Task.FromResult((value, (string?)null));
        public Task SaveAsync(Preferences preferences, CancellationToken cancellationToken) { value = preferences.Validate(); return Task.CompletedTask; }
    }
}
