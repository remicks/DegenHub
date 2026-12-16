namespace DegenHub.Core;

public enum ReleaseChannel { Stable, Beta }
public enum InstallerFamily { MsiBootstrapper, InnoSetup, Custom }
/// <param name="LegacyInnoAppId">An Inno Setup AppId the app used before its current installer. Installs that still have
/// only that registration are detected and uninstalled through their validated uninsNNN.exe.</param>
public sealed record AppDefinition(string Id, string Name, string Description, string Repository,
    string Executable, InstallerFamily Installer, string InstallerIdentity, string IconFile, string? LegacyInnoAppId = null)
{
    /// <summary>True when an uninsNNN.exe uninstaller is valid for this app (Inno today or before).</summary>
    public bool AcceptsInnoUninstaller => Installer == InstallerFamily.InnoSetup || LegacyInnoAppId is not null;
    public Uri RepositoryUri => new("https://github.com/" + Repository);
}
public static class BuiltInCatalog
{
    // Curated bootstrap only. Remote catalog execution is intentionally not implemented.
    public static IReadOnlyList<AppDefinition> Applications { get; } = Array.AsReadOnly(new[] {
        new AppDefinition("rmpcs", "Rusty's PC Toolkit", "Windows maintenance, diagnostics and monitoring.",
            "remicks/RMPCS-Windows", "RMPCS.exe", InstallerFamily.MsiBootstrapper,
            "{C19B49F3-55BC-4427-AE35-3E1E27B732A5}", "rmpcs.png"),
        new AppDefinition("lootdrop", "LootDrop", "Your free game radar. Discover offers and build your collection.",
            "remicks/LootDrop-Windows", "LootDrop.exe", InstallerFamily.Custom,
            "LootDrop", "lootdrop.png", LegacyInnoAppId: "{ED3AB605-01BD-4EE3-8BDD-5BEE14226B1F}"),
        new AppDefinition("rustyllama", "RustyLlama", "Local and cloud AI management, all in one place.",
            "remicks/RustyLlama", "RustyLlama.exe", InstallerFamily.Custom,
            "RustyLlama", "rustyllama.png")
    });
}

public sealed record DetectedInstallation(string AppId, string Version, string Path, string Scope, string Evidence,
    string? ProductCode = null, string? Uninstaller = null, bool ExecutablePresent = true)
{
    public bool IsLegacyInstaller { get; init; }
}
public sealed record InventoryResult(IReadOnlyList<DetectedInstallation> Installations, IReadOnlyList<string> Warnings);
public sealed record ReleaseInfo(string Tag, AppVersion Version, bool Prerelease, DateTimeOffset Published,
    long? DownloadBytes, string Notes, ReleaseAsset? Installer = null);
public sealed record ReleaseResult(ReleaseInfo? Release, string Status)
{
    public bool MetadataAvailable { get; init; } = true;
}
public interface IInstallationInventory
{
    Task<InventoryResult> ScanAsync(CancellationToken cancellationToken);
    /// <summary>Scans one app only, so another app's registry problem never blocks it.</summary>
    async Task<InventoryResult> ScanAsync(AppDefinition app, CancellationToken cancellationToken)
    {
        var all = await ScanAsync(cancellationToken).ConfigureAwait(false);
        return new(all.Installations.Where(i => i.AppId == app.Id).ToArray(), all.Warnings.Where(w => w.StartsWith(app.Name + ":", StringComparison.Ordinal)).ToArray());
    }
}
public interface IReleaseDiscovery
{
    Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken cancellationToken);
}
public static class ExecutionPolicy
{
    public const string BlockReason = "DegenHub never installs anything unattended. Install, repair, uninstall and ordinary updates ask first. Quiet updates only run after you review and approve the exact batch. Launch asks too, unless DegenHub has verified the installed program against its publisher's signed release (Windows may still ask for permission). DegenHub updates itself only after you confirm a release signed with its publisher key.";
    // Never accept a caller-supplied "verified" flag as authority.
    public static bool CanExecutePackage => false;
}
