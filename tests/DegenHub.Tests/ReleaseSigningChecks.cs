using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DegenHub.Core;
using DegenHub.Infrastructure;

namespace DegenHub.Tests;

/// <summary>
/// The pinned publisher key and the offline signing script (scripts/Sign-Release.ps1). Synthetic signatures use
/// throwaway keys; the real private key never leaves the maintainer's PC.
/// </summary>
internal static class ReleaseSigningChecks
{
    public static void Run(Action<bool, string> check)
    {
        var root = RepositoryRoot();
        var keys = StrictJson.Read<UpdateKeySet>(File.ReadAllBytes(Path.Combine(root, "src", "DegenHub.App", "Assets", "update-trust.json")), 16384).Keys;
        var pinned = new UpdateManifestVerifier(keys);
        using (var real = RSA.Create()) { real.ImportFromPem(keys.Single().PublicKeyPem); check(pinned.HasTrustedKeys && keys.Length == 1 && real.KeySize == 3072, "Exactly one RSA 3072 publisher key is pinned, and its id is its SPKI fingerprint"); }

        // The script writes the signature JSON by hand; it must read back exactly like ReleaseTools' output.
        using var throwaway = RSA.Create(3072);
        var id = UpdateManifestVerifier.KeyId(throwaway);
        var now = DateTimeOffset.UtcNow;
        AppVersion.TryParse("0.2.14", out var current);
        var package = Encoding.UTF8.GetBytes("synthetic package");
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new UpdateManifest(1, "degenhub", UpdateManifestVerifier.Repository, "v0.2.15", "0.2.15", 2015999, now.AddMinutes(-1), now.AddDays(29),
            "beta", "win-x64", "DegenHub-0.2.15-win-x64.zip", package.Length, Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant(), new string('b', 40)));
        var scriptSignature = Encoding.UTF8.GetBytes("{\"KeyId\":\"" + id + "\",\"Algorithm\":\"rsa-pss-sha256\",\"Signature\":\"" +
            Convert.ToBase64String(throwaway.SignData(manifest, HashAlgorithmName.SHA256, RSASignaturePadding.Pss)) + "\"}");
        var verifier = new UpdateManifestVerifier([new UpdatePublicKey(id, throwaway.ExportSubjectPublicKeyInfoPem())]);
        check(verifier.Verify(manifest, scriptSignature, "v0.2.15", current!, ReleaseChannel.Beta, now, null).Version == "0.2.15", "The signing script's signature format verifies like ReleaseTools' output");
        var refused = false;
        try { pinned.Verify(manifest, scriptSignature, "v0.2.15", current!, ReleaseChannel.Beta, now, null); } catch (InvalidDataException) { refused = true; }
        check(refused, "A signature from any other key is refused by the shipped trust list");

        var script = File.ReadAllText(Path.Combine(root, "scripts", "Sign-Release.ps1"));
        check(script.Contains("'{\"KeyId\":\"' + $pinned.Id + '\",\"Algorithm\":\"rsa-pss-sha256\",\"Signature\":\"' + $signature + '\"}'", StringComparison.Ordinal) &&
            script.Contains("RSASignaturePadding]::Pss", StringComparison.Ordinal) && !script.Contains("BEGIN PRIVATE KEY", StringComparison.Ordinal) && !script.Contains("--latest", StringComparison.Ordinal),
            "Sign-Release.ps1 signs the exact manifest bytes with RSA-PSS, writes the same JSON, holds no key and keeps betas as prereleases");
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "beta-release.yml"));
        check(workflow.Contains("artifacts/beta/update-manifest.json", StringComparison.Ordinal) && workflow.Contains("--draft --prerelease", StringComparison.Ordinal) && workflow.Contains("DegenHubReleaseChannel", StringComparison.Ordinal) &&
            workflow.Contains('"' + "manifest" + '"', StringComparison.Ordinal) && script.Contains("Draft prerelease status", StringComparison.Ordinal) &&
            !workflow.Contains("--draft=false", StringComparison.Ordinal) && !workflow.Contains("discord-release.yml", StringComparison.Ordinal),
            "The stable and beta flows both stop at a draft with an unsigned manifest; publishing and the announcement happen only after offline signing");
        var announce = File.ReadAllText(Path.Combine(root, "scripts", "Announce-Release.ps1"));
        check(announce.Contains("'update-manifest.sig.json'", StringComparison.Ordinal), "Discord announces a release only once its manifest signature is uploaded");
    }

    /// <summary>--verify-release &lt;tag&gt; &lt;manifest&gt; &lt;signature&gt;: checks a real release against the shipped trust list.</summary>
    public static int VerifyRelease(string tag, string manifestPath, string signaturePath)
    {
        var keys = StrictJson.Read<UpdateKeySet>(File.ReadAllBytes(Path.Combine(RepositoryRoot(), "src", "DegenHub.App", "Assets", "update-trust.json")), 16384).Keys;
        AppVersion.TryParse("0.0.1", out var oldest);
        var manifest = new UpdateManifestVerifier(keys).Verify(File.ReadAllBytes(manifestPath), File.ReadAllBytes(signaturePath), tag, oldest!, ReleaseChannel.Beta, DateTimeOffset.UtcNow, null);
        Console.WriteLine($"VERIFIED {manifest.Tag}: {manifest.Asset}, {manifest.SizeBytes} bytes, SHA-256 {manifest.Sha256}, commit {manifest.SourceCommit}, expires {manifest.ExpiresUtc:yyyy-MM-dd}");
        return 0;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DegenHub.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
