using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

internal static class ResumeTransferChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        byte[] bytes = Enumerable.Range(0, 128).Select(i => (byte)i).ToArray(); int half = bytes.Length / 2;
        var app = BuiltInCatalog.Applications[2]; var version = UpdateBatchChecks.Plan(app).Release!.Version;
        var name = PackagePolicy.InstallerName(app, version);
        var asset = new ReleaseAsset(name, $"https://github.com/{app.Repository}/releases/download/v{version}/{name}", bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
        var release = new ReleaseInfo("v" + version, version, false, DateTimeOffset.UnixEpoch, bytes.Length, "Fixture", asset);
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-Resume-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        HttpResponseMessage Interrupted(string? tag = "\"fixture\"")
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new InterruptedStream(bytes, half)) };
            if (tag is not null) response.Headers.ETag = EntityTagHeaderValue.Parse(tag); return response;
        }
        HttpResponseMessage Full() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        HttpResponseMessage Partial()
        {
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(bytes[half..]) };
            response.Headers.ETag = new("\"fixture\""); response.Content.Headers.ContentRange = new(half, bytes.Length - 1, bytes.Length); return response;
        }
        async Task<List<ManagementProgress>> Download(Script script, ReleaseInfo? selected = null, CancellationToken token = default)
        {
            using var client = new HttpClient(script); var reports = new List<ManagementProgress>();
            var downloader = new ManagedPackageDownload(client, root, retryDelay: (_, cancellation) => { script.BeforeDelay?.Invoke(); cancellation.ThrowIfCancellationRequested(); return Task.CompletedTask; });
            var path = await downloader.DownloadAsync(app, selected ?? release, new ProgressSink(reports.Add), token);
            check(File.ReadAllBytes(path).SequenceEqual(bytes), "Resumed/fallback transfer returns the full exact fixture after hashing");
            File.Delete(path); Directory.Delete(Path.GetDirectoryName(path)!); return reports;
        }
        async Task Rejected(Func<HttpResponseMessage> bad, string message, bool interrupt = true, ReleaseInfo? selected = null)
        {
            var script = new Script((count, _) => count == 1 && interrupt ? Interrupted() : bad());
            try { await Download(script, selected); check(false, message); }
            catch (InvalidDataException) { check(true, message); }
            check(script.Calls == (interrupt ? 2 : 1) && !Directory.EnumerateFileSystemEntries(root).Any(), "Rejected range is terminal and leaves no staged payload");
        }
        try
        {
            bool held = false;
            var valid = new Script((count, request) => {
                if (count == 1) return Interrupted();
                check(request.Headers.Range?.Ranges.Single().From == half && request.Headers.Range.Ranges.Single().To is null &&
                    request.Headers.IfRange?.EntityTag?.ToString() == "\"fixture\"", "Resume sends an exact byte offset with a strong If-Range validator");
                var path = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Single();
                try { using var probe = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }
                catch (IOException) { held = true; }
                return Partial(); });
            var progress = await Download(valid);
            check(valid.Calls == 2 && held && progress.Any(p => p.Stage.StartsWith("Resuming") && p.Received == half), "Partial bytes stay exclusively held and are reused only after valid response headers");
            var ignored = new Script((count, _) => count == 1 ? Interrupted() : Full()); await Download(ignored);
            check(ignored.Ranges.SequenceEqual([false, true]), "A full 200 response safely replaces the partial file when Range is ignored");
            foreach (var tag in new string?[] { null, "W/\"fixture\"" })
            {
                var missing = new Script((count, _) => count == 1 ? Interrupted(tag) : Full()); await Download(missing);
                check(missing.Ranges.All(v => !v), "Missing or weak validators restart from zero without Range");
            }
            var none = new Script((count, _) => { if (count > 1) return Full(); var response = Interrupted(); response.Headers.AcceptRanges.Add("none"); return response; }); await Download(none);
            check(none.Ranges.All(v => !v), "Explicit Accept-Ranges none disables partial reuse");
            var unavailable = new Script((count, _) => count == 1 ? Interrupted() : count == 2 ? new(HttpStatusCode.RequestedRangeNotSatisfiable) : Full()); await Download(unavailable);
            check(unavailable.Calls == 3 && unavailable.Ranges.SequenceEqual([false, true, false]), "A 416 response discards partial state before a bounded full retry");
            var delayed = new Script((count, _) => count == 1 ? Interrupted() : count == 2 ? new(HttpStatusCode.ServiceUnavailable) : Partial()); await Download(delayed);
            check(delayed.Ranges.SequenceEqual([false, true, true]), "Temporary response failure retains the same held prefix within the attempt limit");
            var twice = new Script((count, request) => {
                if (count == 1) return Interrupted();
                if (count == 2) { var r = Partial(); r.Content = new StreamContent(new InterruptedStream(bytes[half..], 32)); r.Content.Headers.ContentRange = new(half, bytes.Length - 1, bytes.Length); return r; }
                check(request.Headers.Range?.Ranges.Single().From == half + 32, "A second interruption resumes at the complete held prefix length");
                var last = Partial(); last.Content = new ByteArrayContent(bytes[(half + 32)..]); last.Content.Headers.ContentRange = new(half + 32, bytes.Length - 1, bytes.Length); return last; }); await Download(twice);
            check(twice.Calls == 3, "Multiple partial attempts still verify one complete final digest within the attempt limit");
            var redirected = new Script((count, request) => {
                if (count == 1) return Interrupted();
                check(request.Headers.Range?.Ranges.Single().From == half && request.Headers.IfRange?.EntityTag?.Tag == "\"fixture\"", "Resume validators are retained across approved redirects");
                if (count == 2) { var r = new HttpResponseMessage(HttpStatusCode.Redirect); r.Headers.Location = new("https://release-assets.githubusercontent.com/resume-fixture"); return r; }
                return Partial(); }); await Download(redirected);
            var exhausted = new Script((count, _) => count == 1 ? Interrupted() : throw new HttpRequestException(HttpRequestError.ConnectionError, "Fixture disconnect"));
            try { await Download(exhausted); check(false, "Resume attempt limit"); }
            catch (HttpRequestException) { check(exhausted.Calls == 3 && !Directory.EnumerateFileSystemEntries(root).Any(), "Exhausted resumed retries remove the held prefix and never send a fourth request"); }
            using var cancelled = new CancellationTokenSource(); var interruptedCancel = new Script((_, _) => Interrupted()) { BeforeDelay = cancelled.Cancel };
            try { await Download(interruptedCancel, token: cancelled.Token); check(false, "Cancel resumed backoff"); }
            catch (OperationCanceledException) { check(interruptedCancel.Calls == 1 && !Directory.EnumerateFileSystemEntries(root).Any(), "Cancelling resume backoff releases and removes partial bytes before another request"); }
            var fresh = new Script((_, request) => { check(request.Headers.Range is null && request.Headers.IfRange is null, "A new operation cannot reuse a cancelled operation's partial state"); return Full(); }); await Download(fresh);
            await Rejected(() => { var r = Partial(); r.Headers.ETag = new("\"changed\""); return r; }, "Changed validators cannot authorize appending bytes");
            await Rejected(() => { var r = Partial(); r.Headers.ETag = new("\"fixture\"", true); return r; }, "Weak validators in partial responses are rejected");
            await Rejected(() => { var r = Partial(); r.Headers.ETag = null; return r; }, "Missing partial-response validators are rejected");
            await Rejected(() => { var r = Partial(); r.Content.Headers.ContentRange = new(half - 1, bytes.Length - 1, bytes.Length); return r; }, "Wrong range offsets are rejected");
            await Rejected(() => { var r = Partial(); r.Content.Headers.ContentRange = new(half, bytes.Length - 2, bytes.Length); return r; }, "Incomplete range endpoints are rejected");
            await Rejected(() => { var r = Partial(); r.Content.Headers.ContentRange = new(half, bytes.Length - 1, bytes.Length + 1); return r; }, "Changed complete lengths are rejected");
            await Rejected(() => { var r = Partial(); r.Content.Headers.ContentRange = null; return r; }, "Missing Content-Range is rejected");
            await Rejected(() => { var r = Partial(); r.Content.Headers.ContentRange!.Unit = "items"; return r; }, "Unknown range units are rejected");
            await Rejected(() => { var r = Partial(); r.Content.Headers.ContentLength = bytes.Length; return r; }, "Partial Content-Length must match the exact remainder");
            await Rejected(() => { var r = Partial(); r.Content.Headers.ContentType = new("multipart/byteranges"); return r; }, "Multipart ranges cannot enter the assembler");
            await Rejected(() => { var r = Partial(); r.Content.Headers.ContentEncoding.Add("gzip"); return r; }, "Encoded range representations are rejected");
            await Rejected(Partial, "Unsolicited partial responses are rejected", interrupt: false);
            await Rejected(Partial, "Resumed bytes still require the entire expected SHA-256", selected: release with { Installer = asset with { Sha256 = new string('0', 64) } });
            var measured = DownloadMetrics.Measure(new("Fixture", "Resume", 80, 100), TimeSpan.FromSeconds(2), 60);
            check(measured.BytesPerSecond == 10 && measured.EstimatedRemaining == TimeSpan.FromSeconds(2), "Resumed speed excludes bytes retained from an earlier attempt");
        }
        finally
        {
            foreach (var directory in Directory.EnumerateDirectories(root)) { foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file); Directory.Delete(directory); }
            Directory.Delete(root);
        }
    }
    private sealed class ProgressSink(Action<ManagementProgress> report) : IProgress<ManagementProgress> { public void Report(ManagementProgress value) => report(value); }
    private sealed class Script(Func<int, HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        public int Calls; public List<bool> Ranges = []; public Action? BeforeDelay;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        { Ranges.Add(request.Headers.Range is not null); return Task.FromResult(response(++Calls, request)); }
    }
    private sealed class InterruptedStream(byte[] bytes, int prefix) : Stream
    {
        private int position;
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => position; set => throw new NotSupportedException(); }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested(); if (position >= prefix) throw new IOException("Fixture interrupted");
            int count = Math.Min(buffer.Length, prefix - position); bytes.AsMemory(position, count).CopyTo(buffer); position += count; return ValueTask.FromResult(count);
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException(); public override void Flush() { }
    }
}
