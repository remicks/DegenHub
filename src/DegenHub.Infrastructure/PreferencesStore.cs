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
        if (stream.Length > MaximumBytes) throw new InvalidDataException("Preferences exceed the size limit.");
        using var buffer = new MemoryStream();
        var bytes = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(bytes, token)) != 0)
        {
            if (buffer.Length + count > MaximumBytes) throw new InvalidDataException("Preferences exceed the size limit.");
            buffer.Write(bytes, 0, count);
        }
        try
        {
            using var document = JsonDocument.Parse(buffer.ToArray(), new() { MaxDepth = 8 });
            RejectDuplicates(document.RootElement);
            return (JsonSerializer.Deserialize<Preferences>(buffer.ToArray(), Json) ?? throw new InvalidDataException("Empty preferences.")).Validate();
        }
        catch (JsonException ex) { throw new InvalidDataException("Saved preferences are invalid; the original file was retained.", ex); }
    }
    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate preference field.");
                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicates(item);
    }
    public async Task SaveAsync(Preferences preferences, CancellationToken cancellationToken)
        => await WriteAsync(null, preferences, cancellationToken);
    public Task<Preferences> UpdateAsync(Preferences baseline, Preferences desired, CancellationToken token)
        => WriteAsync(baseline, desired, token);
    private async Task<Preferences> WriteAsync(Preferences? baseline, Preferences preferences, CancellationToken cancellationToken)
    {
        preferences = preferences.Validate();
        await gate.WaitAsync(cancellationToken);
        string? temporary = null;
        bool owned = false;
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
            temporary = Path.Combine(root, "settings-" + Guid.NewGuid().ToString("N") + ".tmp");
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            {
                owned = true;
                await output.WriteAsync(bytes, cancellationToken);
                await output.FlushAsync(cancellationToken); output.Flush(true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            CheckPath(target);
            File.Move(temporary, target, overwrite: true);
            temporary = null;
            return preferences;
        }
        finally
        {
            if (owned && temporary is not null) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            gate.Release();
        }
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
    private static void CheckPath(string path)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if (Path.Exists(current) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked settings paths are not supported.");
    }
}
