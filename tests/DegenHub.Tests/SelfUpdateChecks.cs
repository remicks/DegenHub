using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DegenHub.Core;
using DegenHub.Infrastructure;

namespace DegenHub.Tests;
internal static class SelfUpdateChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        using var rsa = RSA.Create(3072);
        var key = new UpdatePublicKey(UpdateManifestVerifier.KeyId(rsa), rsa.ExportSubjectPublicKeyInfoPem());
        var verifier = new UpdateManifestVerifier([key]);
        var now = DateTimeOffset.UtcNow;
        AppVersion.TryParse("0.1.0", out var current);
        byte[] package = Encoding.UTF8.GetBytes("synthetic ZIP payload; staging does not extract it");
        var manifest = new UpdateManifest(1, "degenhub", "remicks/DegenHub", "v0.2.0", "0.2.0", 2,
            now.AddMinutes(-1), now.AddDays(7), "stable", "win-x64", "DegenHub-0.2.0-win-x64.zip", package.Length,
            Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant(), new string('a', 40));
        byte[] Raw(UpdateManifest value) => JsonSerializer.SerializeToUtf8Bytes(value);
        byte[] Sign(byte[] bytes) => JsonSerializer.SerializeToUtf8Bytes(new UpdateSignature(key.Id, "rsa-pss-sha256",
            Convert.ToBase64String(rsa.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))));
        var raw = Raw(manifest); var signature = Sign(raw);
        void Reject(Action action, string name)
        {
            try { action(); } catch (InvalidDataException) { check(true, name); return; }
            throw new InvalidOperationException("FAIL: " + name);
        }
        check(verifier.Verify(raw, signature, manifest.Tag, current!, ReleaseChannel.Stable, now, null).Sequence == 2, "Valid pinned-key manifest authenticates");
        check(verifier.Verify(raw, signature, manifest.Tag, current!, ReleaseChannel.Stable, now,
            new(1, new string('a', 64), DateTimeOffset.MinValue.AddMinutes(1))).Sequence == 2, "Extreme old checkpoint timestamps do not overflow clock comparison");
        Reject(() => new UpdateManifestVerifier([]).Verify(raw, signature, manifest.Tag, current!, ReleaseChannel.Stable, now, null), "Missing trusted keys fail closed");
        Reject(() => verifier.Verify(raw.Concat(new byte[] { 32 }).ToArray(), signature, manifest.Tag, current!, ReleaseChannel.Stable, now, null), "Any manifest-byte tampering fails signature verification");
        using var unknown = RSA.Create(3072);
        var wrongSignature = JsonSerializer.SerializeToUtf8Bytes(new UpdateSignature(key.Id, "rsa-pss-sha256", Convert.ToBase64String(unknown.SignData(raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))));
        Reject(() => verifier.Verify(raw, wrongSignature, manifest.Tag, current!, ReleaseChannel.Stable, now, null), "Untrusted signer cannot impersonate pinned key");
        foreach (var value in new[] {
            manifest with { AppId = "other" }, manifest with { Repository = "attacker/DegenHub" },
            manifest with { Architecture = "linux-x64" }, manifest with { Asset = "../payload.exe" },
            manifest with { ExpiresUtc = now }, manifest with { ExpiresUtc = now.AddDays(40) },
            manifest with { IssuedUtc = now.AddHours(1) }, manifest with { SizeBytes = UpdateManifestVerifier.MaximumPackageBytes + 1 },
            manifest with { Version = "0.1.0", Tag = "v0.1.0", Asset = "DegenHub-0.1.0-win-x64.zip" },
            manifest with { Channel = "beta" }, manifest with { SourceCommit = "not-a-commit" } })
        {
            var bytes = Raw(value);
            Reject(() => verifier.Verify(bytes, Sign(bytes), value.Tag, current!, ReleaseChannel.Stable, now, null), "Signed invalid identity/channel/freshness/version is rejected");
        }
        var duplicate = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(raw).Replace("\"Sequence\":2", "\"Sequence\":2,\"Sequence\":3"));
        Reject(() => verifier.Verify(duplicate, Sign(duplicate), manifest.Tag, current!, ReleaseChannel.Stable, now, null), "Signed duplicate JSON fields are rejected");
        Reject(() => verifier.Verify(raw, signature, manifest.Tag, current!, ReleaseChannel.Stable, now, new(3, new string('b', 64), now)), "Older sequence is rejected");
        Reject(() => verifier.Verify(raw, signature, manifest.Tag, current!, ReleaseChannel.Stable, now, new(2, new string('b', 64), now)), "Reused sequence with different bytes is rejected");
        Reject(() => verifier.Verify(raw, signature, manifest.Tag, current!, ReleaseChannel.Stable, now, new(1, new string('b', 64), now.AddHours(1))), "Backward local clock fails closed");
        foreach (var url in new[] { "http://github.com/remicks/DegenHub/releases/download/v0.2.0/a.zip", "https://github.com.evil.test/a",
            "https://user:password@github.com/remicks/DegenHub/releases/download/v0.2.0/a.zip",
            "https://github.com:444/remicks/DegenHub/releases/download/v0.2.0/a.zip", "https://github.com/attacker/DegenHub/releases/download/v0.2.0/a.zip",
            "https://localhost/file.zip", "https://release-assets.githubusercontent.com.evil.test/file.zip" })
            check(!GitHubUpdateTransport.Allowed(new Uri(url)), "Unapproved update transport URL rejected");
        var temp = Path.Combine(Path.GetTempPath(), "DegenHub-UpdateTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var checkpoint = new UpdateCheckpointStore(Path.Combine(temp, "state"));
            using var client = new HttpClient(new UpdateFixture(raw, signature, package));
            var service = new SelfUpdateService(new(client), verifier, checkpoint, current!, Path.Combine(temp, "cache"));
            var result = await service.CheckAsync(ReleaseChannel.Stable, default);
            check(result.Authenticated && result.DownloadAvailable, "Self-update check verifies signature and persists checkpoint");
            check((await checkpoint.LoadAsync(default))?.Sequence == 2, "Verified high-water checkpoint survives reload");
            check((await checkpoint.LoadAsync(default))!.LastVerifiedUtc <= manifest.IssuedUtc, "Checkpoint records the signed issue time, so a fast local clock cannot lock out later updates");
            var channels = Path.Combine(temp, "channels");
            await UpdateCheckpointStore.ForBeta(channels).SaveAsync(new(9_000_000_000, new string('c', 64), now), default);
            check(await UpdateCheckpointStore.ForStable(channels).LoadAsync(default) is null, "A Beta checkpoint never blocks a lower-numbered Stable release");
            await new UpdateCheckpointStore(Path.Combine(temp, "legacy")).SaveAsync(new(5, new string('d', 64), now), default);
            check((await UpdateCheckpointStore.ForBeta(Path.Combine(temp, "legacy")).LoadAsync(default))?.Sequence == 5, "Beta continues from the pre-0.2.16 shared checkpoint");
            AppVersion.TryParse("0.2.25", out var previousBeta);
            var stable = manifest with { Tag = "v1.0.0", Version = "1.0.0", Sequence = 1_000_000_999,
                Asset = "DegenHub-1.0.0-win-x64.zip" };
            var stableBytes = Raw(stable);
            var transitionBeta = UpdateCheckpointStore.ForBeta(Path.Combine(temp, "beta-to-stable"));
            await transitionBeta.SaveAsync(new(2_025_999, new('d', 64), now.AddMinutes(-2)), default);
            using var stableClient = new HttpClient(new UpdateFixture(stableBytes, Sign(stableBytes), package, tag: stable.Tag));
            var transition = new SelfUpdateService(new(stableClient), verifier, UpdateCheckpointStore.ForStable(Path.Combine(temp, "beta-to-stable")),
                previousBeta!, Path.Combine(temp, "stable-cache"), betaCheckpoints: transitionBeta);
            var fromBeta = await transition.CheckAsync(ReleaseChannel.Beta, default);
            check(fromBeta.Authenticated && fromBeta.LatestVersion == "1.0.0" &&
                (await transition.DownloadAsync(default)).Version == "1.0.0", "Existing Beta subscribers can authenticate and stage the first stable release without changing preference.");
            var linkTarget = Directory.CreateDirectory(Path.Combine(temp, "real")).FullName;
            var link = Path.Combine(temp, "junction");
            // A junction needs no admin rights, unlike a symbolic link.
            using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, linkTarget]) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
                mklink.WaitForExit();
            check(SafeFiles.IsLink(link) && !SafeFiles.IsLink(linkTarget), "Only real links are refused; ordinary and cloud-synced folders stay usable");
            Directory.Delete(link);
            var output = await service.DownloadAsync(default);
            check(File.ReadAllBytes(output.Path).SequenceEqual(package) && output.Version == "0.2.0" && output.Sha256 == manifest.Sha256, "Download stages exact authenticated bytes with their signed identity");
            check(!Directory.EnumerateFiles(Path.Combine(temp, "cache"), "*.partial").Any(), "Successful staging leaves no partial files");
            using var badClient = new HttpClient(new UpdateFixture(raw, signature, package.Select(b => (byte)(b ^ 1)).ToArray()));
            var badService = new SelfUpdateService(new(badClient), verifier, checkpoint, current!, Path.Combine(temp, "bad-cache"));
            await badService.CheckAsync(ReleaseChannel.Stable, default);
            try { await badService.DownloadAsync(default); check(false, "Tampered package"); }
            catch (InvalidDataException) { check(true, "Same-size tampered package is rejected"); }
            check(!Directory.EnumerateFiles(Path.Combine(temp, "bad-cache")).Any(), "Failed package leaves no usable or partial file");
            using var noKeyClient = new HttpClient(new UpdateFixture(raw, signature, package));
            var noKeyService = new SelfUpdateService(new(noKeyClient), new([]), checkpoint, current!, Path.Combine(temp, "no-key-cache"));
            check(!(await noKeyService.CheckAsync(ReleaseChannel.Stable, default)).DownloadAvailable, "Public release metadata cannot authorize download without a pinned key");
            using var betaOnlyClient = new HttpClient(new UpdateFixture(raw, signature, package, prerelease: true));
            var betaOnly = await new SelfUpdateService(new(betaOnlyClient), verifier, new UpdateCheckpointStore(Path.Combine(temp, "beta-only")), current!, Path.Combine(temp, "beta-only-cache")).CheckAsync(ReleaseChannel.Stable, default);
            check(!betaOnly.DownloadAvailable && betaOnly.Status.Contains("every release so far is a beta", StringComparison.Ordinal), "Stable explains that only beta releases exist instead of reporting no release");
            try { await noKeyService.DownloadAsync(default); check(false, "Unchecked download"); }
            catch (InvalidOperationException) { check(true, "Download before authentication is blocked"); }
            await File.WriteAllTextAsync(Path.Combine(temp, "state", "update-checkpoint.json"), "{broken");
            try { await service.CheckAsync(ReleaseChannel.Stable, default); check(false, "Corrupt checkpoint"); }
            catch (InvalidDataException) { check(true, "Corrupt checkpoint is not silently reset"); }
            check(!ExecutionPolicy.CanExecutePackage, "Authenticated staging does not unlock execution");
        }
        finally { Directory.Delete(temp, true); }
    }
    private sealed class UpdateFixture(byte[] manifest, byte[] signature, byte[] package, bool prerelease = false, string tag = "v0.2.0") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var path = request.RequestUri!.AbsolutePath;
            var bytes = path.EndsWith("/releases", StringComparison.Ordinal)
                ? Encoding.UTF8.GetBytes("[{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":" + (prerelease ? "true" : "false") + ",\"assets\":[]}]")
                : path.EndsWith("update-manifest.sig.json", StringComparison.Ordinal) ? signature
                : path.EndsWith("update-manifest.json", StringComparison.Ordinal) ? manifest : package;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }
}
