using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using DegenHub.Core;
using DegenHub.Infrastructure;
using DegenHub.Windows;
namespace DegenHub.Tests;

internal static class ManagementChecks
{
    private static AppVersion V(string text) => AppVersion.TryParse(text, out var v) ? v! : throw new Exception();
    public static async Task RunAvailabilityAsync(Action<bool, string> check)
    {
        var app = BuiltInCatalog.Applications[2];
        var release = UpdateBatchChecks.Plan(app).Release!;
        var installed = new DetectedInstallation(app.Id, "0.9.0", @"C:\fixture\RustyLlama.exe", "Fixture", "Fixture");
        var inventory = new Inventory { Value = [installed] };
        var runner = new Runner();
        var lookup = new Lookup(release);
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-availability-" + Guid.NewGuid().ToString("N"));
        using var http = new HttpClient(new Handler([], [], []));
        var service = new WindowsAppManagement(inventory, lookup, new ManagedPackageDownload(http, root), runner, new OperationHistoryStore(root));
        var progress = new Progress<ManagementProgress>();
        lookup.NoRelease = true;
        try { await service.PrepareAsync(app, AppAction.Update, ReleaseChannel.Stable, progress, default); check(false, "Missing metadata prepares no plan"); }
        catch (UpdateReleaseUnavailableException ex)
        { check(ex.Installation == installed && runner.Calls == 0, "Ordinary release absence keeps the checked inventory snapshot without executing"); }
        lookup.NoRelease = false;
        lookup.LookupFailure = new HttpRequestException("fixture", null, HttpStatusCode.ServiceUnavailable);
        try { await service.PrepareAsync(app, AppAction.Update, ReleaseChannel.Stable, progress, default); check(false, "Server unavailable prepares no plan"); }
        catch (UpdateReleaseUnavailableException ex)
        { check(ex.Installation == installed && runner.Calls == 0, "Transient release server failure is an ordinary preparation skip"); }
        lookup.LookupFailure = new InvalidDataException("fixture");
        try { await service.PrepareAsync(app, AppAction.Update, ReleaseChannel.Stable, progress, default); check(false, "Invalid discovery is not a skip"); }
        catch (InvalidDataException)
        { check(runner.Calls == 0, "Malformed discovery remains a hard failure"); }
        lookup.LookupFailure = null;
        check(!Directory.Exists(root), "Preparing release skips did not create a package or a journal");
    }
    public static async Task RunAsync(Action<bool, string> check)
    {
        await RunAvailabilityAsync(check);
        var app = BuiltInCatalog.Applications[2]; byte[] payload = "Not an executable: safe fixture"u8.ToArray();
        var asset = new ReleaseAsset(PackagePolicy.InstallerName(app, V("1.0.0")), "", payload.Length, Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant());
        asset = asset with { Url = $"https://github.com/{app.Repository}/releases/download/v1.0.0/{asset.Name}" };
        var release = new ReleaseInfo("v1.0.0", V("1.0.0"), false, DateTimeOffset.UnixEpoch, payload.Length, "fixture", asset);
        var installed = new DetectedInstallation(app.Id, "0.9.0", @"C:\fixture\RustyLlama.exe", "Fixture", "Fixture");
        check(PackagePolicy.TryInstalledVersion("1.2.3.0", out var parsed) && parsed!.CompareTo(V("1.2.3")) == 0, "Normalize zero Windows version revision");
        check(!PackagePolicy.TryInstalledVersion("1.2.3.4", out _), "Reject ambiguous nonzero version revision");
        void Block(Action action, string name)
        {
            try { action(); check(false, name); }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { check(true, name); }
        }
        Block(() => PackagePolicy.Validate(app, release with { Installer = asset with { Url = "https://evil.invalid/x.exe" } }), "Block substituted installer origin");
        Block(() => PackagePolicy.Validate(app, release with { Installer = asset with { Sha256 = "bad" } }), "Require full release SHA-256");
        Block(() => PackagePolicy.ValidateOperation(AppAction.Update, installed with { Version = "2.0.0" }, release), "Block downgrade");
        Block(() => PackagePolicy.ValidateOperation(AppAction.Repair, installed, release), "Repair cannot upgrade to a different version");
        Block(() => PackagePolicy.ValidateOperation(AppAction.Launch, installed, release), "Launch cannot execute a supplied release installer");
        Block(() => PackagePolicy.ValidateOperation(AppAction.Launch, installed with { ExecutablePresent = false }, null), "Missing executable requires repair");
        check(!ManagedPackageDownload.Allowed(new Uri("https://github.com.attacker.invalid/remicks/RustyLlama/releases/download/x"), app.Repository) &&
            !ManagedPackageDownload.Allowed(new Uri("http://release-assets.githubusercontent.com/x"), app.Repository), "Reject lookalike or insecure download redirects");
        var json = JsonSerializer.SerializeToUtf8Bytes(new[] { new { tag_name = release.Tag, draft = false, prerelease = false,
            assets = new[] { new { name = asset.Name, state = "uploaded", size = asset.Size, digest = "sha256:" + asset.Sha256, browser_download_url = asset.Url } } } });
        check(GitHubReleaseDiscovery.Parse(json, app, ReleaseChannel.Stable).Release?.Installer == asset, "Parse exact official uploaded installer metadata");
        string root = Path.Combine(Path.GetTempPath(), "DegenHub-management-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var sums = System.Text.Encoding.UTF8.GetBytes(asset.Sha256 + "  " + asset.Name + "\n");
            var signature = System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String(signer.SignData(FamilyReleaseSignatures.Payload(app, release.Tag, sums), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
            using var client = new HttpClient(new Handler(payload, sums, signature));
            var downloader = new ManagedPackageDownload(client, root, publisherKeys: new Dictionary<string, string> { [app.Id] = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo()) });
            var progress = new Progress<ManagementProgress>();
            string path = await downloader.DownloadAsync(app, release, progress, default);
            check(File.ReadAllBytes(path).SequenceEqual(payload), "Download validates fixture size and digest"); File.Delete(path); Directory.Delete(Path.GetDirectoryName(path)!);
            try { await downloader.DownloadAsync(app, release with { Installer = asset with { Sha256 = new string('0', 64) } }, progress, default); check(false, "Reject corrupt installer"); }
            catch (InvalidDataException) { check(true, "Reject corrupt installer before execution"); }
            check(!Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Any(), "Failed integrity check removes staged payload");
            var inventory = new Inventory(); var runner = new Runner(); var lookup = new Lookup(release);
            var journal = new OperationHistoryStore(Path.Combine(root, "History"));
            var service = new WindowsAppManagement(inventory, lookup, downloader, runner, journal);
            var plan = await service.PrepareAsync(app, AppAction.Install, ReleaseChannel.Stable, progress, default);
            var cancelled = await service.ExecuteAsync(plan, new Consent(false), progress, default);
            check(!cancelled.Completed && runner.Calls == 0, "Declined consent never starts a process");
            var result = await service.ExecuteAsync(plan, new Consent(true), progress, default);
            check(runner.Calls == 1 && !result.Completed, "Native zero exit without expected inventory is not reported as success");
            var unfinished = (await service.ReadActivityAsync(default)).Single(e => !e.IsFinal);
            check(unfinished.Stage == OperationStage.NeedsReview, "Unconfirmed native outcome persists as needing review");
            var restarted = new WindowsAppManagement(inventory, lookup, downloader, runner, new OperationHistoryStore(Path.Combine(root, "History")));
            try { await restarted.ExecuteAsync(plan, new Consent(true), progress, default); check(false, "Interrupted operation replay"); }
            catch (InvalidOperationException) { check(runner.Calls == 1, "Reloaded unfinished history blocks execution without replaying setup"); }
            runner.Running = true;
            try { await restarted.ReviewInterruptedAsync(unfinished.Id, default); check(false, "Review while process running"); }
            catch (InvalidOperationException) { check(true, "Native setup or running app blocks recovery acknowledgment"); }
            runner.Running = false;
            await service.ReviewInterruptedAsync(unfinished.Id, default);
            check((await restarted.ReadActivityAsync(default)).Single(e => e.Id == unfinished.Id).Stage == OperationStage.Reviewed && runner.Calls == 1,
                "Recovery records reviewed, never invents success or starts a program");
            inventory.Value = [installed];
            try { await service.ExecuteAsync(plan, new Consent(true), progress, default); check(false, "Stale install plan"); }
            catch (InvalidOperationException) { check(runner.Calls == 1, "Changed installation invalidates old execution plan"); }
            runner.Running = true;
            var update = await service.PrepareAsync(app, AppAction.Update, ReleaseChannel.Stable, progress, default);
            try { await service.ExecuteAsync(update, new Consent(true), progress, default); check(false, "Running app conflict"); }
            catch (InvalidOperationException) { check(runner.Calls == 1, "Running application blocks modification without termination"); }
            var command = WindowsAppManagement.Command(new(app, AppAction.Uninstall, installed, null, "Fixture"), null);
            check(command.Path == installed.Path && command.Arguments.SequenceEqual(new[] { "--uninstall" }), "RustyLlama uninstall uses interactive registered program");
            var msi = BuiltInCatalog.Applications[0];
            command = WindowsAppManagement.Command(new(msi, AppAction.Uninstall, installed with { AppId = msi.Id, ProductCode = "{11111111-2222-3333-4444-555555555555}" }, null, "Fixture"), null);
            check(command.Elevate && command.Arguments[0] == "/x" && command.Arguments[^1] == "/norestart", "MSI uninstall uses fixed Windows command and validated product code");
            runner.Running = false;
            runner.OnRun = () => {
                using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "History", "operations.json")));
                check(document.RootElement.GetProperty("Entries").EnumerateArray().Any(e => e.GetProperty("Stage").GetInt32() == (int)OperationStage.StartingNative),
                    "Starting-native boundary is durable before the process runner is called");
                inventory.Value = [installed with { Version = "1.0.0" }];
            };
            result = await service.ExecuteAsync(update, new Consent(true), progress, default);
            check(result.Completed, "Update succeeds only when expected target version is detected");
            var repair = await service.PrepareAsync(app, AppAction.Repair, ReleaseChannel.Stable, progress, default);
            check(lookup.ExactLookups == 1 && repair.Release?.Version.CompareTo(V("1.0.0")) == 0, "Repair requests exact installed release rather than latest channel");
            result = await service.ExecuteAsync(repair, new Consent(true), progress, default);
            check(result.Completed, "Exact-version repair verifies resulting registration");
            var executable = Path.Combine(root, app.Executable); await File.WriteAllBytesAsync(executable, payload);
            inventory.Value = [installed with { Version = "1.0.0", Path = executable }]; runner.OnRun = null;
            var launch = await service.PrepareAsync(app, AppAction.Launch, ReleaseChannel.Stable, progress, default);
            int beforeDecline = runner.Calls;
            var fallback = new Consent(false);
            var refused = await service.ExecuteAsync(launch, fallback, progress, default);
            check(!refused.Completed && runner.Calls == beforeDecline && fallback.LastDetails?.Contains("not its installer") == true,
                "Unknown local app still requires consent with Launch-specific copy");
            result = await service.ExecuteAsync(launch, new Consent(true), progress, default);
            check(result.Completed && !runner.LastWait, "Launch starts validated local executable without waiting for app exit");
            check(!WindowsAppManagement.Command(launch, null).Elevate, "Launch runs as the user and leaves elevation to the app's own manifest");
            runner.ExitCode = NativeRunner.ElevationDeclined;
            result = await service.ExecuteAsync(launch, new Consent(true), progress, default);
            check(!result.Completed && (await service.ReadActivityAsync(default)).All(e => e.IsFinal), "Declining the Windows permission prompt cancels cleanly without blocking later operations");
            runner.ExitCode = 0;
            var inno = BuiltInCatalog.Applications.Single(a => a.Id == "lootdrop");
            check(WindowsAppManagement.IsCancelCode(inno, 2) && WindowsAppManagement.IsCancelCode(inno, 1602) && !WindowsAppManagement.IsCancelCode(inno, 5) && !WindowsAppManagement.IsCancelCode(app with { Installer = InstallerFamily.MsiBootstrapper }, 2) &&
                WindowsAppManagement.IsCancelCode(app, 1602), "Inno Setup's early-cancel code and the custom setups' 1602 are treated as cancels, not failures needing review");
            var lootFolder = Path.Combine(root, "LootDrop");
            var loot = new DetectedInstallation("lootdrop", "0.8.4", Path.Combine(lootFolder, "LootDrop.exe"), "Current user", "Fixture");
            command = WindowsAppManagement.Command(new(inno, AppAction.Uninstall, loot, null, "Fixture"), null);
            check(inno.Installer == InstallerFamily.Custom && inno.InstallerIdentity == "LootDrop" && command.Path == loot.Path && command.Arguments.SequenceEqual(new[] { "--uninstall" }) && !command.Elevate,
                "LootDrop installed by its new setup uninstalls through LootDrop.exe --uninstall");
            command = WindowsAppManagement.Command(new(inno, AppAction.Uninstall, loot with { Version = "0.8.3", Uninstaller = Path.Combine(lootFolder, "unins000.exe") }, null, "Fixture"), null);
            check(command.Path == Path.Combine(lootFolder, "unins000.exe") && command.Arguments.Count == 0, "LootDrop still installed by Inno Setup uninstalls through its validated uninsNNN.exe");
            try { WindowsAppManagement.Command(new(inno, AppAction.Uninstall, loot with { Uninstaller = Path.Combine(root, "elsewhere", "unins000.exe") }, null, "Fixture"), null); check(false, "Foreign Inno uninstaller"); }
            catch (InvalidDataException) { check(true, "An Inno uninstaller outside LootDrop's folder is refused"); }
            var remove = await service.PrepareAsync(app, AppAction.Uninstall, ReleaseChannel.Stable, progress, default);
            runner.OnRun = () => inventory.Value = [];
            result = await service.ExecuteAsync(remove, new Consent(true), progress, default);
            check(result.Completed && runner.LastWait && File.Exists(executable), "Uninstall waits and verifies removal; hub never deletes app data or installed files itself");
            var failing = new WindowsAppManagement(inventory, lookup, downloader, runner, new UnwritableHistory());
            int before = runner.Calls;
            try { await failing.ExecuteAsync(plan, new Consent(true), progress, default); check(false, "Unwritable journal"); }
            catch (IOException) { check(runner.Calls == before, "History write failure blocks execution before a program starts"); }
            runner.OnRun = null; runner.ExitCode = 3010;
            result = await service.ExecuteAsync(plan, new Consent(true), progress, default);
            var reboot = (await service.ReadActivityAsync(default)).Single(e => !e.IsFinal);
            check(!result.Completed && result.RestartRequired && reboot.RestartRequired && reboot.ExitCode == 3010,
                "Reboot-required unconfirmed setup retains native outcome for recovery");
            ReleaseInfo Legacy(AppDefinition target, string version)
            {
                var name = PackagePolicy.InstallerName(target, V(version));
                return new("v" + version, V(version), false, DateTimeOffset.UnixEpoch, payload.Length, "fixture",
                    new(name, $"https://github.com/{target.Repository}/releases/download/v{version}/{name}", payload.Length, asset.Sha256));
            }
            var legacyInventory = new Inventory();
            var legacy = new WindowsAppManagement(legacyInventory, new Lookup(Legacy(app, "0.3.4")), downloader, runner, new OperationHistoryStore(Path.Combine(root, "History-legacy")));
            try { await legacy.PrepareAsync(app, AppAction.Install, ReleaseChannel.Stable, progress, default); check(false, "Unsigned fresh install"); }
            catch (InvalidOperationException ex) { check(ex.Message.Contains("won't install"), "A fresh install never uses a release from before the app signed its releases"); }
            legacyInventory.Value = [installed with { Version = "0.3.3" }];
            try { await legacy.PrepareAsync(app, AppAction.Update, ReleaseChannel.Stable, progress, default); check(false, "Unsigned update"); }
            catch (InvalidOperationException ex) { check(ex.Message.Contains("won't update"), "An update never moves to a release from before the app signed its releases"); }
            legacyInventory.Value = [installed with { Version = "0.3.4" }];
            var oldRepair = await legacy.PrepareAsync(app, AppAction.Repair, ReleaseChannel.Stable, progress, default);
            int callsBefore = runner.Calls; var warned = new Consent(false);
            var declined = await legacy.ExecuteAsync(oldRepair, warned, progress, default);
            check(!declined.Completed && runner.Calls == callsBefore && warned.LastDetails?.StartsWith("WARNING: this installer is not publisher-signed", StringComparison.Ordinal) == true,
                "Repairing an installed pre-signing version leads its confirmation with a plain unsigned warning");
            var rmpcs = BuiltInCatalog.Applications.Single(a => a.Id == "rmpcs");
            var elevatedInventory = new Inventory { Value = [installed with { AppId = rmpcs.Id, Version = "1.0.8", Path = @"C:\fixture\RMPCS.exe" }] };
            var elevated = new WindowsAppManagement(elevatedInventory, new Lookup(Legacy(rmpcs, "1.0.8")), downloader, runner, new OperationHistoryStore(Path.Combine(root, "History-legacy")));
            try { await elevated.PrepareAsync(rmpcs, AppAction.Repair, ReleaseChannel.Stable, progress, default); check(false, "Unsigned elevated repair"); }
            catch (InvalidOperationException ex) { check(ex.Message.Contains("administrator") && runner.Calls == callsBefore, "An unsigned installer that runs as administrator is refused, even for repair"); }
            try { await elevated.ExecuteAsync(new(rmpcs, AppAction.Repair, elevatedInventory.Value[0], Legacy(rmpcs, "1.0.8"), "Fixture"), new Consent(true), progress, default); check(false, "Unsigned elevated execution"); }
            catch (InvalidDataException) { check(runner.Calls == callsBefore, "Execution also refuses an unsigned elevated installer before downloading or asking"); }
            var quietRelease = Legacy(app, "1.0.3");
            var quietInstalled = installed with { Version = "1.0.2", Path = executable, Scope = "Current user" };
            var quietInventory = new Inventory { Value = [quietInstalled] };
            var quietRunner = new Runner();
            var quietPlan = new ManagementPlan(app, AppAction.Update, quietInstalled, quietRelease, "Fixture");
            var quietSums = System.Text.Encoding.UTF8.GetBytes(quietRelease.Installer!.Sha256 + "  " + quietRelease.Installer.Name + "\n");
            var quietSignature = System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String(signer.SignData(FamilyReleaseSignatures.Payload(app, quietRelease.Tag, quietSums), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
            var keys = new Dictionary<string, string> { [app.Id] = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo()) };
            using var quietClient = new HttpClient(new Handler(payload, quietSums, quietSignature));
            var quietService = new WindowsAppManagement(quietInventory, new Lookup(quietRelease),
                new ManagedPackageDownload(quietClient, root, publisherKeys: keys), quietRunner, new OperationHistoryStore(Path.Combine(root, "Quiet")));
            foreach (var blocked in new[] {
                quietPlan with { Action = AppAction.Install }, quietPlan with { Action = AppAction.Repair }, quietPlan with { Installation = null },
                quietPlan with { Installation = quietInstalled with { Version = "1.0.1" } },
                quietPlan with { Installation = quietInstalled with { IsLegacyInstaller = true } },
                quietPlan with { Release = Legacy(app, "1.0.4") }, quietPlan with { Release = quietRelease with { Prerelease = true } } })
                check((await quietService.ExecuteReviewedQuietUpdateAsync(blocked, progress, default)).Skipped && quietRunner.Calls == 0,
                    "Quiet mode refuses unsupported actions, missing/legacy install or unreviewed release pair without running anything");
            var rmpcsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Degenerates Inc", "RMPCS", rmpcs.Executable);
            var rmpcsSource = new DetectedInstallation(rmpcs.Id, "2.0.3", rmpcsPath, "Machine / MSI", "Fixture", "{71B155E9-51B8-4C5E-A090-2D11A61F4F3F}");
            var rmpcsPlan = new ManagementPlan(rmpcs, AppAction.Update, rmpcsSource, Legacy(rmpcs, "2.0.4"), "Fixture");
            check(quietService.QuietUpdateBlock(rmpcsPlan) is null &&
                quietService.QuietUpdateBlock(rmpcsPlan with { Installation = rmpcsSource with { ProductCode = Guid.NewGuid().ToString("B") } }) is not null &&
                quietService.QuietUpdateBlock(rmpcsPlan with { Installation = rmpcsSource with { Path = Path.Combine(root, rmpcs.Executable) } }) is not null,
                "RMPCS quiet eligibility requires the exact predecessor MSI ProductCode and protected standard location");
            var lootSource = loot with { Version = "1.0.2" };
            var lootQuiet = new ManagementPlan(inno, AppAction.Update, lootSource, Legacy(inno, "1.0.4"), "Fixture");
            check(quietService.QuietUpdateBlock(lootQuiet) is null &&
                quietService.QuietUpdateBlock(lootQuiet with { Release = Legacy(inno, "1.0.3") }) is not null &&
                quietService.QuietUpdateBlock(lootQuiet with { Installation = lootSource with { Version = "1.0.3" } }) is not null,
                "LootDrop quiet mode accepts only the reviewed 1.0.2 to 1.0.4 pair");
            quietRunner.Running = true;
            check((await quietService.ExecuteReviewedQuietUpdateAsync(quietPlan, progress, default)).Skipped && quietRunner.Calls == 0, "Quiet mode skips a running app without killing it");
            quietRunner.Running = false; quietRunner.ExitCode = 1618;
            check((await quietService.ExecuteReviewedQuietUpdateAsync(quietPlan, progress, default)).Skipped && quietRunner.Calls == 1,
                "Quiet native busy status is skipped without falling back to setup");
            check(quietRunner.LastWait && quietRunner.LastCommand is { Elevate: false } q &&
                q.Arguments.SequenceEqual(new[] { "--quiet-update-only", "--expected-install-dir", root, "--expected-installed-version", "1.0.2" }),
                "Quiet trusted runner receives only exact identity arguments and never relaunches");
            using var wrongTagClient = new HttpClient(new Handler(payload, quietSums, signature));
            var wrongTag = new WindowsAppManagement(quietInventory, new Lookup(quietRelease), new ManagedPackageDownload(wrongTagClient, root, publisherKeys: keys),
                quietRunner, new OperationHistoryStore(Path.Combine(root, "Quiet-wrong-tag")));
            try { await wrongTag.ExecuteReviewedQuietUpdateAsync(quietPlan, progress, default); check(false, "Quiet wrong tag"); }
            catch (InvalidDataException) { check(quietRunner.Calls == 1, "A mismatched publisher signature cannot run in quiet mode"); }
            quietRunner.ExitCode = 3010;
            quietRunner.OnRun = () => quietInventory.Value = [quietInstalled with { Version = "1.0.3" }];
            var quietResult = await quietService.ExecuteReviewedQuietUpdateAsync(quietPlan, progress, default);
            check(quietResult.Completed && quietResult.RestartRequired &&
                (await quietService.ReadActivityAsync(default)).Any(e => e.Stage == OperationStage.Completed && e.ExitCode == 3010 && e.RestartRequired),
                "Quiet success checks installed state and preserves restart metadata");
            check(!ExecutionPolicy.CanExecutePackage, "Interactive beta management does not enable unattended self-update execution");
        }
        finally { foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.Delete(file); foreach (string dir in Directory.EnumerateDirectories(root)) Directory.Delete(dir); Directory.Delete(root); }
    }
    private sealed class Handler(byte[] bytes, byte[] sums, byte[] signature) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = path.EndsWith("SHA256SUMS.txt", StringComparison.Ordinal) ? sums : path.EndsWith("SHA256SUMS.txt.sig", StringComparison.Ordinal) ? signature : bytes;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        }
    }
    private sealed class Inventory : IInstallationInventory
    { public IReadOnlyList<DetectedInstallation> Value = []; public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult(Value, [])); }
    private sealed class Lookup(ReleaseInfo release) : IReleaseLookup
    {
        public int ExactLookups;
        public bool NoRelease;
        public Exception? LookupFailure;
        public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => LookupFailure is { } failure
            ? Task.FromException<ReleaseResult>(failure) : Task.FromResult(new ReleaseResult(NoRelease ? null : release, "Fixture"));
        public Task<ReleaseResult> FindVersionAsync(AppDefinition app, AppVersion version, CancellationToken token) { ExactLookups++; return FindAsync(app, ReleaseChannel.Beta, token); }
    }
    private sealed class Runner : INativeRunner
    { public int Calls; public int ExitCode; public bool Running; public bool LastWait; public NativeCommand? LastCommand; public Action? OnRun; public bool IsRunning(string executable) => Running; public Task<int> RunAsync(NativeCommand command, bool wait) { Calls++; LastWait = wait; LastCommand = command; OnRun?.Invoke(); return Task.FromResult(ExitCode); } }
    private sealed class Consent(bool accept) : IManagementConsent
    { public string? LastDetails { get; private set; } public Task<bool> ConfirmAsync(ManagementPlan plan, string details) { LastDetails = details; return Task.FromResult(accept); } }
    private sealed class UnwritableHistory : IOperationHistoryStore
    {
        public IDisposable AcquireOperationLease() => new MemoryStream();
        public Task<IReadOnlyList<OperationEntry>> ReadAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<OperationEntry>>([]);
        public Task SaveAsync(OperationEntry entry, CancellationToken token) => throw new IOException("Fixture journal cannot be written.");
    }
}
