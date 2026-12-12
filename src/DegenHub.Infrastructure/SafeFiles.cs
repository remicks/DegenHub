namespace DegenHub.Infrastructure;

/// <summary>Shared file-safety helpers: link refusal, size-bounded reads and atomic replace-on-write.</summary>
public static class SafeFiles
{
    /// <summary>
    /// True for symbolic links and junctions. Other reparse points, such as OneDrive Files On-Demand folders,
    /// are ordinary local storage and are allowed.
    /// </summary>
    public static bool IsLink(string path)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) == 0) return false;
        FileSystemInfo info = (attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(path) : new FileInfo(path);
        return info.LinkTarget is not null;
    }

    /// <summary>Throws when the path or any existing ancestor is a symbolic link or junction.</summary>
    public static void RejectLinks(string path, string message)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if (Path.Exists(current) && IsLink(current)) throw new IOException(message);
    }

    /// <summary>Reads a stream into memory, refusing anything over <paramref name="maximum"/> bytes.</summary>
    public static async Task<byte[]> ReadBoundedAsync(Stream input, int maximum, string tooLarge, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        var block = new byte[16384]; int count;
        while ((count = await input.ReadAsync(block, token).ConfigureAwait(false)) != 0)
        {
            if (buffer.Length + count > maximum) throw new InvalidDataException(tooLarge);
            buffer.Write(block, 0, count);
        }
        return buffer.ToArray();
    }

    /// <summary>
    /// Renames an unreadable file to <c>name.corrupt-yyyyMMddHHmmss</c> in the same folder and returns the new name,
    /// or null when there is no file. The original bytes are kept for support; nothing is deleted.
    /// </summary>
    public static string? SetAside(string path, string linkMessage)
    {
        RejectLinks(path, linkMessage);
        if (!File.Exists(path)) return null;
        var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var target = path + ".corrupt-" + stamp;
        for (int n = 2; File.Exists(target); n++) target = path + ".corrupt-" + stamp + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        File.Move(path, target);
        return Path.GetFileName(target);
    }

    /// <summary>
    /// Writes through a flushed temporary file in the same folder, then replaces <paramref name="target"/> in one move.
    /// A cancelled or failed write leaves the previous file intact and removes only the temporary file it created.
    /// </summary>
    public static async Task WriteAtomicAsync(string target, ReadOnlyMemory<byte> bytes, string linkMessage, CancellationToken token)
    {
        var folder = Path.GetDirectoryName(target)!;
        RejectLinks(folder, linkMessage); Directory.CreateDirectory(folder); RejectLinks(target, linkMessage);
        var temporary = Path.Combine(folder, Path.GetFileNameWithoutExtension(target) + "-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool owned = false;
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            {
                owned = true;
                await output.WriteAsync(bytes, token).ConfigureAwait(false);
                await output.FlushAsync(token).ConfigureAwait(false); output.Flush(true);
            }
            token.ThrowIfCancellationRequested(); RejectLinks(target, linkMessage);
            File.Move(temporary, target, overwrite: true);
            owned = false;
        }
        finally
        {
            if (owned) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }
}
