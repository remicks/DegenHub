using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

/// <summary>
/// Installs a signature-verified DegenHub ZIP over the running app folder. Windows allows renaming files in use,
/// so each replaced file moves into a same-volume backup folder before the new file is copied in. Files that are
/// not in the package are never touched. Any failure restores the backup, and the journal allows a later rollback.
/// </summary>
public static class SelfUpdateInstaller
{
    public const string ExecutableName = "DegenHub.App.exe";
    public const string BackupFolderName = "_previous-version";
    public const string TrashFolderName = "_update-trash";
    private const string JournalName = "update-journal.json";
    private const int MaximumEntries = 4000;
    private const long MaximumEntryBytes = 512L * 1024 * 1024;
    private const long MaximumExpandedBytes = 2L * 1024 * 1024 * 1024;
    public sealed class Journal
    {
        public string FromVersion { get; set; } = "";
        public string ToVersion { get; set; } = "";
        public List<string> Replaced { get; set; } = [];
        public List<string> Added { get; set; } = [];
    }

    /// <summary>Refuses development output, network or linked folders, and folders the current user cannot write.</summary>
    public static void EnsureInstallable(string appDirectory)
    {
        var full = Path.GetFullPath(appDirectory);
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Network)
            throw new InvalidOperationException("DegenHub is running from a network location. Updates install only into a local folder.");
        if (Regex.IsMatch(full, @"[\\/]bin[\\/](Debug|Release)[\\/]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidOperationException("This copy is a development build. Updates install only into an installed or portable DegenHub folder.");
        UpdateCheckpointStore.SafePath(full);
        if (!File.Exists(Path.Combine(full, ExecutableName))) throw new InvalidOperationException("The app folder does not contain " + ExecutableName + ".");
        var probe = Path.Combine(full, ".update-probe-" + Guid.NewGuid().ToString("N"));
        try { File.WriteAllText(probe, ""); File.Delete(probe); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new InvalidOperationException("DegenHub cannot write to its folder (" + full + "). Install the update manually from the releases page.", ex); }
    }

    /// <summary>Rehashes a staged package against its signed size and hash immediately before use.</summary>
    public static void VerifyStaged(VerifiedUpdatePackage package)
    {
        UpdateCheckpointStore.SafePath(package.Path);
        using var input = new FileStream(package.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != package.SizeBytes || Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant() != package.Sha256)
            throw new InvalidDataException("The staged update no longer matches its signed hash.");
    }

    public static void InspectPackage(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.Entries.Count is < 1 or > MaximumEntries) throw new InvalidDataException("Invalid update archive entry count.");
        long size = 0; var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/'); size += entry.Length;
            var first = name.Split('/')[0];
            if (name.Length is 0 or > 512 || name.StartsWith('/') || name.Contains(':') || name.Split('/').Any(part => part == "..") || !names.Add(name) ||
                (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 || entry.Length > MaximumEntryBytes || size > MaximumExpandedBytes ||
                first.Equals(BackupFolderName, StringComparison.OrdinalIgnoreCase) || first.Equals(TrashFolderName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe or oversized update archive.");
        }
        if (!names.Contains(ExecutableName)) throw new InvalidDataException("This package does not contain " + ExecutableName + ".");
    }

    /// <summary>Verifies, inspects and extracts a signed package into a new empty folder.</summary>
    public static string Extract(VerifiedUpdatePackage package, string destination)
    {
        VerifyStaged(package); InspectPackage(package.Path);
        if (Directory.Exists(destination)) Directory.Delete(destination, true);
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(package.Path);
        foreach (var entry in zip.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(root, entry.FullName.Replace('\\', '/')));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe update archive path.");
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, false);
        }
        return destination;
    }

