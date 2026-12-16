using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

/// <summary>
/// Downloads a family-app installer and checks its size and SHA-256. <see cref="VerifyPublisherAsync"/> checks the
/// publisher's offline signature first; the caller still obtains explicit consent before anything runs.
/// <paramref name="publisherKeys"/> replaces the pinned publisher keys, by app id, for isolated checks only.
/// </summary>
public sealed class ManagedPackageDownload(HttpClient client, string cacheDirectory, TimeProvider? clock = null,
    Func<TimeSpan, CancellationToken, Task>? retryDelay = null, IReadOnlyDictionary<string, string>? publisherKeys = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private const int MaximumAttempts = 3;
    private sealed class PartialState { public string? StrongTag; }
    private sealed class TransientResponse(HttpStatusCode status, TimeSpan? retryAfter)
        : HttpRequestException("Temporary installer download response: " + (int)status + ".", null, status)
    { public TimeSpan? RetryAfter { get; } = retryAfter; }
    private static bool Transient(HttpRequestException error) => error is TransientResponse ||
        error.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.ResponseEnded;
    /// <summary>
    /// Fetches the release's signed checksum list from the same official release, checks the signature with the app's
    /// pinned key and requires the listed SHA-256 to equal the installer's. Releases made before the app signed its
    /// releases return <see cref="PublisherCheck.Unsigned"/>; any later release without a valid signature is refused.
    /// </summary>
    public async Task<PublisherCheck> VerifyPublisherAsync(AppDefinition app, ReleaseInfo release, IProgress<ManagementProgress> progress, CancellationToken token)
    {
        PackagePolicy.Validate(app, release);
        if (!FamilyReleaseSignatures.RequiresSignature(app, release.Version)) return PublisherCheck.Unsigned;
        progress.Report(new(app.Name, "Checking the publisher signature"));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var sums = await SignedSumsAsync(app, release.Tag, release.Version, deadline.Token).ConfigureAwait(false);
        if (FamilyReleaseSignatures.ListedHash(sums, release.Installer!.Name) != release.Installer.Sha256)
            throw new InvalidDataException("The installer on GitHub does not match " + app.Name + "'s signed checksum list. Nothing was downloaded or run.");
        return PublisherCheck.Signed;
    }
    /// <summary>Fetches a release's checksum list and its signature, and returns the list only if the app's pinned key signed it for this tag.</summary>
    private async Task<byte[]> SignedSumsAsync(AppDefinition app, string tag, AppVersion version, CancellationToken token)
    {
        string sumsName = FamilyReleaseSignatures.SumsName(app, version), signatureName = FamilyReleaseSignatures.SignatureName(app, version);
        var sums = await FetchSmallAsync(app, tag, sumsName, FamilyReleaseSignatures.MaximumSumsBytes, token).ConfigureAwait(false);
        var signature = await FetchSmallAsync(app, tag, signatureName, FamilyReleaseSignatures.MaximumSignatureBytes, token).ConfigureAwait(false);
        string? key = null;
        if (publisherKeys is not null && !publisherKeys.TryGetValue(app.Id, out key)) throw new InvalidDataException("No publisher key for this application.");
        string text;
        try { text = new System.Text.UTF8Encoding(false, true).GetString(signature); }
        catch (System.Text.DecoderFallbackException) { text = ""; }
        if (!FamilyReleaseSignatures.Verify(app, tag, sums, text, key))
            throw new InvalidDataException(app.Name + " " + version + "'s checksum list is not signed with its publisher's key. Nothing was downloaded or run.");
        return sums;
    }

    private sealed record RmpcsRuntimeReference(string Tag, string Digest);
    private RmpcsRuntimeReference? lastRmpcsRuntimeReference;
    public const string RmpcsRuntimeInventoryName = "RMPCS.files.txt";
    /// <summary>Gets only the small checksum list and signature for an exact stable RMPCS release.
    /// The publisher-listed hash is compared to the installed inventory by the held-file verifier.</summary>
    public async Task<string> SignedRmpcsRuntimeDigestAsync(AppDefinition app, AppVersion version, CancellationToken token)
    {
        if (!BuiltInCatalog.Applications.Contains(app) || app.Id != "rmpcs" || version.Prerelease.Length != 0 ||
            !FamilyReleaseSignatures.RequiresSignature(app, version)) throw new InvalidDataException("Unsupported launch proof.");
        token.ThrowIfCancellationRequested();
        var tag = "v" + version;
        // Keep at most one already-authenticated exact tag in process; never read a persisted digest.
        var known = Volatile.Read(ref lastRmpcsRuntimeReference);
        if (known?.Tag == tag) return known.Digest;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        var sums = await SignedSumsAsync(app, tag, version, deadline.Token).ConfigureAwait(false);
        var digest = FamilyReleaseSignatures.ListedHash(sums, RmpcsRuntimeInventoryName)?.ToUpperInvariant()
            ?? throw new InvalidDataException("The signed RMPCS release does not list its installed runtime inventory.");
        Volatile.Write(ref lastRmpcsRuntimeReference, new(tag, digest));
        return digest;
    }

    private async Task<byte[]> FetchSmallAsync(AppDefinition app, string tag, string name, int maximum, CancellationToken token)
    {
        var uri = new Uri($"https://github.com/{app.Repository}/releases/download/{tag}/{name}");
        for (int redirect = 0; redirect <= 5; redirect++)
        {
            if (!Allowed(uri, app.Repository)) throw new InvalidDataException("Signature redirect is not approved.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("DegenHub");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                var location = response.Headers.Location ?? throw new InvalidDataException("Missing signature redirect.");
                uri = location.IsAbsoluteUri ? location : new Uri(uri, location); continue;
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new InvalidDataException(app.Name + " " + tag + " has no signed checksum list (" + name + "). Nothing was downloaded or run.");
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > maximum) throw new InvalidDataException("The signed checksum list is too large.");
            await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            return await SafeFiles.ReadBoundedAsync(input, maximum, "The signed checksum list is too large.", token).ConfigureAwait(false);
        }
        throw new InvalidDataException("Too many signature redirects.");
    }
    public async Task<string> DownloadAsync(AppDefinition app, ReleaseInfo release, IProgress<ManagementProgress> progress, CancellationToken token)
    {
        PackagePolicy.Validate(app, release);
        var asset = release.Installer!;
        UpdateCheckpointStore.SafePath(cacheDirectory); Directory.CreateDirectory(cacheDirectory); UpdateCheckpointStore.SafePath(cacheDirectory);
        var directory = Path.Combine(cacheDirectory, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, asset.Name);
        bool complete = false, created = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(20));
        try
        {
            UpdateCheckpointStore.SafePath(directory);
            await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, true);
            created = true;
            var partial = new PartialState();
            for (int attempt = 1; attempt <= MaximumAttempts; attempt++)
            {
                deadline.Token.ThrowIfCancellationRequested();
                try
                {
                    await DownloadAttemptAsync(app, asset, output, partial, attempt, progress, deadline.Token).ConfigureAwait(false);
                    await output.DisposeAsync().ConfigureAwait(false);
                    complete = true; return path;
                }
                catch (HttpRequestException error) when (attempt < MaximumAttempts && Transient(error))
                {
                    // Partial bytes stay exclusively held; no saved resume state is ever loaded.
                    if (partial.StrongTag is null || output.Length is <= 0 || output.Length >= asset.Size)
                    { output.SetLength(0); partial.StrongTag = null; }
                    var delay = TimeSpan.FromSeconds(attempt);
                    if (error is TransientResponse { RetryAfter: { } requested } && requested > delay) delay = requested;
                    progress.Report(new(app.Name, $"Retrying installer download (attempt {attempt + 1}/{MaximumAttempts})", output.Length, asset.Size));
                    if (retryDelay is not null) await retryDelay(delay, deadline.Token).ConfigureAwait(false);
                    else await Task.Delay(delay, time, deadline.Token).ConfigureAwait(false);
                }
            }
            throw new InvalidOperationException("Download attempt limit exceeded.");
        }
        // Failed CreateNew grants no ownership of an existing file or directory contents.
        finally { if (!complete && created) { try { File.Delete(path); Directory.Delete(directory); } catch (IOException) { } catch (UnauthorizedAccessException) { } } }
    }
    private async Task DownloadAttemptAsync(AppDefinition app, ReleaseAsset asset, FileStream output, PartialState partial, int attempt,
        IProgress<ManagementProgress> progress, CancellationToken token)
    {
        var uri = new Uri(asset.Url);
        long offset = partial.StrongTag is not null ? output.Length : 0;
        HttpResponseMessage? response = null;
        for (int redirect = 0; redirect <= 5; redirect++)
        {
            if (!Allowed(uri, app.Repository)) throw new InvalidDataException("Installer redirect is not approved.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("DegenHub");
            request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
            if (offset > 0)
            {
                request.Headers.Range = new RangeHeaderValue(offset, null);
                request.Headers.IfRange = new RangeConditionHeaderValue(new EntityTagHeaderValue(partial.StrongTag!));
            }
            try { response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false); }
            catch (OperationCanceledException error) when (!token.IsCancellationRequested)
            { throw new HttpRequestException(HttpRequestError.ConnectionError, "Installer request timed out.", error); }
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                var location = response.Headers.Location; response.Dispose(); response = null;
                if (location is null) throw new InvalidDataException("Missing installer redirect.");
                uri = location.IsAbsoluteUri ? location : new Uri(uri, location); continue;
            }
            break;
        }
        using var reply = response ?? throw new InvalidDataException("Too many installer redirects.");
        if (reply.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && offset > 0)
        {
            output.SetLength(0); partial.StrongTag = null;
            throw new TransientResponse(reply.StatusCode, null);
        }
        if (reply.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError or
            HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
        {
            System.Net.Http.Headers.RetryConditionHeaderValue? after;
            try { after = reply.Headers.RetryAfter; }
            catch (FormatException error) { throw new InvalidDataException("Invalid installer retry response.", error); }
            TimeSpan? requested = after?.Delta ?? (after?.Date is { } date ? date - time.GetUtcNow() : null);
            // Long rate-limit windows need a later explicit attempt, not a busy/background wait.
            if (requested is null || requested <= TimeSpan.FromSeconds(30)) throw new TransientResponse(reply.StatusCode, requested);
        }
        reply.EnsureSuccessStatusCode();
        // Reject encoded/multipart representations rather than combining ambiguous byte offsets.
        if (reply.Content.Headers.ContentEncoding.Any(e => !e.Equals("identity", StringComparison.OrdinalIgnoreCase)) ||
            reply.Content.Headers.ContentType?.MediaType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) == true)
            throw new InvalidDataException("Installer transfer representation is unsupported.");
        EntityTagHeaderValue? tag;
        ContentRangeHeaderValue? range;
        try { tag = reply.Headers.ETag; range = reply.Content.Headers.ContentRange; }
        catch (FormatException error) { throw new InvalidDataException("Invalid installer range metadata.", error); }
        if (reply.StatusCode == HttpStatusCode.PartialContent)
        {
            if (offset <= 0 || tag is null || tag.IsWeak || tag.Tag != partial.StrongTag ||
                range is null || !range.Unit.Equals("bytes", StringComparison.OrdinalIgnoreCase) ||
                range.From != offset || range.To != asset.Size - 1 || range.Length != asset.Size)
                throw new InvalidDataException("Installer resume validator or byte range changed.");
        }
        else if (reply.StatusCode == HttpStatusCode.OK)
        {
            // The server may ignore Range/If-Range and return the complete new representation.
            if (range is not null) throw new InvalidDataException("Unexpected installer range metadata.");
            offset = 0; output.SetLength(0);
            partial.StrongTag = tag is { IsWeak: false } && tag.Tag.Length <= 256 && tag.Tag != "*" &&
                !reply.Headers.AcceptRanges.Any(v => v.Equals("none", StringComparison.OrdinalIgnoreCase)) ? tag.Tag : null;
        }
        else throw new InvalidDataException("Unexpected successful installer response.");
        if (reply.Content.Headers.ContentLength is long length && length != asset.Size - offset) throw new InvalidDataException("Installer size differs from GitHub metadata.");
        await using var input = await reply.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536]; output.Position = 0;
        // Rehash held prefix bytes; the final digest always covers the entire installer.
        while (output.Position < offset)
        {
            int prefix = await output.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, offset - output.Position)), token).ConfigureAwait(false);
            if (prefix == 0) throw new InvalidDataException("Installer partial file changed.");
            hash.AppendData(buffer, 0, prefix);
        }
        long total = offset; long started = time.GetTimestamp(); long last = offset;
        progress.Report(new(app.Name, offset > 0 ? $"Resuming installer (attempt {attempt}/{MaximumAttempts})" : $"Downloading installer (attempt {attempt}/{MaximumAttempts})", total, asset.Size));
        while (true)
        {
            int count;
            try { count = await input.ReadAsync(buffer, token).ConfigureAwait(false); }
            catch (IOException error) { throw new HttpRequestException(HttpRequestError.ResponseEnded, "Installer network stream interrupted.", error); }
            if (count == 0) break;
            total += count; if (total > asset.Size) throw new InvalidDataException("Installer exceeded expected size.");
            hash.AppendData(buffer, 0, count); await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            if (total - last >= 262144 || total == asset.Size)
            {
                progress.Report(DownloadMetrics.Measure(new(app.Name, "Downloading installer", total, asset.Size), time.GetElapsedTime(started), offset));
                last = total;
            }
        }
        if (total != asset.Size || Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() != asset.Sha256) throw new InvalidDataException("Installer integrity verification failed.");
        await output.FlushAsync(token).ConfigureAwait(false); output.Flush(true);
    }
    public static bool Allowed(Uri uri, string repository) => uri.IsAbsoluteUri && uri.Scheme == "https" && uri.IsDefaultPort &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        (uri.Host == "github.com" && uri.AbsolutePath.StartsWith("/" + repository + "/releases/download/", StringComparison.Ordinal) ||
         uri.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com");
}
