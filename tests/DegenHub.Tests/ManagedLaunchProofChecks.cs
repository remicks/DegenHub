using System.Net;
using System.Security.Cryptography;
using System.Text;
using DegenHub.Core;
using DegenHub.Infrastructure;
using DegenHub.Windows;

namespace DegenHub.Tests;

internal static class ManagedLaunchProofChecks
{
    private static AppVersion V(string text) => AppVersion.TryParse(text, out var v) ? v! : throw new InvalidDataException(text);
    private static async Task SignedReferenceAsync(Action<bool, string> check, string folder, byte[] list, string expected)
    {
        var app = BuiltInCatalog.Applications.Single(a => a.Id == "rmpcs");
        var version = V("2.0.2"); var tag = "v" + version;
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keys = new Dictionary<string, string> { [app.Id] = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo()) };
        string line = Convert.ToHexString(SHA256.HashData(list)).ToLowerInvariant() + "  " + ManagedLaunchProof.ManifestName + "\r\n";
        async Task<(string? Digest, Release Handler)> Derive(string checksumLines, string signedTag, AppVersion? request = null, bool valid = true)
        {
            var sums = Encoding.ASCII.GetBytes(checksumLines);
            var signature = Encoding.ASCII.GetBytes(Convert.ToBase64String(valid ? signer.SignData(
                FamilyReleaseSignatures.Payload(app, signedTag, sums), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation) : new byte[64]));
            var handler = new Release(sums, signature);
            using var client = new HttpClient(handler);
            var downloads = new ManagedPackageDownload(client, "unused", publisherKeys: keys);
            try
            {
                var first = await downloads.SignedRmpcsRuntimeDigestAsync(app, request ?? version, default);
                var again = await downloads.SignedRmpcsRuntimeDigestAsync(app, request ?? version, default);
                check(first == again && handler.Paths.Count == 2, "Reuse is exact to the verified tag and makes no extra requests");
                return (first, handler);
            }
            catch (InvalidDataException) { return (null, handler); }
        }
        var (digest, served) = await Derive(line, tag);
        check(digest == expected && served.Paths.SequenceEqual(new[] {
            "/remicks/RMPCS-Windows/releases/download/v2.0.2/SHA256SUMS.txt",
            "/remicks/RMPCS-Windows/releases/download/v2.0.2/SHA256SUMS.txt.sig" }),
            "The exact tag needs only two signed metadata requests, no archive or standalone inventory download");
        bool accepted = false;
        if (digest is not null) { using (await ManagedLaunchProof.VerifyInventoryAsync(folder, digest, default)) accepted = true; }
        check(accepted, "A program folder that matches the publisher-listed inventory passes the runtime check");
        check((await Derive(line.Replace(ManagedLaunchProof.ManifestName, "another.txt"), tag)).Digest is null,
            "A signed checksum list missing the exact inventory is refused");
        check((await Derive(line + line, tag)).Digest is null, "Duplicate inventory entries are refused");
        check((await Derive(line, "v2.0.3")).Digest is null, "A signature for a different tag is refused");
        check((await Derive(line, tag, valid: false)).Digest is null, "An invalid signature is refused");
        var unsigned = await Derive(line, tag, V("1.0.8"));
        check(unsigned.Digest is null && unsigned.Handler.Paths.Count == 0, "Unsigned release versions never give a reference");
        var pin = await ManagedLaunchProof.ResolveRuntimeDigestAsync(V("2.0.0"), (_, _) => throw new InvalidOperationException("Offline pin used network"), default);
        check(pin == "698C3EAA25BD84E21CB611A8650FD02587409F37112913C551B15815F048C333", "RMPCS 2.0.0 retains the reviewed offline proof");
    }

    private sealed class Release(byte[] sums, byte[] signature) : HttpMessageHandler
    {
        public readonly List<string> Paths = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath; Paths.Add(path);
            var body = path.EndsWith("/SHA256SUMS.txt.sig", StringComparison.Ordinal) ? signature :
                path.EndsWith("/SHA256SUMS.txt", StringComparison.Ordinal) ? sums : throw new InvalidOperationException("Unexpected launch download");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        }
    }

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
            int lookups = 0;
            Task<string> Published(AppVersion version, CancellationToken token) { lookups++; return Task.FromResult(expected); }
            check(await ManagedLaunchProof.TryAcquireAsync(new(app, AppAction.Launch, installation, null, "Fixture"), Published, default) is null && lookups == 0,
                "Even a matching app and its published file list cannot authorize an unprotected location, and nothing is fetched for it");
            check(await ManagedLaunchProof.TryAcquireAsync(new(app, AppAction.Launch, installation with { Version = "1.0.17" }, null, "Fixture"), Published, default) is null && lookups == 0,
                "RMPCS versions before the reviewed 2.0.0 layout keep the Launch prompt");
            check(await ManagedLaunchProof.TryAcquireAsync(new(app, AppAction.Launch, installation with { Version = "2.0.1" }, null, "Fixture"), Published, default) is null && lookups == 0, "RMPCS 2.0.1 has no published runtime inventory");
            await SignedReferenceAsync(check, folder, await File.ReadAllBytesAsync(manifest), expected);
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
