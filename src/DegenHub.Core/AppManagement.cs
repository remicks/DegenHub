using System.Text.RegularExpressions;
namespace DegenHub.Core;

public enum AppAction { Install, Update, Launch, Repair, Uninstall }
public sealed record ReleaseAsset(string Name, string Url, long Size, string Sha256);
public sealed record ManagementPlan(AppDefinition App, AppAction Action, DetectedInstallation? Installation, ReleaseInfo? Release, string Summary);
public sealed record ManagementProgress(string AppName, string Stage, long Received = 0, long? Total = null)
{
    public double Percent => Total > 0 ? Math.Min(100, 100d * Received / Total.Value) : 0;
}
public sealed record ManagementResult(bool Completed, bool RestartRequired, string Message);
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
            if (release is null) throw new InvalidOperationException("No installer is available in this channel. RMPCS and LootDrop currently require Beta.");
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
