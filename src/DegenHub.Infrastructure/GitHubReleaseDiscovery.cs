using System.Globalization;
using System.Net;
using System.Text.Json;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

public sealed class GitHubReleaseDiscovery(HttpClient client) : IReleaseDiscovery
{
    private const int MaximumResponseBytes = 4 * 1024 * 1024;
    public async Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken cancellationToken)
    {
        if (!BuiltInCatalog.Applications.Contains(app) || !Enum.IsDefined(channel))
            throw new ArgumentException("Only built-in repositories and supported channels can be queried.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.github.com/repos/{app.Repository}/releases?per_page=100");
        request.Headers.UserAgent.ParseAdd("DegenHub/0.1.0");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            return new(null, "GitHub rate limit or access restriction. Try again later.");
        if ((int)response.StatusCode is >= 300 and < 400)
            throw new InvalidDataException("Unexpected API redirect blocked.");
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaximumResponseBytes) throw new InvalidDataException("Release response is too large.");
        await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var bytes = new byte[16384];
        int count;
        while ((count = await stream.ReadAsync(bytes, deadline.Token).ConfigureAwait(false)) != 0)
        {
            if (buffer.Length + count > MaximumResponseBytes) throw new InvalidDataException("Release response is too large.");
            buffer.Write(bytes, 0, count);
        }
        return Parse(buffer.ToArray(), app, channel);
    }
    public static ReleaseResult Parse(byte[] json, AppDefinition app, ReleaseChannel channel)
    {
        if (json.Length > MaximumResponseBytes) throw new InvalidDataException("Release response is too large.");
        using var document = JsonDocument.Parse(json, new() { MaxDepth = 24 });
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > 100)
            throw new InvalidDataException("Unexpected release response.");
        ReleaseInfo? best = null;
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (!item.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False) continue;
            if (!item.TryGetProperty("prerelease", out var beta) || beta.ValueKind is not (JsonValueKind.False or JsonValueKind.True)) continue;
            var tag = Text(item, "tag_name", 128);
            if (!AppVersion.TryParse(tag, out var version) || version is null) continue;
            bool prerelease = beta.GetBoolean() || version.Prerelease.Length > 0;
            if (channel == ReleaseChannel.Stable && prerelease) continue;
            if (best is not null && version.CompareTo(best.Version) <= 0) continue;
            DateTimeOffset.TryParse(Text(item, "published_at", 64), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published);
            long? size = null;
            if (item.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                foreach (var asset in assets.EnumerateArray().Take(100))
                    if (Text(asset, "name", 180) == ExpectedInstaller(app.Id, version.ToString()) &&
                        asset.TryGetProperty("size", out var length) && length.ValueKind == JsonValueKind.Number && length.TryGetInt64(out var value) && value > 0)
                        size = value;
            best = new(tag!, version, prerelease, published, size, Text(item, "body", 6000) ?? "");
        }
        return new(best, best is null ? "No compatible release in the latest 100 published entries." : "Release information only; package authenticity is not verified.");
    }
    private static string? Text(JsonElement item, string name, int maximum)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString();
        if (text is null) return null;
        return new string(text.Take(maximum).Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray());
    }
    private static string ExpectedInstaller(string id, string version) => id switch
    {
        "rmpcs" => $"RMPCS-Setup-{version}-x64.exe",
        "lootdrop" => $"LootDrop-v2-{version}-Setup.exe",
        "rustyllama" => $"RustyLlama-Setup-{version}-x64.exe",
        _ => ""
    };
}
