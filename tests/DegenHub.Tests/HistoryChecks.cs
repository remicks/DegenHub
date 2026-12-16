using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

internal static class HistoryChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "DegenHub-history-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var store = new OperationHistoryStore(root);
            check((await store.ReadAsync(default)).Count == 0, "Missing operation history starts empty without system changes");
            using (store.AcquireOperationLease())
            {
                try { using var other = new OperationHistoryStore(root).AcquireOperationLease(); check(false, "Concurrent operation lease"); }
                catch (IOException) { check(true, "Operation lease excludes another hub instance"); }
            }
            using (var next = store.AcquireOperationLease()) check(true, "Disposed operation lease permits the next operation");
            var now = DateTimeOffset.UtcNow;
            var entry = new OperationEntry(Guid.NewGuid(), "rustyllama", AppAction.Install, null, "1.0.0", now, now, OperationStage.Preparing);
            await store.SaveAsync(entry, default);
            check((await new OperationHistoryStore(root).ReadAsync(default)).Single() == entry, "Operation journal survives a new store instance");
            var raw = await File.ReadAllTextAsync(Path.Combine(root, "operations.json"));
            check(!raw.Contains("Heading") && !raw.Contains("Details") && !raw.Contains("Path") && !raw.Contains("http"), "History stores typed state without UI text, paths or URLs");
            try { await store.SaveAsync(entry with { Stage = OperationStage.Completed, NativeFileName = "RustyLlama-Setup-1.0.0-x64.exe" }, default); check(false, "Impossible stage transition"); }
            catch (InvalidDataException) { check(true, "Journal rejects impossible stage jumps"); }
            try { await store.SaveAsync(entry with { AppId = "lootdrop", Stage = OperationStage.Downloading }, default); check(false, "Operation identity substitution"); }
            catch (InvalidDataException) { check(true, "Existing operation identity cannot be substituted"); }
            try { (entry with { Stage = OperationStage.StartingNative, NativeFileName = "powershell.exe" }).Validate(); check(false, "Arbitrary executable history"); }
            catch (InvalidDataException) { check(true, "Journal executable names must match compiled app profiles"); }
            (entry with { AppId = "lootdrop", Action = AppAction.Uninstall, TargetVersion = null, Stage = OperationStage.StartingNative, NativeFileName = "LootDrop.exe" }).Validate();
            (entry with { AppId = "lootdrop", Action = AppAction.Uninstall, TargetVersion = null, Stage = OperationStage.StartingNative, NativeFileName = "unins000.exe" }).Validate();
            check(true, "LootDrop uninstall history accepts its new --uninstall program and an older install's uninsNNN.exe");
            try { (entry with { AppId = "rustyllama", Action = AppAction.Uninstall, TargetVersion = null, Stage = OperationStage.StartingNative, NativeFileName = "unins000.exe" }).Validate(); check(false, "Inno uninstall identity"); }
            catch (InvalidDataException) { check(true, "Only apps that used Inno Setup accept an uninsNNN.exe in their history"); }
            var verified = new OperationEntry(Guid.NewGuid(), "rmpcs", AppAction.Launch, "2.0.0", "2.0.0", now, now, OperationStage.Preparing);
            await store.SaveAsync(verified, default);
            check(!verified.CanAdvanceTo(OperationStage.StartingNative) && !entry.CanAdvanceTo(OperationStage.VerifiedLaunchAccepted),
                "Journal still rejects a direct native start or using verified Launch to approve an install");
            verified = verified with { Stage = OperationStage.VerifiedLaunchAccepted };
            await store.SaveAsync(verified, default);
            verified = verified with { Stage = OperationStage.StartingNative, NativeFileName = "RMPCS.exe" };
            await store.SaveAsync(verified, default);
            await store.SaveAsync(verified with { Stage = OperationStage.Completed }, default);
            check((await store.ReadAsync(default)).Single(e => e.Id == verified.Id).IsFinal,
                "Verified Launch can persist its approval, native boundary and completion without a second consent");
            for (int i = 1; i <= 70; i++)
            {
                var item = entry with { Id = Guid.NewGuid(), StartedUtc = now.AddTicks(i), UpdatedUtc = now.AddTicks(i) };
                await store.SaveAsync(item, default); await store.SaveAsync(item with { Stage = OperationStage.Cancelled }, default);
            }
            var history = await store.ReadAsync(default);
            check(history.Count == 64 && history.Any(e => e.Id == entry.Id && !e.IsFinal), "Retention caps history while preserving unfinished operations");
            var closed = history.First(e => e.IsFinal);
            try { await store.SaveAsync(closed with { Stage = OperationStage.Reviewed }, default); check(false, "Rewrite completed history"); }
            catch (InvalidDataException) { check(true, "Closed operation results cannot be rewritten"); }
            check(!Directory.EnumerateFiles(root, "*.tmp").Any(), "Atomic journal writes leave no temporary payload after success");
            var path = Path.Combine(root, "operations.json");
            foreach (var invalid in new[] { "{\"SchemaVersion\":1,\"SchemaVersion\":1,\"Entries\":[]}", "{\"SchemaVersion\":2,\"Entries\":[]}", "{\"SchemaVersion\":1,\"Entries\":null}", "{\"SchemaVersion\":1,\"Entries\":[],\"Command\":\"run\"}", new string('x', 128 * 1024 + 1) })
            {
                await File.WriteAllTextAsync(path, invalid);
                try { await store.ReadAsync(default); check(false, "Corrupt history"); }
                catch (InvalidDataException) { check(await File.ReadAllTextAsync(path) == invalid, "Reject corrupt/unsupported history without discarding evidence"); }
            }
        }
        finally { foreach (var file in Directory.EnumerateFiles(root)) File.Delete(file); Directory.Delete(root); }
    }
}
