using System.Security.Cryptography;
using System.Text;
using DegenHub.Core;
using DegenHub.Windows;

namespace DegenHub.Tests;

internal static class ManagedLaunchProofChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "DegenHub-launch-proof-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var name = Path.Combine(folder, "RMPCS.exe");
            var runtime = Path.Combine(folder, "hostfxr.dll");
            var manifest = Path.Combine(folder, "RMPCS.files.txt");
            await File.WriteAllTextAsync(name, "inert executable fixture");
            await File.WriteAllTextAsync(runtime, "inert library fixture");
            string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
            await File.WriteAllTextAsync(manifest, Hash(name) + "  RMPCS.exe\r\n" + Hash(runtime) + "  hostfxr.dll\r\n", Encoding.ASCII);
            string expected = Hash(manifest);
            using (await ManagedLaunchProof.VerifyInventoryAsync(folder, expected, default))
            {
                bool blocked = false;
                try { using var opened = File.Open(name, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }
                catch (IOException) { blocked = true; }
                check(blocked, "Verified launch holds executable against in-place replacement or writing");
            }
            var app = BuiltInCatalog.Applications.Single(a => a.Id == "rmpcs");
            var installation = new DetectedInstallation(app.Id, "2.0.0", name, "Machine / MSI", "inert",
                 "{11111111-2222-3333-4444-555555555555}");
            check(await ManagedLaunchProof.TryAcquireAsync(new(app, AppAction.Launch, installation, null, "Fixture"), default) is null,
                "Even matching app and version cannot authorize an unprotected location");
            async Task Reject(string label)
            {
                bool failed = false;
                try { using var proof = await ManagedLaunchProof.VerifyInventoryAsync(folder, expected, default); }
                catch (Exception ex) when (ex is IOException or InvalidDataException) { failed = true; }
                check(failed, label);
            }
            var extra = Path.Combine(folder, "extra.dll");
            await File.WriteAllTextAsync(extra, "inert unmanaged library");
            await Reject("Unlisted executable dependencies block a one-click launch"); File.Delete(extra);
            var nested = Path.Combine(folder, "plugins"); Directory.CreateDirectory(nested);
            await Reject("Unexpected nested loader paths block one-click launch"); Directory.Delete(nested);
            await File.WriteAllTextAsync(runtime, "inert changed library");
            await Reject("Changed runtime library blocks proof even though the executable is unchanged");
            await File.WriteAllTextAsync(manifest, Hash(name) + "  RMPCS.exe\n" + Hash(runtime) + "  hostfxr.dll\n", Encoding.ASCII);
            await Reject("Attacker-editable file list cannot authorize changed bytes");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
