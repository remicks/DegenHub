using System.Net;
using System.Security.Cryptography;
using System.Text;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

/// <summary>Publisher signatures on the family apps' checksum lists.</summary>
internal static class FamilySignatureChecks
{
    private static AppDefinition App(string id) => BuiltInCatalog.Applications.Single(a => a.Id == id);
    private static AppVersion V(string text) => AppVersion.TryParse(text, out var v) ? v! : throw new InvalidDataException(text);
    // Published checksum lists and signatures, byte for byte: RMPCS v1.0.10 and v2.0.0 (CRLF), LootDrop v0.8.3, RustyLlama v0.3.8 (no final newline).
    private static readonly (string Id, string Tag, string Sums, string Signature)[] Published = [
        ("rmpcs", "v1.0.10", "6ac648ea394e2714a78b24dfddd2441c64ffe28b4bc1b8781deeb21bad85fa61  RMPCS-Setup-1.0.10-x64.exe\r\n04731f40da485ec8b114aac9db2fd456a56602edadf19a6b190ea1d69aed8fbc  RMPCS-Offline-Setup-1.0.10-x64.exe\r\nb556e6523b97a7201392fb883b2cde4acaa17a5396fe7f6c8c1d283ea14f836a  RMPCS-v1.0.10-win-x64-portable.zip\r\nd646d0a491137cdab495e160bff3e15005b108a11f0c99b0629068f238668434  RMPCS-v1.0.10-win-x64-offline-portable.zip\r\n5383437230c87d4686d54f41cce577132b697a7572e7362fa0eb087d749e9f42  RMPCS-v1.0.10-icons.zip\r\n0f045c944e509728f40fcc0926d3f6fa7b50f5a58dd6b0da44d5c26438e6f0c2  RMPCS-v1.0.10.zip\r\n3e1fd15c5071032f1a2be5face81e4f2009209d2b8722ef35b99bb9982a23082  RUNTIMES.md\r\n",
            "0mfnOqSoJy9VMZ6lIeWuWk1O1/Seed/SWsI2/luPwcCPMFiO/Bq2ebgNxvCqm3DSt6gzPzyPjQs2zEXEBEEyPg=="),
        ("rmpcs", "v2.0.0", "75cbe63e8e2eed1e6c20ae8ec608565d32adadfc0b35328efcff515fb49f465d  RMPCS-Setup-2.0.0-x64.exe\r\n2d234717b7cd0016ab39c7c8c6415bbe306a2f32fc1ae6be6fe657759e0d1162  RMPCS-Offline-Setup-2.0.0-x64.exe\r\n56cd9ca675f54fef4e1f13fb735dafdf255306b50231902a89e1b508f075e333  RMPCS-v2.0.0-win-x64-portable.zip\r\n07e79e2f6465dd7747cc4149b2d81dcb5958419fae4e05af94872f56e90a86db  RMPCS-v2.0.0-win-x64-offline-portable.zip\r\nae721ec005cf782faff195896dfc0afdf26a0b1e596459eca1d3cdb1b403c1bf  RMPCS-v2.0.0-icons.zip\r\na61d29b1370c46ef587ed4d63469fb5ed8cdfe5a650cc499156631913d1ff84f  RMPCS-v2.0.0.zip\r\nf18c4dc07eedf4e4aa1ae8e1cd2f59f883c9d77bbd00ccbe143eee53a442d6d5  RUNTIMES.md\r\n",
            "4aGlUVzY9ihP5VpSXOgLlisoxewN3rzMrvAuN8VJNppCqhKv8cqS3AcVcynPXkBgI9g4khxvwqHURDypK42tYA=="),
        ("lootdrop", "v0.8.3", "159ce13123d6f1e0eb82058bbec73390b6f5a4d9a0b149c0ef1c7f7fa952162d  LootDrop-v2-0.8.3-Archive-Validation.txt\n92e17f401069e2d41f5fa18ff67f09dd327d3f9c4bb9727e8713703c68ae2577  LootDrop-v2-0.8.3-Portable-win-x64.zip\n03b2084f8d03925919ac7900cabf1cdc356c8761754a872b7203618f51eea9b8  LootDrop-v2-0.8.3-Release-Report.md\n4c5e76dbf5eba35d7ed04f7b56d0e354b2e21313f9ff237298d99b0332fa57ea  LootDrop-v2-0.8.3-Setup.exe\nb4be3a41d105148413bbd1ad654c5458dc72dd56ae90810d6376c79286bd3808  LootDrop-v2-Windows-0.8.3-Project.zip\n",
            "KyiDis+4Fuxvq+ryg8zN+LT/pnu7EBVHYm2E1zRYlFxIFDL823DJRLQ4ERv69YeaoD4cMnCfkCzngq7w1Y880g=="),
        ("rustyllama", "v0.3.8", "8a5480a12545f39a1b81afeea929f98539e8ea6ad0ae8626212d17af7d531bd3  RustyLlama-0.3.8-win-x64.zip\n480b9efd5e380cd7a7bdd79cb47d0e368cd31d98de007038b54564f49d5f636a  RustyLlama-Setup-0.3.8-x64.exe",
            "3ZZsaDHrdEZm+iI3OrigktZ7gzvAGvDBMNqzEMHBepX4hSBFzyBEl6U7W7CRl1MHITJg6KsSOI5toubox+dzeg==")
    ];
    public static async Task RunAsync(Action<bool, string> check)
    {
        foreach (var (id, tag, text, signature) in Published)
        {
            var app = App(id); var sums = Encoding.UTF8.GetBytes(text);
            check(FamilyReleaseSignatures.Verify(app, tag, sums, signature), app.Name + "'s published release signature verifies with the pinned key");
            var tampered = (byte[])sums.Clone(); tampered[0] = (byte)(tampered[0] == (byte)'0' ? '1' : '0');
            check(!FamilyReleaseSignatures.Verify(app, tag, tampered, signature), app.Name + ": a changed checksum list fails its signature");
            check(!FamilyReleaseSignatures.Verify(app, "v9.9.9", sums, signature), app.Name + ": a signature cannot be reused for another release tag");
            var other = BuiltInCatalog.Applications.First(a => a.Id != id);
            check(!FamilyReleaseSignatures.Verify(other, tag, sums, signature), app.Name + ": a signature cannot be reused for another app");
            var installer = PackagePolicy.InstallerName(app, V(tag));
            check(FamilyReleaseSignatures.ListedHash(sums, installer) is { Length: 64 }, app.Name + ": the signed list names the installer DegenHub downloads");
            check(FamilyReleaseSignatures.SumsName(app, V(tag)) == (id == "lootdrop" ? "LootDrop-v2-0.8.3-SHA256SUMS.txt" : "SHA256SUMS.txt"), app.Name + ": checksum list name matches the app's releases");
        }
        // RMPCS's one-click Launch takes its installed-file reference from this archive (RMPCS.files.txt in it hashes to 698C3EAA…C333).
        check(FamilyReleaseSignatures.ListedHash(Encoding.UTF8.GetBytes(Published[1].Sums), "RMPCS-v2.0.0-win-x64-portable.zip") == "56cd9ca675f54fef4e1f13fb735dafdf255306b50231902a89e1b508f075e333",
            "RMPCS 2.0.0's signed checksum list names the portable archive that holds its installed-file list");
        check(!FamilyReleaseSignatures.Verify(App("rmpcs"), "v1.0.10", Encoding.UTF8.GetBytes(Published[0].Sums), "not base64!") &&
            !FamilyReleaseSignatures.Verify(App("rmpcs"), "v1.0.10", Encoding.UTF8.GetBytes(Published[0].Sums), Convert.ToBase64String(new byte[64])),
            "Malformed or empty signatures are rejected without throwing");
        var hash = new string('a', 64);
        check(FamilyReleaseSignatures.ListedHash(Encoding.UTF8.GetBytes(hash + " *Setup.exe\r\n"), "Setup.exe") == hash, "Binary-mode sha256sum lines are accepted");
        check(FamilyReleaseSignatures.ListedHash(Encoding.UTF8.GetBytes(hash + "  Setup.exe\n" + new string('b', 64) + "  Setup.exe\n"), "Setup.exe") is null,
            "A checksum list that names the installer twice is refused");
        check(FamilyReleaseSignatures.ListedHash(Encoding.UTF8.GetBytes(hash + "  Setup.exe.bak\n"), "Setup.exe") is null &&
            FamilyReleaseSignatures.ListedHash(Encoding.UTF8.GetBytes(hash + "  setup.exe\n"), "Setup.exe") is null, "Only the exact installer name matches");
        check(FamilyReleaseSignatures.RequiresSignature(App("rmpcs"), V("1.0.9")) && !FamilyReleaseSignatures.RequiresSignature(App("rmpcs"), V("1.0.8")) &&
            FamilyReleaseSignatures.RequiresSignature(App("lootdrop"), V("0.8.4")) && !FamilyReleaseSignatures.RequiresSignature(App("rustyllama"), V("0.3.4")),
            "Every release from an app's first signed release onward needs a signature");
        check(!FamilyReleaseSignatures.AllowsUnsigned(App("rustyllama"), AppAction.Install) && !FamilyReleaseSignatures.AllowsUnsigned(App("lootdrop"), AppAction.Update) &&
            !FamilyReleaseSignatures.AllowsUnsigned(App("rmpcs"), AppAction.Repair) && FamilyReleaseSignatures.AllowsUnsigned(App("rustyllama"), AppAction.Repair),
            "Only a repair of an installed pre-signing version may use an unsigned release, and never one that runs as administrator");

        var root = Path.Combine(Path.GetTempPath(), "DegenHub-signatures-" + Guid.NewGuid().ToString("N"));
        try
        {
            var rusty = App("rustyllama"); byte[] payload = "Signed fixture, never an executable."u8.ToArray();
            var release = Release(rusty, "1.0.0", payload);
            using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var keys = new Dictionary<string, string> { ["rustyllama"] = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo()) };
            byte[] Sign(byte[] sums, string tag) => Encoding.ASCII.GetBytes(Convert.ToBase64String(signer.SignData(FamilyReleaseSignatures.Payload(rusty, tag, sums), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
            var good = Encoding.UTF8.GetBytes(release.Installer!.Sha256 + "  " + release.Installer.Name + "\n");
            async Task<PublisherCheck> Check(Handler handler, ReleaseInfo? selected = null)
            {
                using var client = new HttpClient(handler);
                return await new ManagedPackageDownload(client, root, publisherKeys: keys).VerifyPublisherAsync(rusty, selected ?? release, new Progress<ManagementProgress>(), default);
            }
            async Task Refused(Handler handler, string message)
            {
                try { await Check(handler); check(false, message); }
                catch (InvalidDataException) { check(true, message); }
            }
            var signed = new Handler(good, Sign(good, release.Tag));
            check(await Check(signed) == PublisherCheck.Signed && signed.Paths.SequenceEqual(new[] {
                    "/remicks/RustyLlama/releases/download/v1.0.0/SHA256SUMS.txt", "/remicks/RustyLlama/releases/download/v1.0.0/SHA256SUMS.txt.sig" }),
                "A release whose signed checksum list names the installer's SHA-256 passes the publisher check");
            await Refused(new Handler(good, null), "A signed-era release without a signature is refused");
            await Refused(new Handler(null, null), "A signed-era release without a checksum list is refused");
            await Refused(new Handler(good, Sign(good, "v0.9.0")), "A signature made for another tag is refused");
            var swapped = Encoding.UTF8.GetBytes(new string('c', 64) + "  " + release.Installer.Name + "\n");
            await Refused(new Handler(swapped, Sign(swapped, release.Tag)), "An installer that differs from the signed checksum is refused even when GitHub's digest matches it");
            await Refused(new Handler(good, Sign(good, release.Tag)) { RedirectTo = new Uri("https://example.invalid/SHA256SUMS.txt") }, "Signature downloads follow only approved release redirects");
            var legacy = new Handler(null, null);
            check(await Check(legacy, Release(rusty, "0.3.4", payload)) == PublisherCheck.Unsigned && legacy.Paths.Count == 0,
                "Releases made before the app signed its releases are reported as unsigned without fetching anything");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    private static ReleaseInfo Release(AppDefinition app, string version, byte[] payload)
    {
        var parsed = V(version); var name = PackagePolicy.InstallerName(app, parsed);
        var asset = new ReleaseAsset(name, $"https://github.com/{app.Repository}/releases/download/v{version}/{name}", payload.Length, Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant());
        return new("v" + version, parsed, false, DateTimeOffset.UnixEpoch, payload.Length, "Fixture", asset);
    }
    private sealed class Handler(byte[]? sums, byte[]? signature) : HttpMessageHandler
    {
        public readonly List<string> Paths = [];
        public Uri? RedirectTo { get; init; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath; Paths.Add(path);
            if (RedirectTo is not null && request.RequestUri.Host == "github.com")
            { var moved = new HttpResponseMessage(HttpStatusCode.Found); moved.Headers.Location = RedirectTo; return Task.FromResult(moved); }
            var body = path.EndsWith(".sig", StringComparison.Ordinal) ? signature : path.EndsWith(".txt", StringComparison.Ordinal) ? sums : null;
            return Task.FromResult(body is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        }
    }
}
