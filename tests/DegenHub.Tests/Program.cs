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
        try
        {
            RunAsync().GetAwaiter().GetResult();
            SelfUpdateChecks.RunAsync(Check).GetAwaiter().GetResult();
            ManagementChecks.RunAsync(Check).GetAwaiter().GetResult();
            HistoryChecks.RunAsync(Check).GetAwaiter().GetResult();
            RunUi(args.Contains("--screenshots"));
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
        Check(!vm.SavedAutomaticSelfUpdateChecks && vm.SelfUpdateChannel == ReleaseChannel.Stable, "Automatic self-update checks default off and stable");
        vm.AutomaticSelfUpdateChecks = true;
        Check(!vm.SavedAutomaticSelfUpdateChecks && vm.IsDirty, "Preview checkbox cannot enable scheduled network access before Save");
        await vm.SaveCommand.ExecuteAsync(null);
        Check(vm.SavedAutomaticSelfUpdateChecks, "Saving explicitly enables the automatic-check preference");
        vm.SelfUpdateChannel = ReleaseChannel.Beta;
        Check(!vm.SavedSelfUpdateChannelIsSelected, "Unsaved channel change cannot redirect scheduled checks to beta");
    }
    private static MainViewModel MakeModel() => new(new FixtureInventory(), new FixtureRelease(), new MemoryStore());
    private static void RunUi(bool screenshots)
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
