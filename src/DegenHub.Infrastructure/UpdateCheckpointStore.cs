using System.Text.Json;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

public sealed class UpdateCheckpointStore(string directory) : IUpdateCheckpointStore
{
    private readonly string root = Path.GetFullPath(directory);
    public async Task<UpdateCheckpoint?> LoadAsync(CancellationToken token)
    {
        SafePath(root);
        var path = Path.Combine(root, "update-checkpoint.json");
        if (!File.Exists(path)) return null;
        SafePath(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length > 2048) throw new InvalidDataException("Update checkpoint is invalid.");
        var bytes = new byte[checked((int)input.Length)]; await input.ReadExactlyAsync(bytes, token);
        var value = StrictJson.Read<UpdateCheckpoint>(bytes, 2048);
        if (value.Sequence <= 0 || value.ManifestSha256 is not { Length: 64 } ||
            !value.ManifestSha256.All(char.IsAsciiHexDigit) || value.LastVerifiedUtc == default)
            throw new InvalidDataException("Update checkpoint is invalid. Automatic trust reset is not allowed.");
        return value;
    }
    public async Task SaveAsync(UpdateCheckpoint checkpoint, CancellationToken token)
    {
        SafePath(root); Directory.CreateDirectory(root); SafePath(root);
        var destination = Path.Combine(root, "update-checkpoint.json"); SafePath(destination);
        var temporary = Path.Combine(root, "checkpoint-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool owned = false;
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            {
                owned = true; await JsonSerializer.SerializeAsync(output, checkpoint, cancellationToken: token);
                await output.FlushAsync(token); output.Flush(true);
            }
            token.ThrowIfCancellationRequested(); SafePath(destination);
            File.Move(temporary, destination, true);
        }
        finally { if (owned) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } } }
    }
    public static void SafePath(string path)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if (Path.Exists(current) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked update state/cache paths are not allowed.");
    }
}
