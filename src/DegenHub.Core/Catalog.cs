namespace DegenHub.Core;

public enum ReleaseChannel { Stable, Beta }
public enum InstallerFamily { MsiBootstrapper, InnoSetup, Custom }
public sealed record AppDefinition(string Id, string Name, string Description, string Repository,
    string Executable, InstallerFamily Installer, string InstallerIdentity, string IconFile)
{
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
            "remicks/LootDrop-Windows", "LootDrop.exe", InstallerFamily.InnoSetup,
            "{ED3AB605-01BD-4EE3-8BDD-5BEE14226B1F}", "lootdrop.png"),
        new AppDefinition("rustyllama", "RustyLlama", "Local and cloud AI management, all in one place.",
            "remicks/RustyLlama", "RustyLlama.exe", InstallerFamily.Custom,
            "RustyLlama", "rustyllama.png")
    });
}

public sealed record DetectedInstallation(string AppId, string Version, string Path, string Scope, string Evidence,
    string? ProductCode = null, string? Uninstaller = null, bool ExecutablePresent = true);
public sealed record InventoryResult(IReadOnlyList<DetectedInstallation> Installations, IReadOnlyList<string> Warnings);
public sealed record ReleaseInfo(string Tag, AppVersion Version, bool Prerelease, DateTimeOffset Published,
    long? DownloadBytes, string Notes, ReleaseAsset? Installer = null);
public sealed record ReleaseResult(ReleaseInfo? Release, string Status);
public interface IInstallationInventory
{
    Task<InventoryResult> ScanAsync(CancellationToken cancellationToken);
}
public interface IReleaseDiscovery
{
    Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken cancellationToken);
}
public static class ExecutionPolicy
{
    public const string BlockReason = "Unattended installation and DegenHub self-update execution require authenticated release metadata. Publisher signing is not configured.";
    // Never accept a caller-supplied "verified" flag as authority.
    public static bool CanExecutePackage => false;
}
