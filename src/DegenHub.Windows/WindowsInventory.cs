using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using DegenHub.Core;
using Microsoft.Win32;

namespace DegenHub.Windows;

public sealed class WindowsInventory : IInstallationInventory
{
    public Task<InventoryResult> ScanAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        var detected = new List<DetectedInstallation>();
        var warnings = new List<string>();
        foreach (var app in BuiltInCatalog.Applications)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (app.Installer == InstallerFamily.MsiBootstrapper) ReadMsi(app, detected, cancellationToken);
                else ReadUninstall(app, detected, cancellationToken);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException or System.ComponentModel.Win32Exception)
            {
                warnings.Add(app.Name + ": installation information was unavailable.");
            }
        }
        return new InventoryResult(detected.DistinctBy(i => (i.AppId, i.Path.ToUpperInvariant(), i.Scope)).ToArray(), warnings);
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
            if (string.IsNullOrWhiteSpace(location)) continue;
            Add(app, location, "Machine / MSI", "Matching MSI UpgradeCode; executable not authenticated.", result);
        }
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
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            token.ThrowIfCancellationRequested();
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);
            var name = app.Installer == InstallerFamily.InnoSetup ? app.InstallerIdentity + "_is1" : app.InstallerIdentity;
            using var key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + name, writable: false);
            if (key?.GetValue("InstallLocation", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string location)
                Add(app, location, "Current user", "Matching uninstall registration; executable not authenticated.", result);
        }
    }
    private static void Add(AppDefinition app, string folder, string scope, string evidence, List<DetectedInstallation> result)
    {
        if (folder.Length > 32767 || !Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal)) return;
        var executable = Path.GetFullPath(Path.Combine(folder, app.Executable));
        if (!File.Exists(executable)) return;
        for (string? path = executable; path is not null; path = Path.GetDirectoryName(path))
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return;
        var info = FileVersionInfo.GetVersionInfo(executable);
        var version = info.ProductVersion;
        if (string.IsNullOrWhiteSpace(version)) version = info.FileVersion;
        result.Add(new(app.Id, version is { Length: <= 128 } ? version : "Unknown", executable, scope, evidence));
    }
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiEnumRelatedProductsW(string upgradeCode, uint reserved, uint index, StringBuilder productCode);
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiGetProductInfoW(string productCode, string property, StringBuilder? value, ref uint length);
}
