using System.Diagnostics;
using System.Security.Cryptography;
using DegenHub.Core;
using DegenHub.Infrastructure;

namespace DegenHub.Windows;

public sealed record NativeCommand(string Path, IReadOnlyList<string> Arguments, bool Elevate = false);
public interface INativeRunner { Task<int> RunAsync(NativeCommand command, bool wait); bool IsRunning(string executable); }
public sealed class NativeRunner : INativeRunner
{
    /// <summary>Returned when the user answers No at the Windows permission (UAC) prompt, so nothing started.</summary>
    public const int ElevationDeclined = 1223;
    public async Task<int> RunAsync(NativeCommand command, bool wait)
    {
        var start = new ProcessStartInfo(command.Path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(command.Path)! };
        if (command.Elevate) start.Verb = "runas";
        foreach (var argument in command.Arguments) start.ArgumentList.Add(argument);
        Process? started;
        try { started = Process.Start(start); }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == ElevationDeclined) { return ElevationDeclined; }
        using var process = started ?? throw new IOException("Windows did not start the program.");
        if (!wait) return 0;
        // Native setup owns cancellation and rollback. Never terminate a running installer.
        await process.WaitForExitAsync().ConfigureAwait(false); return process.ExitCode;
    }
    public bool IsRunning(string executable)
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }
}

