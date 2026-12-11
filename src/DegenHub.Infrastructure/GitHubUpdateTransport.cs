using System.Net;

namespace DegenHub.Infrastructure;

/// <summary>The injected client must have automatic redirects disabled.</summary>
public sealed class GitHubUpdateTransport(HttpClient client)
{
    public static bool Allowed(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == "https" && uri.IsDefaultPort &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        (uri.Host == "api.github.com" && uri.AbsolutePath == "/repos/remicks/DegenHub/releases" ||
         uri.Host == "github.com" && uri.AbsolutePath.StartsWith("/remicks/DegenHub/releases/download/", StringComparison.Ordinal) ||
         uri.Host == "release-assets.githubusercontent.com" || uri.Host == "objects.githubusercontent.com");
    public async Task<HttpResponseMessage> OpenAsync(Uri initial, CancellationToken token)
    {
        var current = initial;
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            if (!Allowed(current)) throw new InvalidDataException("Update source or redirect is not approved.");
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd("DegenHub");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            // Defense in depth: if a handler ever followed a redirect itself, the final address must still be approved.
            if (response.RequestMessage?.RequestUri is { } final && !Allowed(final))
            { response.Dispose(); throw new InvalidDataException("Update source or redirect is not approved."); }
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null) throw new InvalidDataException("Missing update redirect.");
                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                continue;
            }
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            { response.Dispose(); throw new IOException("GitHub rate limit or access restriction."); }
            try { response.EnsureSuccessStatusCode(); return response; }
            catch { response.Dispose(); throw; }
        }
        throw new InvalidDataException("Too many update redirects.");
    }
    public async Task<byte[]> GetBytesAsync(Uri uri, int maximum, CancellationToken token)
    {
        using var response = await OpenAsync(uri, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > maximum) throw new InvalidDataException("Update metadata exceeds its size limit.");
        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        return await SafeFiles.ReadBoundedAsync(input, maximum, "Update metadata exceeds its size limit.", token).ConfigureAwait(false);
    }
}
