using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using System.Text;
using DegenHub.Windows;
namespace DegenHub.Tests;

internal static class InstanceChecks
{
    public static int Child(string[] args)
    {
        if (args.Length != 2 || !args[1].StartsWith("DegenHub-Test-", StringComparison.Ordinal)) return 2;
        try
        {
            using var duplicate = HubInstance.TryCreate(args[1]); if (duplicate is not null) return 3;
            HubInstance.ForwardAsync(args[1], ["--setup-apps", "lootdrop,rustyllama"], default).GetAwaiter().GetResult(); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("Fixture activation failed: " + ex.GetType().Name + ": " + ex.Message); return 4; }
    }
    public static async Task RunAsync(Action<bool, string> check)
    {
        var name = "DegenHub-Test-" + Guid.NewGuid().ToString("N");
        var received = new ConcurrentQueue<IReadOnlyList<string>>();
        using (var owner = HubInstance.TryCreate(name) ?? throw new Exception("Fixture instance could not start."))
        {
            using var duplicate = HubInstance.TryCreate(name);
            check(duplicate is null, "A persistent first-instance pipe excludes another owner even before UI startup");
            owner.StartRouting(ids => { received.Enqueue(ids); return Task.CompletedTask; });
            await HubInstance.ForwardAsync(name, [], default);
            for (int i = 0; received.IsEmpty && i < 100; i++) await Task.Delay(10);
            check(received.TryDequeue(out _), "The primary can receive a same-user activation using the restricted pipe");
            var executable = Environment.ProcessPath ?? throw new Exception("Test host path unavailable.");
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            start.ArgumentList.Add("--instance-fixture"); start.ArgumentList.Add(name);
            using var child = Process.Start(start) ?? throw new Exception("Test child could not start.");
            var errors = child.StandardError.ReadToEndAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await child.WaitForExitAsync(deadline.Token); }
            catch (OperationCanceledException) { if (!child.HasExited) child.Kill(); throw; }
            check(child.ExitCode == 0, "A separate Windows process forwards setup IDs instead of owning another hub instance (exit " + child.ExitCode + "; " + (await errors).Trim() + ")");
            for (int i = 0; received.Count == 0 && i < 100; i++) await Task.Delay(10);
            check(received.TryDequeue(out var ids) && ids.SequenceEqual(new[] { "lootdrop", "rustyllama" }), "The primary receives the exact curated setup selection across processes");
            foreach (var payload in new[] { "rmpcs,rmpcs", "../lootdrop", "lootdrop,--run", "https://invalid.invalid", "rmpcs, lootdrop" })
            {
                using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)); await client.ConnectAsync(timeout.Token);
                var bytes = Encoding.UTF8.GetBytes(payload); await client.WriteAsync(new[] { (byte)bytes.Length }, timeout.Token); await client.WriteAsync(bytes, timeout.Token);
                var reply = new byte[1]; bool accepted = false;
                try { accepted = await client.ReadAsync(reply, timeout.Token) == 1 && reply[0] == 1; } catch (IOException) { }
                check(!accepted, "Startup pipe rejects malformed, duplicated and command-like setup requests");
            }
            check(received.IsEmpty, "Rejected startup requests never reach UI routing");
            await HubInstance.ForwardAsync(name, [], default);
            for (int i = 0; received.IsEmpty && i < 100; i++) await Task.Delay(10);
            check(received.TryDequeue(out var activation) && activation.Count == 0, "A normal relaunch forwards activation without any setup operation");
        }
        using (var restarted = HubInstance.TryCreate(name)) check(restarted is not null, "Closing the primary releases ownership so a later launch can start normally");
        var boundedName = "DegenHub-Test-" + Guid.NewGuid().ToString("N");
        using (var waiting = HubInstance.TryCreate(boundedName) ?? throw new Exception())
        {
            for (int i = 0; i < 8; i++) await HubInstance.ForwardAsync(boundedName, [], default);
            try { await HubInstance.ForwardAsync(boundedName, [], default); check(false, "Unbounded pending activations"); }
            catch (IOException) { check(true, "Startup requests are bounded while the UI is not ready"); }
        }
        try { await HubInstance.ForwardAsync("DegenHub-Test-absent-" + Guid.NewGuid().ToString("N"), [], new CancellationToken(true)); check(false, "Cancelled activation"); }
        catch (OperationCanceledException) { check(true, "Unavailable activation can be cancelled without starting a fallback window"); }
    }
}
