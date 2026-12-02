using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

internal static class TransferChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var measured = DownloadMetrics.Measure(new("Fixture", "Downloading", 4 * 1048576, 8 * 1048576), TimeSpan.FromSeconds(2));
        check(measured.BytesPerSecond == 2 * 1048576 && measured.EstimatedRemaining == TimeSpan.FromSeconds(2) && measured.TransferText.Contains("MB/s") && measured.TransferText.Contains("remaining"), "Download metrics report measured average throughput and remaining time");
        foreach (var sample in new[] { (new ManagementProgress("Fixture", "Downloading", 0, 10), TimeSpan.FromSeconds(1)),
            (new ManagementProgress("Fixture", "Downloading", 1, 10), TimeSpan.Zero),
            (new ManagementProgress("Fixture", "Downloading", 11, 10), TimeSpan.FromSeconds(1)),
            (new ManagementProgress("Fixture", "Downloading", 1), TimeSpan.FromSeconds(1)) })
            check(DownloadMetrics.Measure(sample.Item1, sample.Item2).BytesPerSecond is null, "Insufficient or invalid transfer samples do not invent a speed or ETA");
        var app = BuiltInCatalog.Applications[2]; var version = UpdateBatchChecks.Plan(app).Release!.Version;
        byte[] payload = "Safe fixture, never an executable."u8.ToArray(); var name = PackagePolicy.InstallerName(app, version);
        var asset = new ReleaseAsset(name, $"https://github.com/{app.Repository}/releases/download/v{version}/{name}", payload.Length, Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant());
        var release = new ReleaseInfo("v" + version, version, false, DateTimeOffset.UnixEpoch, payload.Length, "Fixture", asset);
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-Transfers-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        HttpResponseMessage Good() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
        async Task<List<ManagementProgress>> Download(Script handler, ReleaseInfo? selected = null, Func<TimeSpan, CancellationToken, Task>? delay = null, CancellationToken token = default)
        {
            using var client = new HttpClient(handler); var reports = new List<ManagementProgress>();
            var downloader = new ManagedPackageDownload(client, root, new Clock(), delay ?? ((span, ct) => { ct.ThrowIfCancellationRequested(); handler.Delays.Add(span); return Task.CompletedTask; }));
            var path = await downloader.DownloadAsync(app, selected ?? release, new InlineProgress(reports.Add), token);
            check(File.ReadAllBytes(path).SequenceEqual(payload), "A completed retry still requires the exact expected payload");
            File.Delete(path); Directory.Delete(Path.GetDirectoryName(path)!); return reports;
        }
        async Task Failure<T>(Script handler, string message, ReleaseInfo? selected = null, Func<TimeSpan, CancellationToken, Task>? delay = null, CancellationToken token = default) where T : Exception
        {
            try { await Download(handler, selected, delay, token); check(false, message); }
            catch (T) { check(true, message); }
            check(!Directory.EnumerateFileSystemEntries(root).Any(), "Failed download removes its staging files and directory");
        }
        try
        {
            foreach (var status in new[] { HttpStatusCode.RequestTimeout, HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError, HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout })
            {
                var handler = new Script((attempt, _) => attempt == 1 ? new(status) : Good());
                var reports = await Download(handler);
                check(handler.Calls == 2 && handler.Delays.SequenceEqual([TimeSpan.FromSeconds(1)]) && reports.Any(p => p.Stage.StartsWith("Retrying") && p.Received == 0), "Temporary HTTP " + (int)status + " retries once from zero with backoff");
                check(reports.Any(p => p.BytesPerSecond > 0 && p.EstimatedRemaining == TimeSpan.Zero), "The downloader supplies actual measured progress through the injected clock");
            }
            var limited = new Script((_, _) => new(HttpStatusCode.ServiceUnavailable));
            await Failure<HttpRequestException>(limited, "Transient failures stop after three attempts");
            check(limited.Calls == 3 && limited.Delays.SequenceEqual([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)]), "Retries have a bounded count and increasing delay");
            var network = new Script((attempt, _) => attempt < 3 ? throw new HttpRequestException(HttpRequestError.ConnectionError, "Fixture disconnect") : Good()); await Download(network);
            check(network.Calls == 3, "Transient connection errors can retry within the same bounded limit");
            var timeout = new Script((attempt, _) => attempt == 1 ? throw new TaskCanceledException("Fixture request timeout") : Good()); await Download(timeout);
            check(timeout.Calls == 2, "A request timeout can retry while the overall cancellation token is still active");
            var broken = new Script((attempt, _) => attempt == 1 ? new(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream(payload)) } : Good()); await Download(broken);
            check(broken.Calls == 2 && !broken.RangeSeen, "Interrupted network bodies restart with a new hash and no Range header");
            var tls = new Script((_, _) => throw new HttpRequestException(HttpRequestError.SecureConnectionError, "Fixture TLS failure"));
            await Failure<HttpRequestException>(tls, "TLS errors do not retry"); check(tls.Calls == 1, "TLS failure sends one request only");
            var missing = new Script((_, _) => new(HttpStatusCode.NotFound)); await Failure<HttpRequestException>(missing, "Permanent HTTP errors do not retry"); check(missing.Calls == 1, "Permanent failure sends one request only");
            var corrupt = new Script((_, _) => Good()); await Failure<InvalidDataException>(corrupt, "Checksum failures never retry", release with { Installer = asset with { Sha256 = new string('0', 64) } }); check(corrupt.Calls == 1, "Integrity failure sends one request only");
            var length = new Script((_, _) => { var response = Good(); response.Content.Headers.ContentLength = payload.Length + 1; return response; });
            await Failure<InvalidDataException>(length, "Size mismatch never retries"); check(length.Calls == 1, "Size mismatch sends one request only");
            var shortWait = new Script((attempt, _) => { if (attempt > 1) return Good(); var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests); response.Headers.RetryAfter = new(TimeSpan.FromSeconds(5)); return response; });
            await Download(shortWait); check(shortWait.Delays.Single() == TimeSpan.FromSeconds(5), "A short Retry-After is honored");
            var longWait = new Script((_, _) => { var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests); response.Headers.RetryAfter = new(TimeSpan.FromMinutes(1)); return response; });
            await Failure<HttpRequestException>(longWait, "Long rate-limit windows stop for a later explicit attempt"); check(longWait.Calls == 1 && longWait.Delays.Count == 0, "Long Retry-After does not create a background wait");
            var dateWait = new Script((attempt, _) => { if (attempt > 1) return Good(); var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable); response.Headers.RetryAfter = new(DateTimeOffset.UnixEpoch.AddSeconds(20)); return response; });
            await Download(dateWait); check(dateWait.Delays.Single() == TimeSpan.FromSeconds(20), "HTTP-date Retry-After uses the clock and bounded delay");
            using var cancellation = new CancellationTokenSource(); var cancelled = new Script((_, _) => new(HttpStatusCode.ServiceUnavailable));
            await Failure<OperationCanceledException>(cancelled, "Cancellation interrupts backoff without another request", delay: (_, token) => { cancellation.Cancel(); return Task.FromCanceled(token); }, token: cancellation.Token);
            check(cancelled.Calls == 1, "Cancellation prevents a retry request");
            var redirected = new Script((attempt, request) => {
                if (attempt is 1 or 3) { var response = new HttpResponseMessage(HttpStatusCode.Redirect); response.Headers.Location = new("https://release-assets.githubusercontent.com/fixture"); return response; }
                return attempt == 2 ? new(HttpStatusCode.ServiceUnavailable) : Good(); });
            await Download(redirected); check(redirected.Calls == 4 && redirected.Uris[0] == asset.Url && redirected.Uris[2] == asset.Url && !redirected.RangeSeen, "Retries restart at the original curated URL and revalidate redirects");
            var unsafeRedirect = new Script((_, _) => { var response = new HttpResponseMessage(HttpStatusCode.Redirect); response.Headers.Location = new("https://attacker.invalid/fixture"); return response; });
            await Failure<InvalidDataException>(unsafeRedirect, "An unapproved redirect blocks download without retry"); check(unsafeRedirect.Calls == 1, "No request is sent to the unapproved destination");
        }
        finally
        {
            foreach (var directory in Directory.EnumerateDirectories(root)) { foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file); Directory.Delete(directory); }
            Directory.Delete(root);
        }
    }
    private sealed class Clock : TimeProvider
    {
        private long stamp;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Add(ref stamp, 1000);
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    }
    private sealed class InlineProgress(Action<ManagementProgress> report) : IProgress<ManagementProgress>
    { public void Report(ManagementProgress value) => report(value); }
    private sealed class Script(Func<int, HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        public int Calls; public bool RangeSeen; public List<TimeSpan> Delays = []; public List<string> Uris = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        { RangeSeen |= request.Headers.Range is not null; Uris.Add(request.RequestUri!.AbsoluteUri); return Task.FromResult(response(++Calls, request)); }
    }
    private sealed class BrokenStream(byte[] payload) : Stream
    {
        private bool read;
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        { if (read) throw new IOException("Fixture disconnected mid-body"); read = true; int count = Math.Min(buffer.Length, payload.Length / 2); payload.AsMemory(0, count).CopyTo(buffer); return ValueTask.FromResult(count); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException(); public override void Flush() { }
    }
}
