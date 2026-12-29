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
using DegenHub.Windows;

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
            if (args is ["--appearance-checks"] or ["--appearance-checks", "--screenshots"])
            {
                AppearanceChecks.RunAsync(Check).GetAwaiter().GetResult();
                AppBuilder.Configure<DegenHub.App.App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                    .WithInterFont().SetupWithoutStarting();
                bool screenshots = args.Contains("--screenshots");
                if (screenshots) Directory.CreateDirectory("artifacts/previews");
                AppearanceChecks.RunUi(Check, screenshots);
                Console.WriteLine($"PASS: {passed} appearance checks.");
                return 0;
            }
            if (args is ["--batch-plan-checks"])
            {
                ManagementChecks.RunAvailabilityAsync(Check).GetAwaiter().GetResult();
                UpdateBatchChecks.RunAsync(Check).GetAwaiter().GetResult();
                Console.WriteLine($"PASS: {passed} batch plan and availability checks.");
                return 0;
            }
            if (args is ["--quiet-update-checks"])
            {
                ManagementChecks.RunAsync(Check).GetAwaiter().GetResult();
                UpdateBatchChecks.RunAsync(Check).GetAwaiter().GetResult();
                HistoryChecks.RunAsync(Check).GetAwaiter().GetResult();
                Console.WriteLine($"PASS: {passed} management and batch checks.");
                return 0;
            }
            if (args is ["--portable-official-zip", var archive, var signedManifest, var signature, var trust])
            {
                PortableRecoveryChecks.RunOfficialPortable(archive, signedManifest, signature, trust, Check);
                Console.WriteLine($"PASS: {passed} official portable archive checks.");
                return 0;
            }
            if (args is ["--malformed-data-checks"])
            {
                MalformedDataTests.RunAsync(Check).GetAwaiter().GetResult();
                Console.WriteLine($"PASS: {passed} malformed-data and restart recovery checks.");
                return 0;
            }
            if (args is ["--portable-recovery-checks"])
            {
                PortableRecoveryChecks.RunAsync(Check).GetAwaiter().GetResult();
                PortableRecoveryChecks.RunRecovery(Check);
                Console.WriteLine($"PASS: {passed} portable ownership and removal-discovery checks.");
                return 0;
            }
            if (args is ["--hub-safety-file-checks"])
            {
                SelfUpdateInstallerChecks.RunAsync(Check).GetAwaiter().GetResult();
                HubSafetyFileChecks.Run(Check);
                Console.WriteLine($"PASS: {passed} isolated installer file-safety checks.");
                return 0;
            }
            if (args is ["--release-gates"])
            {
                SelfUpdateChecks.RunAsync(Check).GetAwaiter().GetResult();
                ReleaseSigningChecks.Run(Check);
                Console.WriteLine($"PASS: {passed} update and release gates.");
                return 0;
            }
            if (args is ["--installer-family-checks"] or ["--installer-family-checks", "--screenshots"])
            {
                HubInstallationChecks.RunAsync(Check).GetAwaiter().GetResult();
                AppBuilder.Configure<DegenHub.App.App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                    .WithInterFont().SetupWithoutStarting();
                HubInstallationChecks.RunUi(Check, args.Contains("--screenshots"));
                Console.WriteLine($"PASS: {passed} isolated installer checks.");
                return 0;
            }
            if (args.Contains("--instance-checks")) { InstanceChecks.RunAsync(Check).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--experience-checks")) { RunExperienceChecks(); Console.WriteLine($"PASS: {passed} file and preference checks."); return 0; }
            if (args.Contains("--startup-tray-checks")) { RunExperienceChecks(); RunUi(false, false); Console.WriteLine($"PASS: {passed} headless checks."); return 0; }
            RunAsync().GetAwaiter().GetResult();
            SelfUpdateChecks.RunAsync(Check).GetAwaiter().GetResult();
            SelfUpdateInstallerChecks.RunAsync(Check).GetAwaiter().GetResult();
            HubInstallationChecks.RunAsync(Check).GetAwaiter().GetResult();
            PortableRecoveryChecks.RunAsync(Check).GetAwaiter().GetResult();
            PortableRecoveryChecks.RunRecovery(Check);
            ReleaseSigningChecks.Run(Check);
            ManagementChecks.RunAsync(Check).GetAwaiter().GetResult();
            ManagedLaunchProofChecks.RunAsync(Check).GetAwaiter().GetResult();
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
            RunExperienceChecks();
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
            Check((await store.LoadAsync(default)).Value.Theme == "Studio Gold", "Missing settings uses safe defaults");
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
                Check(recovered.Warning is not null && recovered.Value.Theme == "Studio Gold" && await File.ReadAllTextAsync(path) == corrupt,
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
        Check(vm.Theme == "Studio Gold", "Discard restores saved appearance");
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
    private static void RunExperienceChecks()
    {
        RunPendingSaveChecks();
        var healthyApps = new FixtureRelease();
        var healthyHub = new HealthFixture();
        var health = new MainViewModel(new FixtureInventory(), healthyApps, new MemoryStore(), healthyHub);
        health.InitializeAsync(default).GetAwaiter().GetResult();
        Check(healthyApps.Checks == 0 && healthyHub.Checks == 0, "Default preferences make no startup update requests");
        health.CheckCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        string lastApps = health.ManagedUpdateLastSuccess;
        healthyApps.RateLimited = true;
        health.CheckCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Check(lastApps != "None this session." && health.ManagedUpdateLastSuccess == lastApps && health.ManagedUpdateHealth.Contains("failed"),
            "A limited managed-app request cannot replace the last successful timestamp");
        health.SelfUpdateCheckCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Check(health.HubUpdateLastSuccess != "None this session." && health.HubUpdateLastVerifiedManifest == "None this session.",
            "An up-to-date metadata result is not presented as new package verification");
        healthyHub.Verified = true;
        health.SelfUpdateCheckCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Check(health.HubUpdateLastVerifiedManifest != "None this session." && healthyHub.Downloads == 0,
            "An authenticated manifest updates the trust label without downloading the package");
        RunFreshSetupFileChecks();
        var safe = new WorkspaceState { Page = "Installed", Filter = "Detected", Sort = "Updates first" };
        var json = Encoding.UTF8.GetString(WorkspaceBackupFormat.Export(safe with { Window = new(40, 50, 1000, 700) }));
        Check(WorkspaceBackupFormat.Import(Encoding.UTF8.GetBytes(json)) == safe && !json.Contains("window", StringComparison.OrdinalIgnoreCase),
            "Workspace format exports only enumerated portable view choices");
        foreach (var forbidden in new[] { "startup", "channels", "path", "search", "trust", "page" })
        {
            var invalid = json.Insert(json.Length - 1, ",\"" + forbidden + "\":\"other\"");
            try { WorkspaceBackupFormat.Import(Encoding.UTF8.GetBytes(invalid)); Check(false, "Reject extra or duplicate workspace fields"); }
            catch (InvalidDataException) { Check(true, "Workspace rejects forbidden or duplicate field: " + forbidden); }
        }
        try { WorkspaceBackupFormat.Import(Encoding.UTF8.GetBytes(json + new string(' ', WorkspaceBackupFormat.MaximumBytes))); Check(false, "Reject oversized workspace"); }
        catch (InvalidDataException) { Check(true, "Workspace file is bounded before parsing"); }
        Check(DegenHub.Setup.SetupRecovery.Describe(true, false, false).Contains("did not confirm") &&
            DegenHub.Setup.SetupRecovery.Describe(true, true, false).Contains("registration was not confirmed") &&
            DegenHub.Setup.SetupRecovery.Describe(true, true, true).Contains("optional integration"),
            "Setup distinguishes interrupted file work, committed files awaiting registration, and optional integration");
        const string canonical = """{"format":"family-palette","version":1,"accent":"#12ABEF"}""";
        Check(Encoding.UTF8.GetString(FamilyPaletteFormat.Export("#12abef")) == canonical &&
            FamilyPaletteFormat.Import(Encoding.UTF8.GetBytes(canonical)) == "#12ABEF", "Shared family palette round trips only the canonical accent");
        string bom = "\uFEFF" + canonical;
        string bomAtLimit = bom + new string(' ', FamilyPaletteFormat.MaximumBytes - Encoding.UTF8.GetByteCount(bom));
        Check(FamilyPaletteFormat.Import(Encoding.UTF8.GetBytes(bomAtLimit)) == "#12ABEF", "Optional UTF-8 BOM is supported and counts toward the byte limit");
        foreach (var bad in new[]
        {
            "{", canonical.Replace("family-palette", "other"), canonical.Replace("version\":1", "version\":2"),
            canonical.Replace("#12ABEF", "#１２ABEF"), canonical.Insert(canonical.Length - 1, ",\"mode\":\"Dark\""),
            canonical.Insert(canonical.Length - 1, ",\"accent\":\"#FFFFFF\""), canonical + new string(' ', 4096), bomAtLimit + " "
        })
        {
            try { FamilyPaletteFormat.Import(Encoding.UTF8.GetBytes(bad)); Check(false, "Reject unsupported palette"); }
            catch (InvalidDataException) { Check(true, "Reject malformed, oversized or out-of-scope palette data"); }
        }
        var store = new MemoryStore();
        var vm = new MainViewModel(new FixtureInventory(), new FixtureRelease(), store);
        vm.InitializeAsync(default).GetAwaiter().GetResult();
        vm.Accent = "#abcdef";
        vm.SaveAppearanceCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Check(!vm.IsDirty && store.Value.Accent == "#ABCDEF", "Saving a lowercase valid accent normalizes it without marking the draft dirty");
        vm.Accent = "#EAC75F"; vm.UseCustomAccent = false;
        vm.SaveAppearanceCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        vm.Accent = "#12"; vm.StartInTray = true;
        vm.SaveSettingsCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Check(store.Value.StartInTray && store.Value.Accent == "#EAC75F" && vm.Accent == "#12", "Saving settings preserves an invalid unsaved appearance preview without persisting it");
        vm.Accent = "#12ABEF"; vm.StartInTray = false;
        vm.SaveAppearanceCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Check(store.Value.StartInTray && store.Value.Accent == "#12ABEF" && !vm.StartInTray, "Saving appearance preserves an unsaved Settings draft without persisting it");
        vm.Accent = "#ABCDEF";
        vm.DiscardSettingsCommand.Execute(null);
        Check(vm.StartInTray && vm.Accent == "#ABCDEF", "Discard settings does not discard the current appearance preview");
        vm.StartInTray = false;
        vm.DiscardAppearanceCommand.Execute(null);
        Check(!vm.StartInTray && vm.Accent == "#12ABEF", "Discard appearance does not discard Settings edits");
    }
    private sealed class PendingSaveStore : IPreferencesStore
    {
        public Preferences Value { get; private set; } = new();
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((Value, (string?)null));
        public async Task SaveAsync(Preferences value, CancellationToken token) { await Release.Task.WaitAsync(token); Value = value; }
    }
    private static void RunPendingSaveChecks()
    {
        var store = new PendingSaveStore();
        var vm = new MainViewModel(new FixtureInventory(), new FixtureRelease(), store);
        vm.InitializeAsync(default, checkOnStartup: false).GetAwaiter().GetResult();
        vm.StartInTray = true;
        var save = vm.SaveSettingsCommand.ExecuteAsync(null);
        Check(!save.IsCompleted, "Fixture holds scoped write open");
        vm.StartInTray = false; vm.Accent = "#12ABEF";
        store.Release.SetResult();
        save.GetAwaiter().GetResult();
        Check(store.Value.StartInTray && !vm.StartInTray && vm.Accent == "#12ABEF" && vm.IsDirty, "Scoped save keeps new edits on both pages pending");
    }
    private static void RunFreshSetupFileChecks()
    {
        string parent = Path.Combine(Path.GetTempPath(), "DegenHub-fresh-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parent);
        try
        {
            string destination = Path.Combine(parent, "fresh"), package = Path.Combine(parent, "app.zip");
            Directory.CreateDirectory(destination);
            File.WriteAllText(package, "not a package");
            try
            {
                DegenHub.Windows.HubInstallation.InstallFiles(package, destination, parent, "1.0.0");
                Check(false, "Malformed package is rejected");
            }
            catch (InvalidDataException)
            {
                Check(Directory.Exists(destination) && !Directory.EnumerateFileSystemEntries(destination).Any(), "Malformed fresh Setup leaves the empty target retryable");
            }

            File.Delete(package);
            using (var zip = System.IO.Compression.ZipFile.Open(package, System.IO.Compression.ZipArchiveMode.Create))
                foreach (string name in new[] { "DegenHub.App.exe", "DegenHub.App.dll" })
                    using (var writer = new StreamWriter(zip.CreateEntry(name).Open())) writer.Write("fixture");
            File.WriteAllText(Path.Combine(destination, "notes.txt"), "unchanged");
            try
            {
                DegenHub.Windows.HubInstallation.InstallFiles(package, destination, parent, "1.0.0");
                Check(false, "Nonempty unrelated target is rejected");
            }
            catch (InvalidOperationException)
            {
                Check(File.ReadAllText(Path.Combine(destination, "notes.txt")) == "unchanged" &&
                    Directory.EnumerateFiles(destination).Count() == 1, "Fresh Setup preserves unrelated files");
            }
            File.Delete(Path.Combine(destination, "notes.txt"));
            var lockKey = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(destination.ToUpperInvariant())));
            using var setupLock = new Mutex(true, @"Local\DegenHub.Setup." + lockKey, out bool ownsLock);
            try
            {
                Check(ownsLock && Task.Run(() =>
                {
                    try { HubInstallation.InstallFiles(package, destination, parent, "1.0.0"); return false; }
                    catch (IOException ex) { return ex.Message.Contains("Another Setup", StringComparison.Ordinal); }
                }).GetAwaiter().GetResult() && !Directory.EnumerateFileSystemEntries(destination).Any(),
                    "A second Setup cannot write into the same target while the first holds its lease");
            }
            finally { if (ownsLock) setupLock.ReleaseMutex(); }
            string abandonedStage = Path.Combine(parent, "DegenHub-stage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(abandonedStage);
            File.WriteAllText(Path.Combine(abandonedStage, "partial.txt"), "interrupted fixture");
            DegenHub.Windows.HubInstallation.InstallFiles(package, destination, parent, "1.0.0");
            Check(DegenHub.Windows.HubInstallation.ReadProgramFiles(destination) is { Count: 2 } &&
                Directory.EnumerateDirectories(parent, "DegenHub-stage-*").SequenceEqual([abandonedStage]) &&
                File.ReadAllText(Path.Combine(abandonedStage, "partial.txt")) == "interrupted fixture",
                "Retry after interrupted staging commits app files and manifest without touching an unowned stage");
        }
        finally { Directory.Delete(parent, true); }
    }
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
        var quietAvailability = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReviewQuietUpdates");
        Check(!quietAvailability.IsEnabled && window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReviewUpdateAll").IsEnabled,
            "The rendered quiet action disables zero eligible plans without disabling normal updates");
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
        var quietReview = window.ConfirmQuietUpdateBatchAsync(
            [new(UpdateBatchChecks.Plan(BuiltInCatalog.Applications[1]), ReleaseChannel.Stable)],
            [new("rmpcs", "RMPCS", "Skipped", "Unsupported predecessor")]); Settle();
        var quietWindow = window.OwnedWindows.Single();
        Check(quietWindow.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Cancel" && b.IsDefault) &&
            quietWindow.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Start reviewed quiet updates" && !b.IsEnabled) &&
            quietWindow.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("Unsupported predecessor", StringComparison.Ordinal) == true),
            "Quiet review defaults to cancel and shows skipped reasons before any approval");
        quietWindow.Close(false); Settle();
        Check(quietReview.IsCompletedSuccessfully && !quietReview.Result, "Closing quiet review grants no consent");
        vm.Page = "Downloads"; Settle();
        var receipt = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CopyUpdateReceipt");
        Check(!receipt.IsEnabled, "An empty receipt is not copyable");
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
        RunExperienceUi();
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
    private static void RunExperienceUi()
    {
        void Settle() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var hubFixture = new HealthFixture();
        var appFixture = new FixtureRelease();
        var vm = new MainViewModel(new FixtureInventory(), appFixture, new MemoryStore(), hubFixture);
        var window = new MainWindow(vm); window.Show(); Settle();
        vm.Page = "Settings"; Settle();
        var hubLink = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Open DegenHub updates");
        hubLink.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        Check(vm.Page == "Updates" &&
            window.GetVisualDescendants().OfType<Control>().Any(c => c.Name == "ManagedAppUpdates") &&
            window.GetVisualDescendants().OfType<Control>().Any(c => c.Name == "HubUpdates") &&
            window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Check DegenHub updates"),
            "Settings opens a hub update section separate from managed app updates");
        vm.Page = "Help"; Settle();
        var help = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "HelpSearch");
        help.Text = "diagnostics credentials"; Settle();
        var helpResults = window.GetVisualDescendants().OfType<StackPanel>().Single(t => t.Name == "HelpSearchResults");
        Check(helpResults.Children.Count(c => c.IsVisible) == 1, "Help searches actionable topic headings and descriptions");
        var diagnostic = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "HelpDiagnostics");
        diagnostic.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        var dialog = window.OwnedWindows.Single();
        var preview = dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportPreview");
        Check(preview.IsReadOnly && preview.Text?.Contains("AppData", StringComparison.OrdinalIgnoreCase) == false,
            "Help opens the existing redacted diagnostics preview without uploading");
        dialog.Close(); Settle();
        vm.Page = "About"; Settle();
        window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AboutSearch").Text = "GPL";
        Settle();
        Check(window.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "AboutSearchResults").Children.Count(c => c.IsVisible) == 1,
            "About searches the version, licenses and privacy topics");
        vm.Page = "Themes"; Settle();
        var export = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ExportFamilyPalette");
        export.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        var palette = window.OwnedWindows.Single();
        Check(palette.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportPreview").Text ==
            """{"format":"family-palette","version":1,"accent":"#EAC75F"}""", "Themes previews just the interoperable accent before Copy or Save file");
        palette.Close(); Settle();
        vm.Page = "Updates"; Settle();
        Check(window.GetVisualDescendants().OfType<Control>().Any(c => c.Name == "UpdateHealth") &&
            vm.ManagedUpdateLastSuccess == "None this session." && vm.HubUpdateLastSuccess == "None this session.",
            "Update Health renders scopes without initiating an unapproved startup network check");
        var retryApps = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Retry managed app checks");
        Check(ReferenceEquals(retryApps.Command, vm.CheckCommand) && retryApps.Command.CanExecute(null), "Managed retry is wired to the managed check command");
        retryApps.Command!.Execute(null); Settle();
        Check(vm.ManagedUpdateLastSuccess.Contains("All managed catalog apps") && vm.HubUpdateLastSuccess == "None this session.",
            "Retry updates only the chosen metadata scope");
        int managedCalls = appFixture.Checks;
        var retryHub = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Retry DegenHub check");
        Check(ReferenceEquals(retryHub.Command, vm.SelfUpdateCheckCommand) && retryHub.Command.CanExecute(null), "Hub retry is wired to the hub check command");
        retryHub.Command!.Execute(null); Settle();
        Check(appFixture.Checks == managedCalls && hubFixture.Checks == 1 && hubFixture.Downloads == 0 &&
            vm.HubUpdateLastSuccess != "None this session." && vm.HubUpdateLastVerifiedManifest == "None this session.",
            "Hub retry checks only DegenHub metadata and never installs or downloads");
        vm.Page = "Settings"; Settle();
        var workspaceBackup = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "WorkspaceBackup");
        workspaceBackup.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        var backupDialog = window.OwnedWindows.Single();
        var backupText = backupDialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportPreview").Text!;
        Check(WorkspaceBackupFormat.Import(Encoding.UTF8.GetBytes(backupText)).Page == "Updates",
            "Workspace backup previews the prior page instead of the Settings export location");
        backupDialog.Close(); Settle();
        vm.StartInTray = true; vm.Search = "local private search";
        WorkspaceState restore = new() { Page = "Installed", Filter = "Detected", Sort = "Updates first" };
        var cancelled = window.PreviewWorkspaceRestoreAsync(restore); Settle();
        window.OwnedWindows.Single().Close(false); Settle();
        Check(cancelled.IsCompletedSuccessfully && vm.Page == "Settings" && vm.StartInTray,
            "Cancel leaves workspace and preference draft untouched");
        var accepted = window.PreviewWorkspaceRestoreAsync(restore); Settle();
        window.OwnedWindows.Single().GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Apply view")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        Check(accepted.IsCompletedSuccessfully && vm.Page == "Installed" && vm.Filter == "Detected" && vm.Sort == "Updates first" &&
            vm.StartInTray && !vm.SavedStartInTray && vm.Search == "local private search",
            "Explicit workspace Apply changes only whitelisted view fields");
        vm.DiscardSettingsCommand.Execute(null); Settle();
        window.RequestExit(); Settle();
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
        Check(headers.Contains("Hide DegenHub") && headers.Contains("Settings"), "Visible DegenHub has Hide and Settings in its tray menu");
        Check(headers.Contains("Launch Rusty's PC Toolkit"), "Tray offers detected installed-app shortcut");
        window.Close(); Settle();
        Check(!window.IsVisible && !host.Disposed, "Saved close-to-tray hides the window while retaining its tray host");
        Check(host.Menu.Items.OfType<NativeMenuItem>().Any(i => i.Header?.ToString() == "Open DegenHub"), "Hidden DegenHub has Open in its tray menu");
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

        Check(WindowsStartup.IsSignInLaunch(["--windows-startup"]) && !WindowsStartup.IsSignInLaunch([]) &&
            !WindowsStartup.IsSignInLaunch(["--windows-startup", "--setup-apps", "lootdrop"]),
            "The explicit sign-in command cannot carry setup requests");
        Check(WindowsStartup.IsManualTrayLaunch(["--tray"]) && !WindowsStartup.IsManualTrayLaunch([]) &&
            !WindowsStartup.IsManualTrayLaunch(["--tray", "--setup-apps", "lootdrop"]) && !WindowsStartup.IsManualTrayLaunch(["--windows-startup", "--tray"]),
            "The standalone manual-tray shortcut does not affect normal launch or combine with sign-in or setup arguments");
        Check(WindowsStartup.Command(@"C:\Program Files\DegenHub\DegenHub.App.exe") ==
            "\"C:\\Program Files\\DegenHub\\DegenHub.App.exe\" --windows-startup", "The sign-in registration quotes paths with spaces and never hardcodes the tray preference");

        var signInVm = new MainViewModel(new FixtureInventory(), new FixtureRelease(), new MemoryStore { Value = new() { TrayEnabled = true } });
        var signInWindow = new MainWindow(signInVm, startInTray: true);
        var signInTray = new FixtureTray();
        using var signInController = new TrayController(signInVm, signInWindow, () => signInTray);
        signInWindow.Show(); Settle();
        Check(!signInWindow.IsVisible && signInWindow.IsTrayAvailable, "Explicit manual tray mode works with the saved Start in tray setting off");
        signInTray.Open(); Settle();
        Check(signInWindow.IsVisible, "The first tray click opens a tray-launched hub");
        signInWindow.RequestExit(); Settle();
        var signInFallback = new MainWindow(new MainViewModel(new FixtureInventory(), new FixtureRelease(),
            new MemoryStore { Value = new() { StartInTray = true } }));
        using var fallbackController = new TrayController((MainViewModel)signInFallback.DataContext!, signInFallback, () => new FixtureTray());
        signInFallback.Show(); Settle();
        Check(signInFallback.IsVisible, "Saved Start in tray stays visible if the user has not enabled the system tray");
        signInFallback.RequestExit(); Settle();

        var registration = new FixtureStartup();
        var prefs = new MemoryStore { Value = new() { TrayEnabled = true } };
        var settingsVm = new MainViewModel(new FixtureInventory(), new FixtureRelease(), prefs);
        var settingsWindow = new MainWindow(settingsVm, startup: registration);
        settingsWindow.Show(); Settle(); settingsVm.Page = "Settings"; Settle();
        var controls = settingsWindow.GetVisualDescendants().ToArray();
        var startOption = controls.OfType<CheckBox>().Single(x => x.Name == "StartWithWindows");
        var trayOption = controls.OfType<CheckBox>().Single(x => Avalonia.Automation.AutomationProperties.GetName(x) == "Start in tray");
        var applyStartup = controls.OfType<Button>().Single(x => x.Name == "ApplyStartupOptions");
        Check(settingsWindow.IsVisible && registration.Writes == 0 && !startOption.IsChecked.GetValueOrDefault() &&
            trayOption.IsEnabled && !applyStartup.IsEnabled, "Default launch is visible and Start in tray is selectable without registering Windows startup");
        trayOption.IsChecked = true; settingsVm.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult(); Settle();
        Check(prefs.Value.StartInTray && registration.Writes == 0 && !registration.Read(), "Saving Start in tray does not register Windows startup");
        var launchVm = new MainViewModel(new FixtureInventory(), new FixtureRelease(), prefs);
        var launch = new MainWindow(launchVm, startup: registration);
        using var savedLaunchTray = new TrayController(launchVm, launch, () => new FixtureTray());
        launch.Show(); Settle();
        Check(launch.IsTrayAvailable && !launch.IsVisible && !registration.Read(), "A normal fresh launch follows saved Start in tray even with Windows startup off");
        launch.RouteActivationAsync([]).GetAwaiter().GetResult(); Settle();
        Check(launch.IsVisible, "A normal duplicate launch reveals the hub even when Start in tray is saved");
        launch.RequestExit(); Settle();
        startOption.IsChecked = true; Settle();
        Check(registration.Writes == 0 && applyStartup.IsEnabled, "Windows startup remains opt-in before Apply");
        applyStartup.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Check(registration.Writes == 1 && registration.Read() && prefs.Value.StartInTray, "Applying Windows startup leaves the saved Start in tray preference unchanged");
        settingsWindow.RequestExit(); Settle();
    }
    private sealed class FixtureStartup : IWindowsStartup
    {
        private bool state;
        public int Writes { get; private set; }
        public bool Read() => state;
        public void Save(bool enabled) { Writes++; state = enabled; }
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
        public int Checks { get; private set; }
        public bool RateLimited { get; set; }
        public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken cancellationToken)
        {
            Checks++;
            return Task.FromResult(RateLimited ? new ReleaseResult(null, "Fixture rate limit") { MetadataAvailable = false } :
                new ReleaseResult(new("v1.0.0", V("1.0.0"), false, DateTimeOffset.UnixEpoch, 1024, "Fixture notes"), "Fixture"));
        }
    }
    private sealed class HealthFixture : ISelfUpdateService
    {
        public int Checks { get; private set; }
        public int Downloads { get; private set; }
        public bool Verified { get; set; }
        public Task<SelfUpdateResult> CheckAsync(ReleaseChannel channel, CancellationToken token)
        {
            Checks++;
            return Task.FromResult(new SelfUpdateResult("Fixture", "1.0.0", Verified, Verified) { MetadataCheckSucceeded = true });
        }
        public Task<VerifiedUpdatePackage> DownloadAsync(CancellationToken token) { Downloads++; throw new InvalidOperationException("No downloads in this fixture."); }
    }
    private sealed class MemoryStore : IPreferencesStore
    {
        public Preferences Value { get; set; } = new();
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken cancellationToken) => Task.FromResult((Value, (string?)null));
        public Task SaveAsync(Preferences preferences, CancellationToken cancellationToken) { Value = preferences.Validate(); return Task.CompletedTask; }
    }
}