/// <summary>Interactive, user-confirmed management of the family apps. Nothing here runs unattended.</summary>
public sealed class WindowsAppManagement(IInstallationInventory inventory, IReleaseLookup releases,
    ManagedPackageDownload downloads, INativeRunner runner, IOperationHistoryStore history) : IAppManagement, IManagementActivity, IQuietUpdateManagement
{
    private readonly SemaphoreSlim gate = new(1, 1);
    public async Task<ManagementPlan> PrepareAsync(AppDefinition app, AppAction action, ReleaseChannel channel,
        IProgress<ManagementProgress> progress, CancellationToken token)
    {
        if (!BuiltInCatalog.Applications.Contains(app)) throw new InvalidDataException("Unsupported application.");
        progress.Report(new(app.Name, "Checking installation and official release"));
        var installed = await FindAsync(app, token).ConfigureAwait(false);
        ReleaseInfo? release = null;
        if (action is AppAction.Install or AppAction.Update or AppAction.Repair)
        {
            ReleaseResult found;
            if (action == AppAction.Repair)
            {
                if (!PackagePolicy.TryInstalledVersion(installed?.Version, out var version) || version is null) throw new InvalidOperationException("Cannot repair an unknown version.");
                found = await releases.FindVersionAsync(app, version, token).ConfigureAwait(false);
            }
            else
            {
                try { found = await releases.FindAsync(app, channel, token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (action == AppAction.Update && !token.IsCancellationRequested)
                { throw new UpdateReleaseUnavailableException(installed); }
                catch (HttpRequestException ex) when (action == AppAction.Update &&
                    (ex.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError ||
                     ex.StatusCode is { } status && (int)status is >= 500 and < 600))
                { throw new UpdateReleaseUnavailableException(installed); }
            }
            if (action == AppAction.Update && found.Release is null) throw new UpdateReleaseUnavailableException(installed);
            release = found.Release ?? throw new InvalidOperationException(found.Status);
            PackagePolicy.Validate(app, release);
        }
        PackagePolicy.ValidateOperation(action, installed, release);
        // Refuse a release from before the app signed its releases now, before anything is downloaded or confirmed.
        if (release is not null && !FamilyReleaseSignatures.RequiresSignature(app, release.Version) && !FamilyReleaseSignatures.AllowsUnsigned(app, action))
            throw new InvalidOperationException(FamilyReleaseSignatures.UnsignedRefusal(app, release.Version, action));
        return new(app, action, installed, release, $"{action} {app.Name}");
    }
    // Exact MSI ProductCode verified from both publisher-signed RMPCS v2.0.3 Setup wrappers.
    private static readonly Guid Rmpcs230Product = new("71B155E9-51B8-4C5E-A090-2D11A61F4F3F");
    private static string? ReviewedQuietVersion(string appId) => appId switch
    {
        "lootdrop" => "1.0.4",
        "rustyllama" => "1.0.3",
        "rmpcs" => "2.0.4",
        _ => null
    };

    public string? QuietUpdateBlock(ManagementPlan plan, bool checkRunning = true)
    {
        if (plan.Action != AppAction.Update || !BuiltInCatalog.Applications.Contains(plan.App) ||
            plan.Release is not { Prerelease: false } release || release.Version.Prerelease.Length != 0 ||
            release.Version.ToString() != ReviewedQuietVersion(plan.App.Id))
            return "This exact release does not support quiet updates.";
        PackagePolicy.Validate(plan.App, release);
        if (!FamilyReleaseSignatures.RequiresSignature(plan.App, release.Version))
            return "Quiet updates require a publisher-signed release.";
        if (plan.Installation is not { ExecutablePresent: true } installed || installed.AppId != plan.App.Id ||
            !PackagePolicy.TryInstalledVersion(installed.Version, out var current) || current is null ||
            current.Prerelease.Length != 0 || release.Version.CompareTo(current) <= 0 ||
            !Path.IsPathFullyQualified(installed.Path) || installed.Path.StartsWith(@"\\", StringComparison.Ordinal) ||
            Path.GetFullPath(installed.Path) != installed.Path ||
            !Path.GetFileName(installed.Path).Equals(plan.App.Executable, StringComparison.OrdinalIgnoreCase))
            return "The current installation cannot be matched safely.";
        string previous = plan.App.Id == "rmpcs" ? "2.0.3" : "1.0.2";
        if (current.ToString() != previous)
            return "Quiet mode requires the reviewed preceding installation (" + previous + ").";
        if (plan.App.Id == "rmpcs" ? installed.Scope != "Machine / MSI" || !Guid.TryParseExact(installed.ProductCode, "B", out var product) || product != Rmpcs230Product :
            installed.Scope != "Current user" || installed.IsLegacyInstaller || installed.Uninstaller is not null)
            return "This registration requires the regular interactive updater.";
        if (plan.App.Id == "rmpcs")
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!Path.IsPathFullyQualified(programFiles) || !installed.Path.Equals(
                Path.Combine(programFiles, WindowsInventory.RmpcsVendorFolder, WindowsInventory.RmpcsFolderName, plan.App.Executable), StringComparison.OrdinalIgnoreCase))
                return "Quiet mode needs the standard protected machine installation.";
        }
        else
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(profile) || !installed.Path.StartsWith(Path.TrimEndingDirectorySeparator(profile) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return "Quiet mode needs the registered current-user install inside your Windows profile.";
        }
        if (checkRunning && runner.IsRunning(plan.App.Executable)) return "Close the app before trying a quiet update.";
        return null;
    }

    public Task<ManagementResult> ExecuteAsync(ManagementPlan plan, IManagementConsent consent,
        IProgress<ManagementProgress> progress, CancellationToken token) => ExecuteCoreAsync(plan, consent, progress, token, quiet: false);

    public Task<ManagementResult> ExecuteReviewedQuietUpdateAsync(ManagementPlan plan,
        IProgress<ManagementProgress> progress, CancellationToken token) => ExecuteCoreAsync(plan, null, progress, token, quiet: true);

    private async Task<ManagementResult> ExecuteCoreAsync(ManagementPlan plan, IManagementConsent? consent,
        IProgress<ManagementProgress> progress, CancellationToken token, bool quiet)
    {
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new InvalidOperationException("Another application operation is still active.");
        string? package = null;
        IDisposable? lease = null;
        OperationEntry? entry = null;
        bool nativeMayHaveStarted = false;
        bool recorded = false;
        PublisherCheck publisher = PublisherCheck.Unsigned;
        async Task StageAsync(OperationStage stage, CancellationToken cancellation, string? nativeName = null, int? exitCode = null, bool? restart = null)
        {
            entry = entry! with { Stage = stage, NativeFileName = nativeName ?? entry!.NativeFileName, ExitCode = exitCode ?? entry.ExitCode,
                RestartRequired = restart ?? entry.RestartRequired, UpdatedUtc = DateTimeOffset.UtcNow < entry.UpdatedUtc ? entry.UpdatedUtc : DateTimeOffset.UtcNow };
            await history.SaveAsync(entry, cancellation).ConfigureAwait(false);
        }
        // Recording a failure must never replace the original error, for example when the history file is locked.
        async Task RecordFailureAsync(OperationStage stage)
        {
            if (!recorded) return;
            try { await StageAsync(stage, CancellationToken.None).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException) { }
        }
        async Task<ManagementResult> FinishAsync(ManagementResult result, OperationStage stage, int? exit = null)
        { await StageAsync(stage, CancellationToken.None, exitCode: exit, restart: result.RestartRequired).ConfigureAwait(false); return result; }
        try
        {
            lease = history.AcquireOperationLease();
            if ((await history.ReadAsync(token).ConfigureAwait(false)).Any(e => !e.IsFinal))
                throw new InvalidOperationException("An unfinished operation needs review in Downloads before another program can start.");
            if (!BuiltInCatalog.Applications.Contains(plan.App)) throw new InvalidDataException("Unsupported application.");
            if (quiet && QuietUpdateBlock(plan) is { } blocked) return new(false, false, blocked) { Skipped = true };
            PackagePolicy.ValidateOperation(plan.Action, plan.Installation, plan.Release);
            await RecheckAsync(plan, token, checkRunning: !quiet).ConfigureAwait(false);
            string? previous = PackagePolicy.TryInstalledVersion(plan.Installation?.Version, out var parsed) ? parsed!.ToString() : null;
            var now = DateTimeOffset.UtcNow;
            entry = new(Guid.NewGuid(), plan.App.Id, plan.Action, previous, plan.Action == AppAction.Uninstall ? null : plan.Release?.Version.ToString() ?? previous, now, now, OperationStage.Preparing);
            await history.SaveAsync(entry, token).ConfigureAwait(false);
            recorded = true;
            if (plan.Release is not null)
            {
                PackagePolicy.Validate(plan.App, plan.Release);
                await StageAsync(OperationStage.Downloading, token).ConfigureAwait(false);
                publisher = await downloads.VerifyPublisherAsync(plan.App, plan.Release, progress, token).ConfigureAwait(false);
                if (publisher != PublisherCheck.Signed && !FamilyReleaseSignatures.AllowsUnsigned(plan.App, plan.Action))
                    throw new InvalidDataException(FamilyReleaseSignatures.UnsignedRefusal(plan.App, plan.Release.Version, plan.Action));
                package = await downloads.DownloadAsync(plan.App, plan.Release, progress, token).ConfigureAwait(false);
            }
            if (quiet)
            {
                if (publisher != PublisherCheck.Signed) throw new InvalidDataException("Quiet update requires a verified publisher signature.");
                await StageAsync(OperationStage.QuietReviewAccepted, token).ConfigureAwait(false);
            }
            var command = quiet ? QuietCommand(plan, package!) : Command(plan, package);
            if (plan.Action == AppAction.Launch) progress.Report(new(plan.App.Name, "Checking the installed program"));
            using var launchProof = plan.Action == AppAction.Launch
                ? await Task.Run(() => ManagedLaunchProof.TryAcquireAsync(plan, (version, cancel) => downloads.SignedRmpcsRuntimeDigestAsync(plan.App, version, cancel), token), token).ConfigureAwait(false) : null;
            string details = (publisher == PublisherCheck.Unsigned && plan.Release is not null
                ? $"WARNING: this installer is not publisher-signed. {plan.App.Name} {plan.Release.Version} was published before {plan.App.Name} signed its releases, so nothing proves who published it. Continue only if you trust this exact release.\n\n" : "") +
                $"{plan.Summary}\nInstalled: {plan.Installation?.Version ?? "Not installed"}\nTarget: {plan.Release?.Version.ToString() ?? plan.Installation?.Version}\n\nProgram: {command.Path}\nArguments: {string.Join(" ", command.Arguments)}\n\n";
            details += plan.Release is { Installer: { } asset }
                ? $"Source: {asset.Url}\nSHA-256: {asset.Sha256}\n\n" + (publisher == PublisherCheck.Signed
                    ? $"Publisher signature verified: {plan.App.Name}'s checksum list for {plan.Release!.Tag} is signed with the publisher key built into DegenHub, and this installer matches it."
                    : $"Not publisher-signed: {plan.App.Name} {plan.Release!.Version} was released before {plan.App.Name} signed its releases, so only GitHub's checksum checks this download. It does not prove who published it. Continue only if you trust this release.") +
                  (plan.App.Installer == InstallerFamily.MsiBootstrapper ? " This setup asks Windows for administrator rights." : "") +
                  " The native installer controls installation and data options."
                : plan.Action == AppAction.Launch
                    ? "This opens the locally registered application, not its installer. DegenHub could not authenticate the installed program as a reviewed publisher build. Continue only if you recognize the app and its location. Windows may separately ask for permission."
                    : "This runs the locally registered uninstall program. Its publisher identity is not authenticated. Review any data-removal choices in its window.";
            if (!quiet && launchProof is null)
            {
                progress.Report(new(plan.App.Name, "Awaiting your confirmation"));
                await StageAsync(OperationStage.AwaitingConsent, token).ConfigureAwait(false);
                if (!await consent!.ConfirmAsync(plan, details).ConfigureAwait(false))
                    return await FinishAsync(new(false, false, "Cancelled. No program was started."), OperationStage.Cancelled).ConfigureAwait(false);
            }
            else if (launchProof is not null)
            {
                progress.Report(new(plan.App.Name, "Installed publisher build verified"));
                await StageAsync(OperationStage.VerifiedLaunchAccepted, token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            await RecheckAsync(plan, token, checkRunning: !quiet).ConfigureAwait(false);
            using var held = package is null ? null : new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (held is not null && Convert.ToHexString(await SHA256.HashDataAsync(held, token).ConfigureAwait(false)).ToLowerInvariant() != plan.Release!.Installer!.Sha256)
                throw new InvalidDataException("The downloaded installer changed. Execution blocked.");
            CheckPath(command.Path);
            if (quiet)
            {
                CheckPath(plan.Installation!.Path);
                if (runner.IsRunning(plan.App.Executable))
                    return await FinishAsync(new(false, false, "The app started during preparation. Nothing ran.") { Skipped = true }, OperationStage.Cancelled).ConfigureAwait(false);
            }
            // Persist the boundary BEFORE starting the process. Recovery never replays this record.
            await StageAsync(OperationStage.StartingNative, token, Path.GetFileName(command.Path)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            nativeMayHaveStarted = true;
            progress.Report(new(plan.App.Name, plan.Action == AppAction.Launch ? "Launching application" : quiet ? "Waiting for quiet updater" : "Native setup is open — use its window to continue or cancel"));
            int code = await runner.RunAsync(command, plan.Action != AppAction.Launch).ConfigureAwait(false);
            if (code == NativeRunner.ElevationDeclined) return await FinishAsync(new(false, false, "Windows permission was declined, so nothing ran."), OperationStage.Cancelled, code).ConfigureAwait(false);
            if (quiet && code == 1618)
                return await FinishAsync(new(false, false, "The app or another installer is busy. No update was started.") { Skipped = true }, OperationStage.Cancelled, code).ConfigureAwait(false);
            if (quiet && code == 1641)
                return await FinishAsync(new(false, true, "The updater reported an unexpected restart. Review the operation in Downloads."), OperationStage.NeedsReview, code).ConfigureAwait(false);
            // A launched app is not waited for, so there is no exit code to record.
            if (plan.Action == AppAction.Launch) return await FinishAsync(new(true, false, plan.App.Name + " launched."), OperationStage.Completed).ConfigureAwait(false);
            if (IsCancelCode(plan.App, code)) return await FinishAsync(new(false, false, "Native setup was cancelled."), OperationStage.Cancelled, code).ConfigureAwait(false);
            if (code is not (0 or 3010 or 1641)) return await FinishAsync(new(false, false, $"Native setup returned code {code}. Review native setup and the unfinished operation in Downloads."), OperationStage.NeedsReview, code).ConfigureAwait(false);
            await StageAsync(OperationStage.Verifying, CancellationToken.None, exitCode: code, restart: code is 3010 or 1641).ConfigureAwait(false);
            var current = await FindAsync(plan.App, CancellationToken.None).ConfigureAwait(false);
            bool success = plan.Action == AppAction.Uninstall ? current is null : current is { ExecutablePresent: true } &&
                (!quiet || current.Scope == plan.Installation!.Scope && current.Path.Equals(plan.Installation.Path, StringComparison.OrdinalIgnoreCase)) &&
                PackagePolicy.TryInstalledVersion(current.Version, out var actual) && actual is not null &&
                PackagePolicy.TryInstalledVersion(plan.Release?.Version.ToString() ?? plan.Installation?.Version, out var expected) && actual.CompareTo(expected) == 0;
            return await FinishAsync(new(success, code is 3010 or 1641, success ? $"{plan.App.Name}: {plan.Action} completed." + (code is 3010 or 1641 ? " Windows restart required." : "") : "Setup closed, but the expected installation state was not confirmed. Review the operation in Downloads."), success ? OperationStage.Completed : OperationStage.NeedsReview, code).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            await RecordFailureAsync(nativeMayHaveStarted ? OperationStage.NeedsReview : OperationStage.Cancelled).ConfigureAwait(false);
            throw;
        }
        catch (OperationCanceledException ex)
        {
            // Not the user: a download or network deadline expired.
            await RecordFailureAsync(nativeMayHaveStarted ? OperationStage.NeedsReview : OperationStage.Failed).ConfigureAwait(false);
            throw new IOException("The installer download timed out. Check your connection and try again.", ex);
        }
        catch
        {
            await RecordFailureAsync(nativeMayHaveStarted ? OperationStage.NeedsReview : OperationStage.Failed).ConfigureAwait(false);
            throw;
        }
        finally
        {
            if (package is not null) { try { File.Delete(package); Directory.Delete(Path.GetDirectoryName(package)!); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            lease?.Dispose();
            gate.Release();
        }
    }
    public Task<IReadOnlyList<OperationEntry>> ReadActivityAsync(CancellationToken token) => history.ReadAsync(token);
    public async Task ReviewInterruptedAsync(Guid id, CancellationToken token)
    {
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new InvalidOperationException("Finish the active operation first.");
        try
        {
            using var lease = history.AcquireOperationLease();
            var entry = (await history.ReadAsync(token).ConfigureAwait(false)).SingleOrDefault(e => e.Id == id)
                ?? throw new InvalidOperationException("Operation record not found. Refresh activity.");
            if (entry.IsFinal) throw new InvalidOperationException("This operation has already been closed.");
            var app = BuiltInCatalog.Applications.Single(a => a.Id == entry.AppId);
            // Conservative process-name checks need no access to elevated process memory.
            if (entry.NativeFileName is not null && runner.IsRunning(entry.NativeFileName) ||
                runner.IsRunning(app.Executable) || app.Installer == InstallerFamily.MsiBootstrapper && runner.IsRunning("msiexec.exe"))
                throw new InvalidOperationException("The application or its native setup is still running. Finish setup and close the app before marking this operation reviewed.");
            await history.SaveAsync(entry with { Stage = OperationStage.Reviewed, UpdatedUtc = DateTimeOffset.UtcNow < entry.UpdatedUtc ? entry.UpdatedUtc : DateTimeOffset.UtcNow }, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
    private async Task<DetectedInstallation?> FindAsync(AppDefinition app, CancellationToken token)
    {
        var result = await inventory.ScanAsync(app, token).ConfigureAwait(false);
        if (result.Warnings.Count > 0) throw new IOException(app.Name + "'s installation information is incomplete. Check it in Windows Settings before changing it.");
        var matches = result.Installations.Where(i => i.AppId == app.Id).ToArray();
        if (matches.Length > 1) throw new InvalidOperationException("Multiple installations found. Resolve them in Windows Settings before continuing.");
        return matches.SingleOrDefault();
    }
    private async Task RecheckAsync(ManagementPlan plan, CancellationToken token, bool checkRunning = true)
    {
        if (await FindAsync(plan.App, token).ConfigureAwait(false) != plan.Installation) throw new InvalidOperationException("Installation changed. Refresh and try again.");
        if (checkRunning && plan.Action != AppAction.Launch && runner.IsRunning(plan.App.Executable)) throw new InvalidOperationException("Close " + plan.App.Name + " before changing its installation.");
    }
    private static NativeCommand QuietCommand(ManagementPlan plan, string package)
    {
        if (!PackagePolicy.TryInstalledVersion(plan.Installation?.Version, out var version) || version is null)
            throw new InvalidDataException("Missing exact installed version.");
        return new(package, ["--quiet-update-only", "--expected-install-dir", Path.GetDirectoryName(plan.Installation!.Path)!,
            "--expected-installed-version", version.ToString()], plan.App.Id == "rmpcs");
    }

    public static NativeCommand Command(ManagementPlan plan, string? package)
    {
        if (plan.Release is not null) return new(package ?? throw new InvalidDataException("Installer missing."), []);
        var installed = plan.Installation ?? throw new InvalidDataException("Installation missing.");
        // Launch as the user. An app that needs admin rights (RMPCS) asks for them through its own manifest.
        if (plan.Action == AppAction.Launch) return new(installed.Path, []);
        if (plan.Action == AppAction.Uninstall && plan.App.Installer == InstallerFamily.MsiBootstrapper && Guid.TryParseExact(installed.ProductCode, "B", out var product))
            return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe"),
                ["/x", product.ToString("B"), "/norestart"], true);
        if (plan.Action == AppAction.Uninstall && plan.App.AcceptsInnoUninstaller && installed.Uninstaller is not null)
        {
            if (!Path.GetDirectoryName(installed.Uninstaller)!.Equals(Path.GetDirectoryName(installed.Path), StringComparison.OrdinalIgnoreCase) ||
                !WindowsInventory.IsInnoUninstallerName(Path.GetFileName(installed.Uninstaller))) throw new InvalidDataException("Invalid uninstall path.");
            return new(installed.Uninstaller, []);
        }
        // RustyLlama and LootDrop setups register "<app>.exe --uninstall", which asks before it removes anything.
        if (plan.Action == AppAction.Uninstall && plan.App.Installer == InstallerFamily.Custom && plan.App.Id is "rustyllama" or "lootdrop") return new(installed.Path, ["--uninstall"]);
        throw new InvalidOperationException("The registered uninstall or repair command could not be validated. Use Windows Settings.");
    }
    /// <summary>MSI and the custom setups report a user cancel as 1602. Inno Setup returns 2 when it is cancelled before it changes anything.</summary>
    public static bool IsCancelCode(AppDefinition app, int code) => code == 1602 || app.AcceptsInnoUninstaller && code == 2;
    private static void CheckPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || !File.Exists(path)) throw new IOException("Program file is missing or its location is unsupported.");
        UpdateCheckpointStore.SafePath(path);
    }
}
