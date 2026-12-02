using System.Security.Cryptography;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

/// <summary>Integrity check only; caller must obtain explicit unsigned-beta execution consent.</summary>
public sealed class ManagedPackageDownload(HttpClient client, string cacheDirectory)
{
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
            var uri = new Uri(asset.Url);
            HttpResponseMessage? response = null;
            for (int redirect = 0; redirect <= 5; redirect++)
            {
                if (!Allowed(uri, app.Repository)) throw new InvalidDataException("Installer redirect is not approved.");
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.UserAgent.ParseAdd("DegenHub");
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    var location = response.Headers.Location; response.Dispose(); response = null;
                    if (location is null) throw new InvalidDataException("Missing installer redirect.");
                    uri = location.IsAbsoluteUri ? location : new Uri(uri, location); continue;
                }
                break;
            }
            using var reply = response ?? throw new InvalidDataException("Too many installer redirects.");
            reply.EnsureSuccessStatusCode();
            if (reply.Content.Headers.ContentLength is long length && length != asset.Size) throw new InvalidDataException("Installer size differs from GitHub metadata.");
            await using var input = await reply.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                var buffer = new byte[65536]; int count; long last = 0;
                while ((count = await input.ReadAsync(buffer, deadline.Token).ConfigureAwait(false)) != 0)
                {
                    total += count; if (total > asset.Size) throw new InvalidDataException("Installer exceeded expected size.");
                    hash.AppendData(buffer, 0, count); await output.WriteAsync(buffer.AsMemory(0, count), deadline.Token).ConfigureAwait(false);
                    if (total - last >= 262144 || total == asset.Size) { progress.Report(new(app.Name, "Downloading installer", total, asset.Size)); last = total; }
                }
                if (total != asset.Size || Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() != asset.Sha256) throw new InvalidDataException("Installer integrity verification failed.");
                await output.FlushAsync(deadline.Token).ConfigureAwait(false); output.Flush(true);
            }
            complete = true; return path;
        }
        finally { if (!complete) { try { File.Delete(path); Directory.Delete(directory); } catch (IOException) { } catch (UnauthorizedAccessException) { } } }
    }
    public static bool Allowed(Uri uri, string repository) => uri.IsAbsoluteUri && uri.Scheme == "https" && uri.IsDefaultPort &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        (uri.Host == "github.com" && uri.AbsolutePath.StartsWith("/" + repository + "/releases/download/", StringComparison.Ordinal) ||
         uri.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com");
}