    public static Journal? ReadJournal(string appDirectory)
    {
        var path = Path.Combine(Path.GetFullPath(appDirectory), BackupFolderName, JournalName);
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Journal>(File.ReadAllText(path)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Deletes leftovers from earlier swaps once the process that used them has exited. Failures are ignored.</summary>
    public static void CleanTrash(string appDirectory)
    {
        var trash = Path.Combine(Path.GetFullPath(appDirectory), TrashFolderName);
        try { if (Directory.Exists(trash)) Directory.Delete(trash, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Applies an extracted update. On failure the original files are restored and the exception rethrown.</summary>
    public static void Apply(string extractedDirectory, string appDirectory, string fromVersion, string toVersion)
    {
        appDirectory = Path.GetFullPath(appDirectory);
        // A framework-dependent package over a self-contained install would leave an app that needs a system .NET runtime.
        foreach (var runtimeFile in new[] { "coreclr.dll", "hostfxr.dll" })
            if (File.Exists(Path.Combine(appDirectory, runtimeFile)) && !File.Exists(Path.Combine(extractedDirectory, runtimeFile)))
                throw new InvalidDataException("This update package does not include the .NET runtime that this DegenHub install uses. Nothing was changed.");
        var backup = Path.Combine(appDirectory, BackupFolderName);
        if (Directory.Exists(backup)) MoveDirectory(backup, Path.Combine(appDirectory, TrashFolderName, "old-backup-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(backup);
        var journal = new Journal { FromVersion = fromVersion, ToVersion = toVersion };
        var journalPath = Path.Combine(backup, JournalName);
        void Save() => File.WriteAllText(journalPath, JsonSerializer.Serialize(journal));
        Save();
        try
        {
            var files = Directory.EnumerateFiles(extractedDirectory, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(extractedDirectory, file))
                // Swap the launcher last so a failure leaves the old executable in place for as long as possible.
                .OrderBy(relative => relative.Equals(ExecutableName, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var relative in files)
            {
                var target = Inside(appDirectory, relative);
                if (File.Exists(target)) { MoveInto(target, Inside(backup, relative)); journal.Replaced.Add(relative); }
                else journal.Added.Add(relative);
                Save();
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(extractedDirectory, relative), target, false);
            }
        }
        catch
        {
            Restore(appDirectory, journal);
            throw;
        }
    }

    /// <summary>Restores the version recorded in the backup folder and returns it.</summary>
    public static string RestorePrevious(string appDirectory)
    {
        appDirectory = Path.GetFullPath(appDirectory);
        var journal = ReadJournal(appDirectory) ?? throw new InvalidOperationException("No previous version is available to restore.");
        Restore(appDirectory, journal);
        return journal.FromVersion;
    }

    private static void Restore(string appDirectory, Journal journal)
    {
        var backup = Path.Combine(appDirectory, BackupFolderName);
        var trash = Path.Combine(appDirectory, TrashFolderName, "rollback-" + Guid.NewGuid().ToString("N"));
        var errors = new List<string>();
        foreach (var relative in journal.Added.Concat(journal.Replaced))
        {
            try { var current = Inside(appDirectory, relative); if (File.Exists(current)) MoveInto(current, Inside(trash, relative)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(relative + ": " + ex.Message); }
        }
        foreach (var relative in journal.Replaced)
        {
            try { var saved = Inside(backup, relative); if (File.Exists(saved)) MoveInto(saved, Inside(appDirectory, relative)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(relative + ": " + ex.Message); }
        }
        if (errors.Count == 0) MoveDirectory(backup, Path.Combine(appDirectory, TrashFolderName, "used-backup-" + Guid.NewGuid().ToString("N")));
        else throw new IOException("Some files could not be restored. The previous files remain in " + backup + ".\n" + string.Join("\n", errors.Take(5)));
    }

    private static string Inside(string root, string relative)
    {
        var baseDirectory = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(baseDirectory, relative));
        if (!full.StartsWith(baseDirectory, StringComparison.OrdinalIgnoreCase)) throw new IOException("Path escapes the app folder: " + relative);
        return full;
    }
    private static void MoveInto(string source, string destination)
    { Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Move(source, destination, true); }
    private static void MoveDirectory(string source, string destination)
    {
        if (!Directory.Exists(source)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        Directory.Move(source, destination);
    }
}
