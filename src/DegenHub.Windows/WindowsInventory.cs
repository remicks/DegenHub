using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using DegenHub.Core;
using Microsoft.Win32;

namespace DegenHub.Windows;

public sealed class WindowsInventory : IInstallationInventory
{
    /// <summary>RMPCS's machine install folder is Program Files\Degenerates Inc\RMPCS. Inventory and the launch proof both use it.</summary>
    public const string RmpcsVendorFolder = "Degenerates Inc", RmpcsFolderName = "RMPCS";
    /// <summary>An Inno Setup uninstaller's file name (unins000.exe to unins999.exe).</summary>
    public static bool IsInnoUninstallerName(string fileName) =>
        System.Text.RegularExpressions.Regex.IsMatch(fileName, @"\Aunins[0-9]{3}\.exe\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    public Task<InventoryResult> ScanAsync(CancellationToken cancellationToken) => Scan(BuiltInCatalog.Applications, cancellationToken);
    public Task<InventoryResult> ScanAsync(AppDefinition app, CancellationToken cancellationToken) => Scan([app], cancellationToken);
    private static Task<InventoryResult> Scan(IReadOnlyList<AppDefinition> apps, CancellationToken cancellationToken) => Task.Run(() =>
    {
        var detected = new List<DetectedInstallation>();
        var warnings = new List<string>();
        foreach (var app in apps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (app.Installer == InstallerFamily.MsiBootstrapper) ReadMsi(app, detected, cancellationToken);
                else ReadUninstall(app, detected, cancellationToken);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidDataException or ArgumentException or System.ComponentModel.Win32Exception)
            {
                warnings.Add(app.Name + ": installation information was unavailable.");
            }
        }
        return new InventoryResult(detected.DistinctBy(i => (i.AppId, i.Path.ToUpperInvariant(), i.Scope, i.ProductCode, i.Version, i.Uninstaller)).ToArray(), warnings);
    }, cancellationToken);
    private static void ReadMsi(AppDefinition app, List<DetectedInstallation> result, CancellationToken token)
    {
        for (uint index = 0; index < 32; index++)
        {
            token.ThrowIfCancellationRequested();
            var product = new StringBuilder(39);
            uint status = MsiEnumRelatedProductsW(app.InstallerIdentity, 0, index, product);
            if (status == 259) return; // ERROR_NO_MORE_ITEMS
            if (status != 0) throw new IOException("MSI inventory unavailable.");
            var location = ProductInfo(product.ToString(), "InstallLocation");
            if (string.IsNullOrWhiteSpace(location)) location = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), RmpcsVendorFolder, RmpcsFolderName);
            Add(app, location, "Machine / MSI", "Matching MSI UpgradeCode; executable not authenticated.", result,
                ProductInfo(product.ToString(), "VersionString"), product.ToString());
        }
        throw new IOException("Too many matching MSI registrations; inventory is incomplete.");
    }
    private static string? ProductInfo(string product, string property)
    {
        uint length = 0;
        var code = MsiGetProductInfoW(product, property, null, ref length);
        if (code is not (0 or 234) || length is 0 or > 32767) return null;
        length++;
        var buffer = new StringBuilder((int)length);
        return MsiGetProductInfoW(product, property, buffer, ref length) == 0 ? buffer.ToString() : null;
    }
    private static void ReadUninstall(AppDefinition app, List<DetectedInstallation> result, CancellationToken token)
    {
        // HKCU\Software is shared between the 64-bit and 32-bit registry views, so one read covers both.
        token.ThrowIfCancellationRequested();
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        const string root = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
        var name = app.Installer == InstallerFamily.InnoSetup ? app.InstallerIdentity + "_is1" : app.InstallerIdentity;
        var key = hive.OpenSubKey(root + name, writable: false);
        bool legacy = false;
        // The current registration wins; an install from the app's earlier Inno installer has only the _is1 key.
        if (key is null && app.LegacyInnoAppId is not null) { key = hive.OpenSubKey(root + app.LegacyInnoAppId + "_is1", writable: false); legacy = key is not null; }
        if (key is null) return;
        using var _ = key;
        if (key.GetValue("InstallLocation", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string location)
            Add(app, location, "Current user", "Matching uninstall registration; executable not authenticated.", result,
                key.GetValue("DisplayVersion") as string, null, key.GetValue("UninstallString") as string, legacy || app.Installer == InstallerFamily.InnoSetup);
        else throw new InvalidDataException("Matching registration has no supported install location.");
    }
    private static void Add(AppDefinition app, string folder, string scope, string evidence, List<DetectedInstallation> result,
        string? registeredVersion = null, string? productCode = null, string? uninstall = null, bool innoRegistration = false)
    {
        if (folder.Length > 32767 || !Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal)) throw new InvalidDataException("Matching registration uses an unsupported install path.");
        // Normalize before any filesystem probe: forward-slash UNC paths are network paths too.
        folder = Path.GetFullPath(folder);
        if (folder.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(folder)!).DriveType == DriveType.Network) throw new InvalidDataException("Matching registration uses a network install path.");
        var executable = Path.GetFullPath(Path.Combine(folder, app.Executable));
        var ancestors = new Stack<string>();
        for (string? path = executable; path is not null; path = Path.GetDirectoryName(path)) ancestors.Push(path);
        // Check parents first: do not probe a descendant through an unchecked junction.
        foreach (var path in ancestors)
        {
            try
            {
                if (DegenHub.Infrastructure.SafeFiles.IsLink(path))
                    throw new InvalidDataException("Matching registration uses a linked install path.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        bool present = File.Exists(executable);
        var version = registeredVersion;
        if (present)
        {
            var info = FileVersionInfo.GetVersionInfo(executable);
            version = info.ProductVersion;
            if (string.IsNullOrWhiteSpace(version)) version = info.FileVersion;
        }
        string? uninstaller = null;
        if (innoRegistration && uninstall is not null)
        {
            var candidate = uninstall.Trim().Trim('"');
            if (Path.IsPathFullyQualified(candidate) && Path.GetDirectoryName(Path.GetFullPath(candidate))?.Equals(Path.GetDirectoryName(executable), StringComparison.OrdinalIgnoreCase) == true &&
                IsInnoUninstallerName(Path.GetFileName(candidate))) uninstaller = candidate;
        }
        result.Add(new(app.Id, version is { Length: <= 128 } ? version : "Unknown", executable, scope, evidence, productCode, uninstaller, present) { IsLegacyInstaller = innoRegistration });
    }
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiEnumRelatedProductsW(string upgradeCode, uint reserved, uint index, StringBuilder productCode);
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiGetProductInfoW(string productCode, string property, StringBuilder? value, ref uint length);
}
