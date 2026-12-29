using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

public sealed record UpdatePublicKey(
    [property: JsonRequired] string Id, [property: JsonRequired] string PublicKeyPem);
public sealed record UpdateKeySet([property: JsonRequired] UpdatePublicKey[] Keys);
public sealed record UpdateSignature(
    [property: JsonRequired] string KeyId,
    [property: JsonRequired] string Algorithm,
    [property: JsonRequired] string Signature);

/// <summary>Experimental exact-byte target verification. This is not a TUF client or an execution authorization.</summary>
public sealed class UpdateManifestVerifier
{
    public const int MaximumManifestBytes = 16384;
    public const long MaximumPackageBytes = 512L * 1024 * 1024;
    public const string Repository = "remicks/DegenHub";
    private readonly Dictionary<string, string> keys = new(StringComparer.Ordinal);
    public bool HasTrustedKeys => keys.Count > 0;
    public UpdateManifestVerifier(IEnumerable<UpdatePublicKey> publicKeys)
    {
        foreach (var key in publicKeys.Take(9))
        {
            if (keys.Count >= 8 || key is null || key.PublicKeyPem is null || key.PublicKeyPem.Length > 4096 ||
                !key.PublicKeyPem.StartsWith("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal) ||
                key.PublicKeyPem.Contains("PRIVATE", StringComparison.Ordinal))
                throw new InvalidDataException("Invalid public trust key.");
            using var rsa = RSA.Create();
            rsa.ImportFromPem(key.PublicKeyPem);
            if (rsa.KeySize is < 3072 or > 4096 || key.Id != KeyId(rsa) || !keys.TryAdd(key.Id, key.PublicKeyPem))
                throw new InvalidDataException("Unapproved or duplicate public key.");
        }
    }
    public static string KeyId(RSA rsa) => Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo())).ToLowerInvariant();
    public UpdateManifest Verify(byte[] manifestBytes, byte[] signatureBytes, string expectedTag,
        AppVersion currentVersion, ReleaseChannel channel, DateTimeOffset now, UpdateCheckpoint? checkpoint)
    {
        var manifest = VerifySignature(manifestBytes, signatureBytes);
        ValidateFields(manifest, now);
        if (manifest.Tag != expectedTag || !AppVersion.TryParse(manifest.Version, out var version) || version is null ||
            version.CompareTo(currentVersion) <= 0 || channel == ReleaseChannel.Stable && manifest.Channel != "stable")
            throw new InvalidDataException("Update identity, channel or version does not match.");
        var hash = Convert.ToHexString(SHA256.HashData(manifestBytes)).ToLowerInvariant();
        if (checkpoint is not null &&
            (manifest.Sequence < checkpoint.Sequence ||
             manifest.Sequence == checkpoint.Sequence && hash != checkpoint.ManifestSha256 ||
             checkpoint.LastVerifiedUtc - now > TimeSpan.FromMinutes(5)))
            throw new InvalidDataException("Update rollback, sequence reuse or backward clock detected.");
        return manifest;
    }
    /// <summary>
    /// Authenticates historical inventory only, never an update or execution. Exact running-release identity
    /// is required. An expired release can establish ownership of bytes already present; the incoming
    /// update still must pass the ordinary freshness, newer-version and checkpoint policy.
    /// </summary>
    public UpdateManifest VerifyInstalledInventory(byte[] manifestBytes, byte[] signatureBytes, AppVersion installedVersion, DateTimeOffset now)
    {
        var manifest = VerifySignature(manifestBytes, signatureBytes);
        ValidateFields(manifest, now, historicalInventory: true);
        if (manifest.Version != installedVersion.ToString() || manifest.Tag != "v" + installedVersion)
            throw new InvalidDataException("Inventory does not identify the installed DegenHub version.");
        return manifest;
    }

    private UpdateManifest VerifySignature(byte[] manifestBytes, byte[] signatureBytes)
    {
        if (!HasTrustedKeys) throw new InvalidDataException("No trusted update signing key is configured.");
        if (manifestBytes.Length is 0 or > MaximumManifestBytes) throw new InvalidDataException("Manifest is too large.");
        var signature = StrictJson.Read<UpdateSignature>(signatureBytes, 2048);
        if (signature.Algorithm != "rsa-pss-sha256" || signature.KeyId is null ||
            !keys.TryGetValue(signature.KeyId, out var pem) || signature.Signature is null || signature.Signature.Length > 700)
            throw new InvalidDataException("Signature uses an unknown key or algorithm.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(signature.Signature); }
        catch (FormatException ex) { throw new InvalidDataException("Signature is malformed.", ex); }
        using var rsa = RSA.Create(); rsa.ImportFromPem(pem);
        if (bytes.Length != rsa.KeySize / 8 || !rsa.VerifyData(manifestBytes, bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw new InvalidDataException("Manifest signature verification failed.");
        return StrictJson.Read<UpdateManifest>(manifestBytes, MaximumManifestBytes);
    }

    public static void ValidateFields(UpdateManifest value, DateTimeOffset now) => ValidateFields(value, now, historicalInventory: false);
    private static void ValidateFields(UpdateManifest value, DateTimeOffset now, bool historicalInventory)
    {
        if (value.SchemaVersion != 1 || value.AppId != "degenhub" || value.Repository != Repository ||
            !AppVersion.TryParse(value.Version, out var version) || version is null || value.Tag != "v" + version ||
            value.Channel is not ("stable" or "beta") || value.Channel == "stable" && version.Prerelease.Length != 0 ||
            value.Architecture != "win-x64" || value.Asset != $"DegenHub-{version}-win-x64.zip" ||
            value.Sequence is <= 0 or > 9007199254740991 || value.SizeBytes is <= 0 or > MaximumPackageBytes ||
            value.Sha256 is null || !Regex.IsMatch(value.Sha256, @"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant) ||
            value.SourceCommit is null || !Regex.IsMatch(value.SourceCommit, @"\A[a-f0-9]{40}\z", RegexOptions.CultureInvariant) ||
            value.IssuedUtc - now > TimeSpan.FromMinutes(5) || (!historicalInventory && value.ExpiresUtc <= now) || value.ExpiresUtc <= value.IssuedUtc ||
            value.ExpiresUtc - value.IssuedUtc > TimeSpan.FromDays(30))
            throw new InvalidDataException("Update manifest violates identity, size, freshness or version policy.");
    }
}
