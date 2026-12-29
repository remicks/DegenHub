using System.Security.Cryptography;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

/// <summary>
/// Checks, authenticates and downloads DegenHub updates. <paramref name="betaCheckpoints"/> keeps Beta's rollback
/// sequence apart from Stable's, so trying Beta never blocks a later Stable release.
/// </summary>
public sealed class SelfUpdateService(GitHubUpdateTransport transport, UpdateManifestVerifier verifier,
    IUpdateCheckpointStore checkpoints, AppVersion currentVersion, string cacheDirectory, TimeProvider? clock = null,
    IUpdateCheckpointStore? betaCheckpoints = null) : ISelfUpdateService
{
    /// <summary>Downloads left behind by a closed or crashed session are removed after this long.</summary>
    public static readonly TimeSpan StaleDownloadAge = TimeSpan.FromDays(1);
    private IUpdateCheckpointStore Store(ReleaseChannel channel) => channel == ReleaseChannel.Beta && betaCheckpoints is not null ? betaCheckpoints : checkpoints;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly string cache = Path.GetFullPath(cacheDirectory);
    private byte[]? manifestBytes, signatureBytes;
    private string? tag;
    private ReleaseChannel checkedChannel;
    public async Task<SelfUpdateResult> CheckAsync(ReleaseChannel channel, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(channel)) throw new ArgumentException("Invalid update channel.");
        await gate.WaitAsync(cancellationToken);
        try
        {
            manifestBytes = null; signatureBytes = null; tag = null;
            RemoveStaleDownloads();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(45));
            var json = await transport.GetBytesAsync(new("https://api.github.com/repos/remicks/DegenHub/releases?per_page=100"), 4 * 1024 * 1024, deadline.Token).ConfigureAwait(false);
            var definition = new AppDefinition("degenhub", "DegenHub", "", UpdateManifestVerifier.Repository, "DegenHub.App.exe", InstallerFamily.Custom, "DegenHub", "");
            var result = GitHubReleaseDiscovery.Parse(json, definition, channel);
            if (result.Release is not { } release)
                return new(channel == ReleaseChannel.Stable && GitHubReleaseDiscovery.Parse(json, definition, ReleaseChannel.Beta).Release is not null
                    ? "No stable DegenHub release has been published yet; every release so far is a beta. Choose the Beta channel in Settings and save to get in-app updates."
                    : "No DegenHub release found in the selected channel.", "Unavailable", false, false) { MetadataCheckSucceeded = true };
            if (release.Version.CompareTo(currentVersion) <= 0) return new("You are using the latest version found in this channel.", release.Version.ToString(), false, false) { MetadataCheckSucceeded = true };
            if (!verifier.HasTrustedKeys) return new("A newer release is listed, but no trusted publisher key is configured. Downloads and installation are blocked.", release.Version.ToString(), false, false);
            var raw = await transport.GetBytesAsync(AssetUri(release.Tag, "update-manifest.json"), UpdateManifestVerifier.MaximumManifestBytes, deadline.Token).ConfigureAwait(false);
            var signature = await transport.GetBytesAsync(AssetUri(release.Tag, "update-manifest.sig.json"), 2048, deadline.Token).ConfigureAwait(false);
            var now = time.GetUtcNow();
            var store = Store(channel);
            var manifest = verifier.Verify(raw, signature, release.Tag, currentVersion, channel, now, await store.LoadAsync(deadline.Token).ConfigureAwait(false));
            if (manifest.Version != release.Version.ToString() || release.Prerelease && manifest.Channel != "beta") throw new InvalidDataException("Signed and discovered release identity disagree.");
            // Record the signed issue time, never a later local time: a clock that ran fast once must not lock out every later update.
            await store.SaveAsync(new(manifest.Sequence, Hash(raw), manifest.IssuedUtc < now ? manifest.IssuedUtc : now), deadline.Token).ConfigureAwait(false);
            manifestBytes = raw; signatureBytes = signature; tag = release.Tag; checkedChannel = channel;
            return new("DegenHub " + manifest.Version + " is available and its publisher signature is verified.", manifest.Version, true, true);
        }
        finally { gate.Release(); }
    }
    public async Task<VerifiedUpdatePackage> DownloadAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (manifestBytes is null || signatureBytes is null || tag is null) throw new InvalidOperationException("Authenticate an update before downloading.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromMinutes(15));
            async Task<UpdateManifest> Verify() => verifier.Verify(manifestBytes, signatureBytes, tag, currentVersion, checkedChannel, time.GetUtcNow(),
                await Store(checkedChannel).LoadAsync(deadline.Token).ConfigureAwait(false));
            var manifest = await Verify().ConfigureAwait(false);
            return await StageAsync(manifest, Verify, deadline.Token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    /// <summary>Downloads the exact current release only for comparison against existing program bytes.</summary>
    public async Task<VerifiedPortableInventory> DownloadInstalledInventoryAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromMinutes(15));
            var installedTag = "v" + currentVersion;
            var raw = await transport.GetBytesAsync(AssetUri(installedTag, "update-manifest.json"), UpdateManifestVerifier.MaximumManifestBytes, deadline.Token).ConfigureAwait(false);
            var signature = await transport.GetBytesAsync(AssetUri(installedTag, "update-manifest.sig.json"), 2048, deadline.Token).ConfigureAwait(false);
            Task<UpdateManifest> Verify() => Task.FromResult(verifier.VerifyInstalledInventory(raw, signature, currentVersion, time.GetUtcNow()));
            var manifest = await Verify().ConfigureAwait(false);
            // This path does not alter or clear either high-water checkpoint or the staged newer-release identity.
            var staged = await StageAsync(manifest, Verify, deadline.Token).ConfigureAwait(false);
            return new(staged.Path, staged.Version, staged.SizeBytes, staged.Sha256);
        }
        finally { gate.Release(); }
    }

    private async Task<VerifiedUpdatePackage> StageAsync(UpdateManifest manifest, Func<Task<UpdateManifest>> reverify, CancellationToken token)
    {
        string? temporary = null; bool owned = false;
        try
        {
            UpdateCheckpointStore.SafePath(cache); Directory.CreateDirectory(cache); UpdateCheckpointStore.SafePath(cache);
            if (new DriveInfo(Path.GetPathRoot(cache)!).AvailableFreeSpace < manifest.SizeBytes + 64L * 1024 * 1024) throw new IOException("Insufficient free space.");
            temporary = Path.Combine(cache, "update-" + Guid.NewGuid().ToString("N") + ".partial");
            using var response = await transport.OpenAsync(AssetUri(manifest.Tag, manifest.Asset), token).ConfigureAwait(false);
            if (response.Content.Headers.ContentLength is long length && length != manifest.SizeBytes) throw new InvalidDataException("Package length mismatch.");
            await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long total = 0;
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                owned = true; byte[] buffer = new byte[65536]; int count;
                while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                {
                    total += count; if (total > manifest.SizeBytes) throw new InvalidDataException("Package exceeded signed size.");
                    hash.AppendData(buffer, 0, count); await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                }
                if (total != manifest.SizeBytes || Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() != manifest.Sha256) throw new InvalidDataException("Package hash or length mismatch.");
                await output.FlushAsync(token).ConfigureAwait(false); output.Flush(true);
            }
            await reverify().ConfigureAwait(false);
            token.ThrowIfCancellationRequested(); UpdateCheckpointStore.SafePath(cache);
            var target = Path.Combine(cache, "verified-" + Guid.NewGuid().ToString("N") + ".zip");
            File.Move(temporary, target); temporary = null;
            return new(target, manifest.Version, manifest.SizeBytes, manifest.Sha256);
        }
        finally
        {
            if (owned && temporary is not null) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }
    public static Uri AssetUri(string tag, string filename)
    {
        if (!AppVersion.TryParse(tag, out var version) || tag != "v" + version || string.IsNullOrEmpty(filename) ||
            filename.Contains('/') || filename.Contains('\\') || filename.Contains("..") ||
            filename.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-'))) throw new InvalidDataException("Unexpected asset identity.");
        return new($"https://github.com/remicks/DegenHub/releases/download/{tag}/{filename}");
    }
    private void RemoveStaleDownloads()
    {
        try
        {
            if (!Directory.Exists(cache)) return;
            UpdateCheckpointStore.SafePath(cache);
            var cutoff = time.GetUtcNow().UtcDateTime - StaleDownloadAge;
            foreach (var pattern in new[] { "update-*.partial", "verified-*.zip" })
                foreach (var file in Directory.EnumerateFiles(cache, pattern, SearchOption.TopDirectoryOnly))
                    if (File.GetLastWriteTimeUtc(file) < cutoff) { try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
