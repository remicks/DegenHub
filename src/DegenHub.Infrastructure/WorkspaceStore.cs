using System.Text.Json;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

public sealed class WorkspaceStore(string directory) : IWorkspaceStore
{
    private readonly string root = Path.GetFullPath(directory);
    private readonly SemaphoreSlim gate = new(1, 1);
    public const int MaximumBytes = 4096;
    public async Task<WorkspaceState?> LoadAsync(CancellationToken token)
    {
        await gate.WaitAsync(token);
        try
        {
            var path = Path.Combine(root, "workspace.json"); UpdateCheckpointStore.SafePath(path);
            if (!File.Exists(path)) return null;
            await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, true);
            if (input.Length is <= 0 or > MaximumBytes) throw new InvalidDataException("Workspace state exceeds its limit.");
            using var buffer = new MemoryStream(); var block = new byte[1024]; int count;
            while ((count = await input.ReadAsync(block, token)) != 0)
            {
                if (buffer.Length + count > MaximumBytes) throw new InvalidDataException("Workspace state exceeds its limit.");
                buffer.Write(block, 0, count);
            }
            return StrictJson.Read<WorkspaceState>(buffer.ToArray(), MaximumBytes).Validate();
        }
        finally { gate.Release(); }
    }
    public async Task SaveAsync(WorkspaceState state, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(state.Validate(), StrictJson.Options);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Workspace state exceeds its limit.");
        await gate.WaitAsync(token); string? temporary = null; bool owned = false;
        try
        {
            UpdateCheckpointStore.SafePath(root); Directory.CreateDirectory(root); UpdateCheckpointStore.SafePath(root);
            var target = Path.Combine(root, "workspace.json"); UpdateCheckpointStore.SafePath(target);
            temporary = Path.Combine(root, "workspace-" + Guid.NewGuid().ToString("N") + ".tmp");
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            { owned = true; await output.WriteAsync(bytes, token); await output.FlushAsync(token); output.Flush(true); }
            token.ThrowIfCancellationRequested(); UpdateCheckpointStore.SafePath(target); File.Move(temporary, target, true); temporary = null;
        }
        finally
        {
            if (owned && temporary is not null) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            gate.Release();
        }
    }
    public async Task ClearAsync(CancellationToken token)
    {
        await gate.WaitAsync(token);
        try { token.ThrowIfCancellationRequested(); var path = Path.Combine(root, "workspace.json"); UpdateCheckpointStore.SafePath(path); File.Delete(path); }
        finally { gate.Release(); }
    }
}
