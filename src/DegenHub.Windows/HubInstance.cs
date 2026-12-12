using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading.Channels;
using DegenHub.Core;
namespace DegenHub.Windows;

/// <summary>One persistent first-instance pipe per Windows user/session. No commands or paths are accepted.</summary>
public sealed class HubInstance : IDisposable
{
    private readonly NamedPipeServerStream server;
    private readonly CancellationTokenSource stop = new();
    private readonly Channel<IReadOnlyList<string>> requests = Channel.CreateBounded<IReadOnlyList<string>>(8);
    private readonly Task listener;
    private Task? router;
    private bool disposed;
    public static string InstanceName
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent(); using var process = Process.GetCurrentProcess();
            var sid = identity.User?.Value ?? throw new UnauthorizedAccessException("Windows user identity is unavailable.");
            return "DegenHub-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sid + ":" + process.SessionId)))[..32];
        }
    }
    private HubInstance(NamedPipeServerStream pipe) { server = pipe; listener = ListenAsync(); }
    public static HubInstance? TryCreate(string name)
    {
        try { return new(new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.FirstPipeInstance | PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous, 256, 256)); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
    public void StartRouting(Func<IReadOnlyList<string>, Task> route)
    {
        if (router is not null) throw new InvalidOperationException("Activation routing is already configured.");
        router = RouteAsync(route);
    }
    private async Task RouteAsync(Func<IReadOnlyList<string>, Task> route)
    {
        try
        {
            await foreach (var ids in requests.Reader.ReadAllAsync(stop.Token).ConfigureAwait(false))
                try { await route(ids).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException) { }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException or ObjectDisposedException)
        { /* UI owns user feedback; an activation failure must not crash or launch another process. */ }
    }
    private async Task ListenAsync()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    await server.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); deadline.CancelAfter(TimeSpan.FromSeconds(2));
                    var header = new byte[1]; await server.ReadExactlyAsync(header, deadline.Token).ConfigureAwait(false);
                    if (header[0] > 64) throw new InvalidDataException("Activation request exceeds its limit.");
                    var bytes = new byte[header[0]];
                    if (bytes.Length > 0) await server.ReadExactlyAsync(bytes, deadline.Token).ConfigureAwait(false);
                    string payload = new UTF8Encoding(false, true).GetString(bytes);
                    var ids = payload.Length == 0 ? Array.Empty<string>() : SetupAppRequest.ParseArguments(["--setup-apps", payload]);
                    bool accepted = requests.Writer.TryWrite(ids);
                    await server.WriteAsync(new byte[] { accepted ? (byte)1 : (byte)0 }, deadline.Token).ConfigureAwait(false); await server.FlushAsync(deadline.Token).ConfigureAwait(false);
                    // Disconnect can discard unread pipe bytes. Hold the connection until the client consumed the reply.
                    var confirmation = new byte[1]; await server.ReadExactlyAsync(confirmation, deadline.Token).ConfigureAwait(false);
                    if (confirmation[0] != 0xA5) throw new InvalidDataException("Invalid activation acknowledgement.");
                }
                catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or DecoderFallbackException) { }
                finally { try { if (server.IsConnected) server.Disconnect(); } catch (IOException) { } }
            }
        }
        catch (Exception ex) when (stop.IsCancellationRequested && ex is OperationCanceledException or ObjectDisposedException or IOException) { }
        finally { requests.Writer.TryComplete(); }
    }
    public static async Task ForwardAsync(string name, IReadOnlyList<string> args, CancellationToken token)
    {
        var ids = SetupAppRequest.ParseArguments(args);
        var bytes = Encoding.UTF8.GetBytes(string.Join(",", ids));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(4));
        await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        await client.ConnectAsync(deadline.Token);
        await client.WriteAsync(new[] { checked((byte)bytes.Length) }, deadline.Token);
        if (bytes.Length > 0) await client.WriteAsync(bytes, deadline.Token);
        await client.FlushAsync(deadline.Token);
        var reply = new byte[1]; await client.ReadExactlyAsync(reply, deadline.Token);
        await client.WriteAsync(new byte[] { 0xA5 }, deadline.Token); await client.FlushAsync(deadline.Token);
        if (reply[0] != 1) throw new IOException("The running hub is busy receiving startup requests.");
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true; stop.Cancel();
        // The pending pipe wait/read is cancelled before releasing its first-instance handle.
        // Shutdown must not throw: a listener that already failed for any reason has nothing left to clean up.
        try { listener.GetAwaiter().GetResult(); } catch (Exception) { }
        server.Dispose(); stop.Dispose();
    }
}
