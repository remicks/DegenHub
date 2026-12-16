using System.Security.Cryptography;
using System.Text;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

/// <summary>What the publisher check established for a family-app installer.</summary>
public enum PublisherCheck
{
    /// <summary>The release's checksum list is signed with the app's pinned key and lists this installer's SHA-256.</summary>
    Signed,
    /// <summary>The release predates the app's signed releases, so only GitHub's own checksum covers it.</summary>
    Unsigned
}

/// <summary>
/// Publisher authentication for the family apps' installers. RMPCS, LootDrop and RustyLlama each sign every release's
/// checksum list offline with their own ECDSA P-256 key (their Sign-Release.ps1) and publish the signature next to it.
/// The public keys are pinned below, so an installer uploaded by someone who controls only GitHub (the account, a
/// token or a release workflow) fails this check even when GitHub's own digest matches it. The signed text names the
/// repository and the tag, so a signature can't be moved to another app or release.
/// </summary>
public static class FamilyReleaseSignatures
{
    public const int MaximumSumsBytes = 64 * 1024, MaximumSignatureBytes = 1024;
    /// <param name="PublicKey">SubjectPublicKeyInfo, base64. Copied from the app's own UpdateSignature.cs.</param>
    /// <param name="FirstSigned">The app's first release with a signed checksum list. Every later release must be signed.</param>
    public sealed record Publisher(string PublicKey, AppVersion FirstSigned, Func<AppVersion, string> SumsName);
    public static IReadOnlyDictionary<string, Publisher> Publishers { get; } = new Dictionary<string, Publisher>(StringComparer.Ordinal)
    {
        ["rmpcs"] = new("MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE1DZ7vc8RWOeKifQ865oYaGml2pMqTtC6G5JmYEy7v5opF8LLXtfB6eZl1/LiLIJ00V8GzIlkGtYcbS79JbEKAQ==",
            Version("1.0.9"), _ => "SHA256SUMS.txt"),
        ["lootdrop"] = new("MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEp9W4gyJhrcn81Av+Rc5sm5WKYKeF7kouaapxu0XpBpb9sLyaSK1kS9e90/d0wasrE8ShqRtoLVX/Dlqn9lw7Hg==",
            Version("0.8.3"), version => "LootDrop-v2-" + version + "-SHA256SUMS.txt"),
        ["rustyllama"] = new("MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEyfPxZrtkZyf7PgOlybAO8G3moCtp1hs4pZmQsUylaWNB+gJASTUB/yspQlXeTNOr1XAu1OSfHOSGh2P0jAlZdQ==",
            Version("0.3.5"), _ => "SHA256SUMS.txt")
    };
    private static AppVersion Version(string text) => AppVersion.TryParse(text, out var value) ? value! : throw new InvalidDataException("Invalid built-in version.");

    public static Publisher For(AppDefinition app) =>
        BuiltInCatalog.Applications.Contains(app) && Publishers.TryGetValue(app.Id, out var publisher) ? publisher : throw new InvalidDataException("Unsupported application.");
    /// <summary>True when this release must carry a valid signature. Older releases were published before signing began.</summary>
    public static bool RequiresSignature(AppDefinition app, AppVersion version) => version.CompareTo(For(app).FirstSigned) >= 0;
    /// <summary>
    /// True when a release from before the app signed its releases may still be used for <paramref name="action"/>. A fresh
    /// install or an update never takes one, so someone who controls only GitHub can't get an old installer run that way.
    /// Repair of the exact installed version may, after a clear warning, but never with an installer that runs with
    /// administrator rights (the RMPCS bootstrapper).
    /// </summary>
    public static bool AllowsUnsigned(AppDefinition app, AppAction action) =>
        action == AppAction.Repair && app.Installer != InstallerFamily.MsiBootstrapper;
    /// <summary>Why an unsigned release was refused for <paramref name="action"/>. Nothing has been downloaded or run at that point.</summary>
    public static string UnsignedRefusal(AppDefinition app, AppVersion version, AppAction action) =>
        app.Name + " " + version + " was published before " + app.Name + " signed its releases, " + (action == AppAction.Repair
            ? "and its installer runs with administrator rights, so DegenHub won't run it. Update " + app.Name + " to a signed release instead."
            : "so DegenHub won't " + (action == AppAction.Install ? "install" : "update to") + " it. Installs and updates use only releases signed with the publisher's key.") +
        " Nothing was downloaded or run.";
    public static string SumsName(AppDefinition app, AppVersion version) => For(app).SumsName(version);
    public static string SignatureName(AppDefinition app, AppVersion version) => SumsName(app, version) + ".sig";

    /// <summary>Must match Get-Payload in each app's Sign-Release.ps1 and Payload() in its UpdateSignature.cs.</summary>
    public static byte[] Payload(AppDefinition app, string tag, byte[] sums) =>
        [.. Encoding.UTF8.GetBytes(app.Repository + " update signature v1\n" + tag + "\n"), .. sums];

    /// <summary>Checks a base64 IEEE P1363 ECDSA P-256 signature over the payload. Never throws for bad input.</summary>
    public static bool Verify(AppDefinition app, string tag, byte[] sums, string signature, string? publicKey = null)
    {
        if (string.IsNullOrWhiteSpace(signature) || signature.Length > MaximumSignatureBytes || sums.Length is 0 or > MaximumSumsBytes) return false;
        byte[] raw;
        try { raw = Convert.FromBase64String(signature.Trim()); }
        catch (FormatException) { return false; }
        if (raw.Length != 64) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey ?? For(app).PublicKey), out _);
            return key.KeySize == 256 && key.VerifyData(Payload(app, tag, sums), raw, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return false; }
    }

    /// <summary>
    /// Finds the SHA-256 listed for <paramref name="fileName"/> in a sha256sum-style list ("hash  name" or "hash *name",
    /// LF or CRLF). Returns null unless exactly one well-formed line names the file.
    /// </summary>
    public static string? ListedHash(byte[] sums, string fileName)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(sums); }
        catch (DecoderFallbackException) { return null; }
        string? found = null;
        foreach (var raw in text.TrimStart('﻿').Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length < 67 || line[64] != ' ' || line[65] is not (' ' or '*')) continue;
            if (!string.Equals(line[66..], fileName, StringComparison.Ordinal)) continue;
            var hash = line[..64];
            if (!hash.All(char.IsAsciiHexDigit) || found is not null) return null;
            found = hash.ToLowerInvariant();
        }
        return found;
    }
}
