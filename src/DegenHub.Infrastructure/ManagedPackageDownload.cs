using System.Net;
using System.Security.Cryptography;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

/// <summary>Integrity check only; caller must obtain explicit unsigned-beta execution consent.</summary>
public sealed class ManagedPackageDownload(HttpClient client, string cacheDirectory, TimeProvider? clock = null,
    Func<TimeSpan, CancellationToken, Task>? retryDelay = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private const int MaximumAttempts = 3;
    private sealed class TransientResponse(HttpStatusCode status, TimeSpan? retryAfter)
        : HttpRequestException("Temporary installer download response: " + (int)status + ".", null, status)
    { public TimeSpan? RetryAfter { get; } = retryAfter; }
    private static bool Transient(HttpRequestException error) => error is TransientResponse ||
        error.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.ResponseEnded;
    public async Task<string> DownloadAsync(AppDefinition app, ReleaseInfo release, IProgress<ManagementProgress> progress, CancellationToken token)
    {
        PackagePolicy.Validate(app, release);
        var asset = release.Installer!;
        UpdateCheckpointStore.SafePath(cacheDirectory); Directory.CreateDirectory(cacheDirectory); UpdateCheckpointStore.SafePath(cacheDirectory);
        var directory = Path.Combine(cacheDirectory, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, asset.Name);
        bool complete = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(20));
        try
        {
            for (int attempt = 1; attempt <= MaximumAttempts; attempt++)
            {
                deadline.Token.ThrowIfCancellationRequested();
                try
                {
                    await DownloadAttemptAsync(app, asset, path, attempt, progress, deadline.Token).ConfigureAwait(false);
                    complete = true; return path;
                }
                catch (HttpRequestException error) when (attempt < MaximumAttempts && Transient(error))
                {
                    // Restart from byte zero. No partial file, hash, redirect or range state is reused.
                    File.Delete(path);
                    var delay = TimeSpan.FromSeconds(attempt);
                    if (error is TransientResponse { RetryAfter: { } requested } && requested > delay) delay = requested;
                    progress.Report(new(app.Name, $"Retrying installer download (attempt {attempt + 1}/{MaximumAttempts})", 0, asset.Size));
                    if (retryDelay is not null) await retryDelay(delay, deadline.Token).ConfigureAwait(false);
                    else await Task.Delay(delay, time, deadline.Token).ConfigureAwait(false);
                }
            }
            throw new InvalidOperationException("Download attempt limit exceeded.");
        }
        finally { if (!complete) { try { File.Delete(path); Directory.Delete(directory); } catch (IOException) { } catch (UnauthorizedAccessException) { } } }
    }
    private async Task DownloadAttemptAsync(AppDefinition app, ReleaseAsset asset, string path, int attempt,
        IProgress<ManagementProgress> progress, CancellationToken token)
    {
        var uri = new Uri(asset.Url);
        HttpResponseMessage? response = null;
        for (int redirect = 0; redirect <= 5; redirect++)
        {
            if (!Allowed(uri, app.Repository)) throw new InvalidDataException("Installer redirect is not approved.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("DegenHub");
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
        if (reply.Content.Headers.ContentLength is long length && length != asset.Size) throw new InvalidDataException("Installer size differs from GitHub metadata.");
        await using var input = await reply.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0; long started = time.GetTimestamp();
        progress.Report(new(app.Name, $"Downloading installer (attempt {attempt}/{MaximumAttempts})", 0, asset.Size));
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
        var buffer = new byte[65536]; long last = 0;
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
                progress.Report(DownloadMetrics.Measure(new(app.Name, "Downloading installer", total, asset.Size), time.GetElapsedTime(started)));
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
