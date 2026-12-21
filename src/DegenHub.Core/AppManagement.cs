using System.Text.RegularExpressions;
namespace DegenHub.Core;

public enum AppAction { Install, Update, Launch, Repair, Uninstall }
public sealed record ReleaseAsset(string Name, string Url, long Size, string Sha256);
public sealed record ManagementPlan(AppDefinition App, AppAction Action, DetectedInstallation? Installation, ReleaseInfo? Release, string Summary);
public sealed record ManagementProgress(string AppName, string Stage, long Received = 0, long? Total = null)
{
    public double Percent => Total > 0 ? Math.Min(100, 100d * Received / Total.Value) : 0;
    public double? BytesPerSecond { get; init; }
    public TimeSpan? EstimatedRemaining { get; init; }
    public string TransferText => Total > 0 ? $" - {Received / 1048576d:N1} / {Total / 1048576d:N1} MB" +
        (BytesPerSecond is > 0 ? BytesPerSecond >= 1048576 ? $" - avg {BytesPerSecond / 1048576:N1} MB/s" : $" - avg {BytesPerSecond / 1024:N0} KB/s" : "") +
        (EstimatedRemaining is { } remaining ? remaining.TotalSeconds >= 3600 ? $" - {remaining.TotalHours:N1} h remaining" : remaining.TotalSeconds >= 60 ? $" - {Math.Ceiling(remaining.TotalMinutes):N0} min remaining" : $" - {Math.Ceiling(remaining.TotalSeconds):N0} s remaining" : "") : "";
}
public static class DownloadMetrics
{
    public static ManagementProgress Measure(ManagementProgress progress, TimeSpan elapsed, long initialBytes = 0)
    {
        if (elapsed.TotalSeconds < 0.25 || initialBytes < 0 || progress.Received <= initialBytes || progress.Total is not > 0 || progress.Received > progress.Total) return progress;
        double rate = (progress.Received - initialBytes) / elapsed.TotalSeconds;
        double seconds = (progress.Total.Value - progress.Received) / rate;
        if (!double.IsFinite(rate) || rate <= 0 || !double.IsFinite(seconds) || seconds < 0 || seconds >= TimeSpan.MaxValue.TotalSeconds) return progress;
        return progress with { BytesPerSecond = rate, EstimatedRemaining = TimeSpan.FromSeconds(seconds) };
    }
}
public sealed record ManagementResult(bool Completed, bool RestartRequired, string Message)
{
    public bool Skipped { get; init; }
}
/// <summary>An ordinary release-discovery failure before any package was downloaded or started.</summary>
public sealed class UpdateReleaseUnavailableException(DetectedInstallation? installation)
    : InvalidOperationException("No compatible official release could be prepared. Refresh releases and try again.")
{
    public DetectedInstallation? Installation { get; } = installation;
}
public interface IQuietUpdateManagement
{
    string? QuietUpdateBlock(ManagementPlan plan, bool checkRunning = true);
    Task<ManagementResult> ExecuteReviewedQuietUpdateAsync(ManagementPlan plan, IProgress<ManagementProgress> progress, CancellationToken token);
}
public interface IAppManagement
{
    Task<ManagementPlan> PrepareAsync(AppDefinition app, AppAction action, ReleaseChannel channel, IProgress<ManagementProgress> progress, CancellationToken token);
    Task<ManagementResult> ExecuteAsync(ManagementPlan plan, IManagementConsent consent, IProgress<ManagementProgress> progress, CancellationToken token);
}
public interface IManagementConsent
{
    Task<bool> ConfirmAsync(ManagementPlan plan, string details);
}
public static class PackagePolicy
{
    public const long MaximumBytes = 512L * 1024 * 1024;
    public static string InstallerName(AppDefinition app, AppVersion version) => app.Id switch {
        "rmpcs" => $"RMPCS-Setup-{version}-x64.exe",
        "lootdrop" => $"LootDrop-v2-{version}-Setup.exe",
        "rustyllama" => $"RustyLlama-Setup-{version}-x64.exe",
        _ => throw new InvalidDataException("Unsupported application.")
    };
    public static void Validate(AppDefinition app, ReleaseInfo release)
    {
        if (!BuiltInCatalog.Applications.Contains(app) || release.Installer is not { } asset ||
            release.Tag != "v" + release.Version || asset.Name != InstallerName(app, release.Version) ||
            asset.Url != $"https://github.com/{app.Repository}/releases/download/{release.Tag}/{asset.Name}" ||
            asset.Size is <= 0 or > MaximumBytes || !Regex.IsMatch(asset.Sha256 ?? "", @"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("The official installer asset, size or checksum is invalid.");
    }
    public static bool TryInstalledVersion(string? text, out AppVersion? version)
    {
        if (AppVersion.TryParse(text, out version)) return true;
        var plain = text?.Split('+')[0];
        if (Version.TryParse(plain, out var number) && number.Revision == 0)
            return AppVersion.TryParse($"{number.Major}.{number.Minor}.{number.Build}", out version);
        return false;
    }
    public static void ValidateOperation(AppAction action, DetectedInstallation? installed, ReleaseInfo? release)
    {
        if (!Enum.IsDefined(action)) throw new InvalidDataException("Unsupported operation.");
        if (action is AppAction.Launch or AppAction.Uninstall && release is not null)
            throw new InvalidDataException("Unexpected installer supplied for this operation.");
        if (action == AppAction.Install && installed is not null) throw new InvalidOperationException("Already installed. Choose Update or Repair.");
        if (action != AppAction.Install && installed is null) throw new InvalidOperationException("No registered installation was found.");
        if (action == AppAction.Launch && !installed!.ExecutablePresent) throw new InvalidOperationException("Program files are missing. Use Repair.");
        if (action is AppAction.Install or AppAction.Update or AppAction.Repair)
        {
            if (release is null) throw new InvalidOperationException("No installer is available in this channel. Review release availability and explicitly choose another channel if appropriate.");
            if (installed is not null)
            {
                if (!TryInstalledVersion(installed.Version, out var current) || current is null) throw new InvalidOperationException("Installed version is unknown; no installer will be run.");
                int compare = release.Version.CompareTo(current);
                if (action == AppAction.Repair && compare != 0) throw new InvalidOperationException("Repair must use the exact installed version.");
                if (action == AppAction.Update && compare <= 0) throw new InvalidOperationException("No newer release is available. Downgrades are blocked.");
            }
        }
    }
}
