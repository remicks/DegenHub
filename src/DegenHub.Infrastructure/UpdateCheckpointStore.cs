using System.Text.Json;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

/// <summary>
/// Remembers the highest authenticated manifest sequence. Each release channel keeps its own file, so checking Beta
/// never blocks a lower-numbered Stable release.
/// </summary>
public sealed class UpdateCheckpointStore(string directory, string fileName = UpdateCheckpointStore.LegacyFile, string? seedFileName = null) : IUpdateCheckpointStore
{
    /// <summary>The single shared checkpoint used before 0.2.16. Beta continues from it; Stable starts its own.</summary>
    public const string LegacyFile = "update-checkpoint.json";
    private const string LinkMessage = "Linked update state/cache paths are not allowed.";
    private readonly string root = Path.GetFullPath(directory);
    public static UpdateCheckpointStore ForStable(string directory) => new(directory, "update-checkpoint-stable.json");
    public static UpdateCheckpointStore ForBeta(string directory) => new(directory, "update-checkpoint-beta.json", LegacyFile);
    public async Task<UpdateCheckpoint?> LoadAsync(CancellationToken token)
    {
        var path = CurrentPath();
        if (path is null) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (input.Length > 2048) throw new InvalidDataException("Update checkpoint is invalid.");
            var bytes = new byte[checked((int)input.Length)]; await input.ReadExactlyAsync(bytes, token);
            var value = StrictJson.Read<UpdateCheckpoint>(bytes, 2048);
            if (value.Sequence <= 0 || value.ManifestSha256 is not { Length: 64 } ||
                !value.ManifestSha256.All(char.IsAsciiHexDigit) || value.LastVerifiedUtc == default)
                throw new InvalidDataException("Update checkpoint is invalid.");
            return value;
        }
        catch (InvalidDataException ex)
        { throw UnreadableState.Create(StateFile.UpdateCheckpoint, "Update checkpoint is invalid. Automatic trust reset is not allowed.", ex); }
    }
    /// <summary>The file <see cref="LoadAsync"/> reads, or null when there is none.</summary>
    private string? CurrentPath()
    {
        SafePath(root);
        var path = Path.Combine(root, fileName);
        if (!File.Exists(path) && seedFileName is not null) path = Path.Combine(root, seedFileName);
        if (!File.Exists(path)) return null;
        SafePath(path);
        return path;
    }
    /// <summary>
    /// Only on the user's request: sets an unreadable checkpoint aside as name.corrupt-&lt;time&gt;. This gives up the
    /// rollback protection it held: the next check trusts the newest signed manifest that is still valid and newer than
    /// the running version. A readable checkpoint is never reset; null is returned.
    /// </summary>
    public async Task<string?> SetAsideAsync(CancellationToken token)
    {
        if (CurrentPath() is not { } path) return null;
        try { await LoadAsync(token); return null; }
        catch (InvalidDataException ex) when (UnreadableState.Of(ex) == StateFile.UpdateCheckpoint) { }
        return SafeFiles.SetAside(path, LinkMessage);
    }
    public Task SaveAsync(UpdateCheckpoint checkpoint, CancellationToken token) =>
        SafeFiles.WriteAtomicAsync(Path.Combine(root, fileName), JsonSerializer.SerializeToUtf8Bytes(checkpoint), LinkMessage, token);
    public static void SafePath(string path) => SafeFiles.RejectLinks(path, LinkMessage);
}
