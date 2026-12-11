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
        SafePath(root);
        var path = Path.Combine(root, fileName);
        if (!File.Exists(path) && seedFileName is not null) path = Path.Combine(root, seedFileName);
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
    public Task SaveAsync(UpdateCheckpoint checkpoint, CancellationToken token) =>
        SafeFiles.WriteAtomicAsync(Path.Combine(root, fileName), JsonSerializer.SerializeToUtf8Bytes(checkpoint), LinkMessage, token);
    public static void SafePath(string path) => SafeFiles.RejectLinks(path, LinkMessage);
}
