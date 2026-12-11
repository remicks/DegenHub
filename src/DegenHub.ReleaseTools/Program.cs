using System.Security.Cryptography;
using System.Text.Json;
using DegenHub.Core;
using DegenHub.Infrastructure;
try
{
    if (args.Length == 6 && args[0] is "manifest" or "manifest-beta")
    {
        var file = new FileInfo(args[1]);
        if (!AppVersion.TryParse(args[2], out var version) || version is null || !long.TryParse(args[3], out var sequence)) throw new InvalidDataException("Version or sequence is invalid.");
        using var input = file.OpenRead(); var now = DateTimeOffset.UtcNow;
        var manifest = new UpdateManifest(1, "degenhub", UpdateManifestVerifier.Repository, "v" + version, version.ToString(), sequence, now, now.AddDays(30),
            args[0] == "manifest-beta" || version.Prerelease.Length > 0 ? "beta" : "stable", "win-x64", file.Name, file.Length,
            Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant(), args[4]);
        UpdateManifestVerifier.ValidateFields(manifest, now);
        using var output = new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(output, manifest, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine("Unsigned manifest created. Inspect the exact package before offline signing.");
    }
    else if (args.Length == 4 && args[0] == "sign")
    {
        if (new FileInfo(args[1]).Length > UpdateManifestVerifier.MaximumManifestBytes) throw new InvalidDataException("Manifest is too large.");
        var raw = File.ReadAllBytes(args[1]); var manifest = StrictJson.Read<UpdateManifest>(raw, UpdateManifestVerifier.MaximumManifestBytes);
        UpdateManifestVerifier.ValidateFields(manifest, DateTimeOffset.UtcNow);
        if (new FileInfo(args[2]).Length > 8192) throw new InvalidDataException("Unexpected key size.");
        using var rsa = RSA.Create(); rsa.ImportFromPem(File.ReadAllText(args[2]));
        if (rsa.KeySize is < 3072 or > 4096) throw new InvalidDataException("Use an approved RSA 3072 or 4096-bit signing key.");
        var signature = new UpdateSignature(UpdateManifestVerifier.KeyId(rsa), "rsa-pss-sha256", Convert.ToBase64String(rsa.SignData(raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pss)));
        using var output = new FileStream(args[3], FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(output, signature); Console.WriteLine("Detached signature created. Private key material was not printed or uploaded.");
    }
    else if (args.Length == 2 && args[0] == "key-id")
    {
        if (new FileInfo(args[1]).Length > 4096) throw new InvalidDataException("Public key is too large.");
        var pem = File.ReadAllText(args[1]);
        if (!pem.StartsWith("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal) || pem.Contains("PRIVATE", StringComparison.Ordinal)) throw new InvalidDataException("Supply a public SPKI PEM only.");
        using var rsa = RSA.Create(); rsa.ImportFromPem(pem); Console.WriteLine(UpdateManifestVerifier.KeyId(rsa));
    }
    else { Console.Error.WriteLine("Usage: manifest <package> <version> <sequence> <sourceCommit> <output> | sign <manifest> <private-key.pem> <output> | key-id <public-key.pem>"); return 2; }
    return 0;
}
catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or CryptographicException or UnauthorizedAccessException)
{ Console.Error.WriteLine("Release metadata operation failed (" + ex.GetType().Name + "). Check inputs locally; no private-key details are logged."); return 1; }
