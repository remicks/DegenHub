using System.Text.Json;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

/// <summary>Private bounded history. Never stores paths, URLs, arbitrary errors or execution plans.</summary>
public sealed class OperationHistoryStore(string directory) : IOperationHistoryStore
{
    private const int MaximumBytes = 128 * 1024;
    private const int MaximumEntries = 64;
    private readonly string root = Path.GetFullPath(directory);
    private readonly SemaphoreSlim gate = new(1, 1);
    private sealed record Document(int SchemaVersion, OperationEntry[] Entries);
    public IDisposable AcquireOperationLease()
    {
        UpdateCheckpointStore.SafePath(root); Directory.CreateDirectory(root); UpdateCheckpointStore.SafePath(root);
        var path = Path.Combine(root, "management.lock"); UpdateCheckpointStore.SafePath(path);
        try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) { throw new IOException("Another DegenHub operation is active, or its operation lock is unavailable.", ex); }
    }
    public async Task<IReadOnlyList<OperationEntry>> ReadAsync(CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try { return await ReadCoreAsync(token).ConfigureAwait(false); }
        finally { gate.Release(); }
    }
    private async Task<OperationEntry[]> ReadCoreAsync(CancellationToken token)
    {
        UpdateCheckpointStore.SafePath(root);
        var path = Path.Combine(root, "operations.json"); UpdateCheckpointStore.SafePath(path);
        if (!File.Exists(path)) return [];
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, true);
        if (input.Length is <= 0 or > MaximumBytes) throw new InvalidDataException("Operation history size is invalid; the original file was retained.");
        var bytes = new byte[checked((int)input.Length)]; await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        var document = StrictJson.Read<Document>(bytes, MaximumBytes);
        if (document.SchemaVersion != 1 || document.Entries is null || document.Entries.Length > MaximumEntries ||
            document.Entries.Any(e => e is null) || document.Entries.Select(e => e.Id).Distinct().Count() != document.Entries.Length)
            throw new InvalidDataException("Operation history is invalid; the original file was retained.");
        foreach (var entry in document.Entries) entry.Validate();
        return document.Entries.OrderByDescending(e => e.StartedUtc).ToArray();
    }
    public async Task SaveAsync(OperationEntry entry, CancellationToken token)
    {
        entry.Validate(); await gate.WaitAsync(token).ConfigureAwait(false);
        string? temporary = null; bool owned = false;
        try
        {
            var entries = (await ReadCoreAsync(token).ConfigureAwait(false)).ToList();
            var old = entries.SingleOrDefault(e => e.Id == entry.Id);
            if (old is not null && (!old.CanAdvanceTo(entry.Stage) || old.AppId != entry.AppId || old.Action != entry.Action || old.PreviousVersion != entry.PreviousVersion ||
                old.TargetVersion != entry.TargetVersion || old.StartedUtc != entry.StartedUtc || old.UpdatedUtc > entry.UpdatedUtc ||
                old.NativeFileName is not null && old.NativeFileName != entry.NativeFileName)) throw new InvalidDataException("Operation history identity or terminal state cannot be changed.");
            if (old is null && entry.Stage != OperationStage.Preparing) throw new InvalidDataException("New operations must start in preparation.");
            entries.RemoveAll(e => e.Id == entry.Id); entries.Add(entry);
            var active = entries.Where(e => !e.IsFinal).ToArray();
            if (active.Length > MaximumEntries) throw new InvalidDataException("Too many unfinished operations require review.");
            entries = active.Concat(entries.Where(e => e.IsFinal).OrderByDescending(e => e.StartedUtc).Take(MaximumEntries - active.Length)).OrderByDescending(e => e.StartedUtc).ToList();
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(1, entries.ToArray()), StrictJson.Options);
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("Operation history exceeds its size limit.");
            UpdateCheckpointStore.SafePath(root); Directory.CreateDirectory(root); UpdateCheckpointStore.SafePath(root);
            var target = Path.Combine(root, "operations.json"); UpdateCheckpointStore.SafePath(target);
            temporary = Path.Combine(root, "operations-" + Guid.NewGuid().ToString("N") + ".tmp");
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            { owned = true; await output.WriteAsync(bytes, token).ConfigureAwait(false); await output.FlushAsync(token).ConfigureAwait(false); output.Flush(true); }
            token.ThrowIfCancellationRequested(); UpdateCheckpointStore.SafePath(target); File.Move(temporary, target, true); temporary = null;
        }
        finally
        {
            if (owned && temporary is not null) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            gate.Release();
        }
    }
}
