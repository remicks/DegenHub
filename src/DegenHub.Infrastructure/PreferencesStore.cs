using System.Text.Json;
using System.Text.Json.Serialization;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

public sealed class PreferencesStore(string directory) : IPreferencesStore
{
    private const int MaximumBytes = 64 * 1024;
    private readonly string root = Path.GetFullPath(directory);
    private readonly SemaphoreSlim gate = new(1, 1);
    private static readonly JsonSerializerOptions Json = new() {
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8, Converters = { new JsonStringEnumConverter<ReleaseChannel>(allowIntegerValues: false) }
    };
    public async Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var path = Path.Combine(root, "settings.json");
            CheckPath(root);
            if (!File.Exists(path)) return (new(), null);
            CheckPath(path);
            var value = await ReadAsync(path, cancellationToken);
            return (value, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        {
            return (new(), "Saved preferences could not be read. Defaults are in use; the original file has been retained.");
        }
        finally { gate.Release(); }
    }
    private static async Task<Preferences> ReadAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, true);
        try
        {
            if (stream.Length > MaximumBytes) throw new InvalidDataException("Preferences exceed the size limit.");
            var bytes = await SafeFiles.ReadBoundedAsync(stream, MaximumBytes, "Preferences exceed the size limit.", token);
            using var document = JsonDocument.Parse(bytes, new() { MaxDepth = 8 });
            StrictJson.RejectDuplicateFields(document.RootElement);
            return (JsonSerializer.Deserialize<Preferences>(bytes, Json) ?? throw new InvalidDataException("Empty preferences.")).Validate();
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException)
        { throw UnreadableState.Create(StateFile.Settings, "Saved preferences are invalid; the original file was retained.", ex); }
    }
    public async Task SaveAsync(Preferences preferences, CancellationToken cancellationToken)
        => await WriteAsync(null, preferences, cancellationToken);
    public Task<Preferences> UpdateAsync(Preferences baseline, Preferences desired, CancellationToken token)
        => WriteAsync(baseline, desired, token);
    private async Task<Preferences> WriteAsync(Preferences? baseline, Preferences preferences, CancellationToken cancellationToken)
    {
        preferences = preferences.Validate();
        await gate.WaitAsync(cancellationToken);
        try
        {
            CheckPath(root); Directory.CreateDirectory(root); CheckPath(root);
            // File sharing is enforced across processes. Never remove the lock path while another writer may open it.
            using var writer = await AcquireWriterAsync(cancellationToken);
            var target = Path.Combine(root, "settings.json");
            CheckPath(target);
            if (baseline is not null)
                preferences = PreferenceChanges.Merge(baseline, preferences, File.Exists(target) ? await ReadAsync(target, cancellationToken) : new Preferences());
            var bytes = JsonSerializer.SerializeToUtf8Bytes(preferences, Json);
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("Preferences exceed the size limit.");
            await SafeFiles.WriteAtomicAsync(target, bytes, LinkMessage, cancellationToken);
            return preferences;
        }
        finally { gate.Release(); }
    }
    /// <summary>
    /// Sets an unreadable settings.json aside as settings.json.corrupt-&lt;time&gt; so preferences can be saved again.
    /// A file that reads correctly is left alone and null is returned.
    /// </summary>
    public async Task<string?> SetAsideAsync(CancellationToken token)
    {
        await gate.WaitAsync(token);
        try
        {
            CheckPath(root);
            if (!Directory.Exists(root)) return null;
            using var writer = await AcquireWriterAsync(token);
            var target = Path.Combine(root, "settings.json");
            CheckPath(target);
            if (!File.Exists(target)) return null;
            try { await ReadAsync(target, token); return null; }
            catch (InvalidDataException ex) when (UnreadableState.Of(ex) == StateFile.Settings) { }
            return SafeFiles.SetAside(target, LinkMessage);
        }
        finally { gate.Release(); }
    }
    private async Task<FileStream> AcquireWriterAsync(CancellationToken token)
    {
        var path = Path.Combine(root, "settings.lock");
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested(); CheckPath(path);
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (attempt < 40) { await Task.Delay(50, token); }
        }
    }
    private const string LinkMessage = "Linked settings paths are not supported.";
    private static void CheckPath(string path) => SafeFiles.RejectLinks(path, LinkMessage);
}
