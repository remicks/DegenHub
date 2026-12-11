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
            var bytes = await SafeFiles.ReadBoundedAsync(input, MaximumBytes, "Workspace state exceeds its limit.", token);
            return StrictJson.Read<WorkspaceState>(bytes, MaximumBytes).Validate();
        }
        finally { gate.Release(); }
    }
    public async Task SaveAsync(WorkspaceState state, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(state.Validate(), StrictJson.Options);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Workspace state exceeds its limit.");
        await gate.WaitAsync(token);
        try { await SafeFiles.WriteAtomicAsync(Path.Combine(root, "workspace.json"), bytes, "Linked update state/cache paths are not allowed.", token); }
        finally { gate.Release(); }
    }
    public async Task ClearAsync(CancellationToken token)
    {
        await gate.WaitAsync(token);
        try { token.ThrowIfCancellationRequested(); var path = Path.Combine(root, "workspace.json"); UpdateCheckpointStore.SafePath(path); File.Delete(path); }
        finally { gate.Release(); }
    }
}
