using System.Globalization;
using System.Net;
using System.Text.Json;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

public interface IReleaseLookup : IReleaseDiscovery
{
    Task<ReleaseResult> FindVersionAsync(AppDefinition app, AppVersion version, CancellationToken token);
}
public sealed class GitHubReleaseDiscovery(HttpClient client) : IReleaseLookup
{
    private const int MaximumResponseBytes = 4 * 1024 * 1024;
    public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) =>
        FetchAsync(app, channel, null, token);
    public Task<ReleaseResult> FindVersionAsync(AppDefinition app, AppVersion version, CancellationToken token) =>
        FetchAsync(app, ReleaseChannel.Beta, "v" + version, token);
    private async Task<ReleaseResult> FetchAsync(AppDefinition app, ReleaseChannel channel, string? exactTag, CancellationToken token)
    {
        if (!BuiltInCatalog.Applications.Contains(app) || !Enum.IsDefined(channel)) throw new ArgumentException("Unsupported repository or channel.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        string endpoint = exactTag is null ? "releases?per_page=100" : "releases/tags/" + Uri.EscapeDataString(exactTag);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{app.Repository}/{endpoint}");
        request.Headers.UserAgent.ParseAdd("DegenHub"); request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) return new(null, "GitHub rate limit or access restriction. Try again later.");
        if (response.StatusCode == HttpStatusCode.NotFound) return new(null, "No matching published release.");
        if ((int)response.StatusCode is >= 300 and < 400) throw new InvalidDataException("Unexpected API redirect blocked.");
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaximumResponseBytes) throw new InvalidDataException("Release response is too large.");
        await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        using var buffer = new MemoryStream(); byte[] bytes = new byte[16384]; int count;
        while ((count = await stream.ReadAsync(bytes, deadline.Token).ConfigureAwait(false)) != 0)
        {
            if (buffer.Length + count > MaximumResponseBytes) throw new InvalidDataException("Release response is too large.");
            buffer.Write(bytes, 0, count);
        }
        var raw = buffer.ToArray();
        if (exactTag is not null) raw = "["u8.ToArray().Concat(raw).Concat("]"u8.ToArray()).ToArray();
        return Parse(raw, app, channel, exactTag);
    }
    public static ReleaseResult Parse(byte[] json, AppDefinition app, ReleaseChannel channel, string? exactTag = null)
    {
        if (json.Length > MaximumResponseBytes) throw new InvalidDataException("Release response is too large.");
        using var document = JsonDocument.Parse(json, new() { MaxDepth = 24 });
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > 100) throw new InvalidDataException("Unexpected release response.");
        ReleaseInfo? best = null;
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
                !item.TryGetProperty("prerelease", out var beta) || beta.ValueKind is not (JsonValueKind.False or JsonValueKind.True)) continue;
            var tag = Text(item, "tag_name", 128);
            if (exactTag is not null && tag != exactTag || !AppVersion.TryParse(tag, out var version) || version is null) continue;
            bool prerelease = beta.GetBoolean() || version.Prerelease.Length > 0;
            if (channel == ReleaseChannel.Stable && prerelease || best is not null && version.CompareTo(best.Version) <= 0) continue;
            DateTimeOffset.TryParse(Text(item, "published_at", 64), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published);
            long? size = null; ReleaseAsset? installer = null;
            if (item.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                string expected = app.Id == "degenhub" ? $"DegenHub-Setup-{version}-x64.exe" : PackagePolicy.InstallerName(app, version);
                var matching = assets.EnumerateArray().Take(100).Where(a => Text(a, "name", 180) == expected).ToArray();
                if (matching.Length == 1 && matching[0].TryGetProperty("size", out var length) && length.ValueKind == JsonValueKind.Number &&
                    length.TryGetInt64(out var value) && value is > 0 and <= PackagePolicy.MaximumBytes)
                {
                    size = value; var asset = matching[0]; var digest = Text(asset, "digest", 80); var url = Text(asset, "browser_download_url", 500);
                    if (Text(asset, "state", 30) == "uploaded" && digest is { Length: 71 } && digest.StartsWith("sha256:", StringComparison.Ordinal) &&
                        digest[7..].All(char.IsAsciiHexDigit) && url == $"https://github.com/{app.Repository}/releases/download/{tag}/{expected}")
                        installer = new(expected, url, value, digest[7..].ToLowerInvariant());
                }
            }
            best = new(tag!, version, prerelease, published, size, Text(item, "body", 6000) ?? "", installer);
        }
        return new(best, best is null ? "No compatible release in the latest published entries." : "Official GitHub release metadata; unsigned installers require your confirmation.");
    }
    private static string? Text(JsonElement item, string name, int maximum)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        return new string((value.GetString() ?? "").Take(maximum).Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray());
    }
}
