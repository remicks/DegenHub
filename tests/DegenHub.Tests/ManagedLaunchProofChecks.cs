using System.IO.Compression;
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
    /// <summary>The installed file list's reference comes from the signed release of whatever version is installed.</summary>
    private static async Task SignedReferenceAsync(Action<bool, string> check, string folder, byte[] list, string expected)
    {
        var app = BuiltInCatalog.Applications.Single(a => a.Id == "rmpcs");
        var version = V("2.1.0"); var tag = "v" + version; var archiveName = ManagedLaunchProof.ArchiveName(version);
        byte[] Zip(string member, byte[] content)
        {
            using var memory = new MemoryStream();
            using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            {
                using var entry = zip.CreateEntry(member).Open(); entry.Write(content);
            }
            return memory.ToArray();
        }
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keys = new Dictionary<string, string> { [app.Id] = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo()) };
        (byte[] Sums, byte[] Signature) Signed(byte[] archive)
        {
            var sums = Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant() + "  " + archiveName + "\r\n");
            return (sums, Encoding.ASCII.GetBytes(Convert.ToBase64String(signer.SignData(FamilyReleaseSignatures.Payload(app, tag, sums), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))));
        }
        var cache = Path.Combine(Path.GetTempPath(), "DegenHub-launch-reference-" + Guid.NewGuid().ToString("N"));
        try
        {
            async Task<(string? Digest, Release Handler)> Derive(byte[] served, byte[] signedFor, AppVersion? other = null)
            {
                var (sums, signature) = Signed(signedFor);
                var handler = new Release(sums, signature, served);
                using var client = new HttpClient(handler);
                var downloads = new ManagedPackageDownload(client, cache, publisherKeys: keys);
                try { return (await downloads.SignedArchiveMemberDigestAsync(app, other ?? version, archiveName, ManagedLaunchProof.ManifestName, new Progress<ManagementProgress>(), default), handler); }
                catch (InvalidDataException) { return (null, handler); }
            }
            var archive = Zip(ManagedLaunchProof.ManifestName, list);
            var (digest, served) = await Derive(archive, archive);
            check(digest == expected && served.Paths.SequenceEqual(new[] { "/remicks/RMPCS-Windows/releases/download/v2.1.0/SHA256SUMS.txt",
                "/remicks/RMPCS-Windows/releases/download/v2.1.0/SHA256SUMS.txt.sig", "/remicks/RMPCS-Windows/releases/download/v2.1.0/" + archiveName }),
                "The installed version's file list reference comes from its archive in the signed release");
            var (sumsOnce, signatureOnce) = Signed(archive);
            var repeat = new Release(sumsOnce, signatureOnce, archive);
            using (var client = new HttpClient(repeat))
            {
                var downloads = new ManagedPackageDownload(client, cache, publisherKeys: keys);
                var first = await downloads.SignedArchiveMemberDigestAsync(app, version, archiveName, ManagedLaunchProof.ManifestName, new Progress<ManagementProgress>(), default);
                var again = await downloads.SignedArchiveMemberDigestAsync(app, version, archiveName, ManagedLaunchProof.ManifestName, new Progress<ManagementProgress>(), default);
                check(first == expected && again == expected && repeat.Paths.Count == 3, "A verified reference is reused for the rest of the session without another download");
            }
            bool accepted = false;
            if (digest is not null) { using (await ManagedLaunchProof.VerifyInventoryAsync(folder, digest, default)) accepted = true; }
            check(accepted, "A program folder that matches the signed release's file list passes the inventory check");
            check((await Derive(Zip(ManagedLaunchProof.ManifestName, [.. list, (byte)'x']), archive)).Digest is null,
                "An archive that differs from the signed checksum list is refused");
            check((await Derive(Zip("other.txt", list), Zip("other.txt", list))).Digest is null, "A signed archive without the file list gives no reference");
            var unsigned = await Derive(archive, archive, V("1.0.8"));
            check(unsigned.Digest is null && unsigned.Handler.Paths.Count == 0, "Releases from before RMPCS signed them never give a reference");
            var (sums, _) = Signed(archive);
            using (var client = new HttpClient(new Release(sums, Encoding.ASCII.GetBytes(Convert.ToBase64String(new byte[64])), archive)))
            {
                try { await new ManagedPackageDownload(client, cache, publisherKeys: keys).SignedArchiveMemberDigestAsync(app, version, archiveName, ManagedLaunchProof.ManifestName, new Progress<ManagementProgress>(), default); check(false, "Bad signature"); }
                catch (InvalidDataException) { check(true, "A checksum list without a valid publisher signature gives no reference"); }
            }
            check(!Directory.Exists(cache) || !Directory.EnumerateFileSystemEntries(cache, "*", SearchOption.AllDirectories).Any(), "Downloaded release archives are removed after the check");
        }
        finally { if (Directory.Exists(cache)) Directory.Delete(cache, true); }
    }
    private sealed class Release(byte[] sums, byte[] signature, byte[] archive) : HttpMessageHandler
    {
        public readonly List<string> Paths = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath; Paths.Add(path);
            var body = path.EndsWith(".sig", StringComparison.Ordinal) ? signature : path.EndsWith(".txt", StringComparison.Ordinal) ? sums : archive;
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
            check(ManagedLaunchProof.ArchiveName(V("2.0.1")) == "RMPCS-v2.0.1-win-x64-portable.zip", "The reference archive follows the installed version, not a fixed release");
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
