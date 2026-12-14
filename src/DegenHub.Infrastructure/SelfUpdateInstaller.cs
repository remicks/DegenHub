using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

/// <summary>
/// Installs a signature-verified DegenHub ZIP over the running app folder. Windows allows renaming files in use,
/// so each replaced file moves into a same-volume backup folder before the new file is copied in. Files that are
/// not in the package are never touched. Every step is journaled before it happens, so a failed or interrupted
/// install can always be rolled back, and rolling back can safely be repeated.
/// </summary>
public static class SelfUpdateInstaller
{
    public const string ExecutableName = "DegenHub.App.exe";
    public const string EntryAssemblyName = "DegenHub.App.dll";
    public const string BackupFolderName = "_previous-version";
    public const string TrashFolderName = "_update-trash";
    private const string JournalName = "update-journal.json";
    /// <summary>Held for the whole of <see cref="Apply"/> and <see cref="RestorePrevious"/>, by any process.</summary>
    public const string InstallLockName = ".update-install.lock";
    private const int MaximumEntries = 4000;
    private const long MaximumExpandedBytes = 2L * 1024 * 1024 * 1024;
    public sealed class Journal
    {
        public string FromVersion { get; set; } = "";
        public string ToVersion { get; set; } = "";
        /// <summary>Set only after every file is in place. A journal without it marks an interrupted install.</summary>
        public bool Completed { get; set; }
        public List<string> Replaced { get; set; } = [];
        public List<string> Added { get; set; } = [];
        /// <summary>A staged addition remains here until its atomic move into the app directory succeeds.</summary>
        public Guid? AdditionStagingId { get; set; }
    }

    /// <summary>Refuses development output, network or linked folders, and folders the current user cannot write.</summary>
    public static void EnsureInstallable(string appDirectory)
    {
        var full = Path.GetFullPath(appDirectory);
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Network)
            throw new InvalidOperationException("DegenHub is running from a network location. Updates install only into a local folder.");
        if (Regex.IsMatch(full, @"[\\/]bin[\\/](Debug|Release)[\\/]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidOperationException("This copy is a development build. Updates install only into an installed or portable DegenHub folder.");
        try { UpdateCheckpointStore.SafePath(full); }
        catch (IOException ex) { throw new InvalidOperationException("DegenHub's folder (" + full + ") is inside a linked folder. Install the update manually from the releases page.", ex); }
        if (!File.Exists(Path.Combine(full, ExecutableName))) throw new InvalidOperationException("The app folder does not contain " + ExecutableName + ".");
        var probe = Path.Combine(full, ".update-probe-" + Guid.NewGuid().ToString("N"));
        try { File.WriteAllText(probe, ""); File.Delete(probe); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new InvalidOperationException("DegenHub cannot write to its folder (" + full + "). Install the update manually from the releases page.", ex); }
    }

    /// <summary>
    /// Hashes, inspects and extracts a signed package through one locked handle, so the bytes extracted are the bytes
    /// that matched the signed size and SHA-256. The destination must not exist yet.
    /// </summary>
    public static string Extract(VerifiedUpdatePackage package, string destination)
    {
        UpdateCheckpointStore.SafePath(package.Path);
        if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("The extraction folder already exists.");
        using var input = new FileStream(package.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != package.SizeBytes || Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant() != package.Sha256)
            throw new InvalidDataException("The staged update no longer matches its signed hash.");
        input.Position = 0;
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        Inspect(zip);
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        try
        {
            foreach (var entry in zip.Entries)
            {
                var target = Path.GetFullPath(Path.Combine(root, entry.FullName.Replace('\\', '/')));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe update archive path.");
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, false);
            }
        }
        catch { TryDeleteDirectory(destination); throw; }
        return destination;
    }

    private static void Inspect(ZipArchive zip)
    {
        if (zip.Entries.Count is < 1 or > MaximumEntries) throw new InvalidDataException("Invalid update archive entry count.");
        long size = 0; var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/'); size += entry.Length;
            var first = name.Split('/')[0];
            if (name.Length is 0 or > 512 || name.StartsWith('/') || name.Contains(':') || name.Split('/').Any(part => part == "..") || !names.Add(name) ||
                (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 || entry.Length > UpdateManifestVerifier.MaximumPackageBytes || size > MaximumExpandedBytes ||
                first.Equals(BackupFolderName, StringComparison.OrdinalIgnoreCase) || first.Equals(TrashFolderName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe or oversized update archive.");
        }
        if (!names.Contains(ExecutableName)) throw new InvalidDataException("This package does not contain " + ExecutableName + ".");
    }

    public static Journal? ReadJournal(string appDirectory)
    {
        var path = Path.Combine(Path.GetFullPath(appDirectory), BackupFolderName, JournalName);
        try
        {
            if (!File.Exists(path)) return null;
            var journal = JsonSerializer.Deserialize<Journal>(File.ReadAllText(path));
            if (journal is null) return null;
            journal.Replaced ??= []; journal.Added ??= []; journal.FromVersion ??= ""; journal.ToVersion ??= "";
            return journal;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>True when an install stopped before finishing and its files should be put back before the app starts.</summary>
    public static bool HasInterruptedInstall(string appDirectory) => ReadJournal(appDirectory) is { Completed: false };

    /// <summary>Deletes leftovers from earlier swaps once the process that used them has exited. Failures are ignored.</summary>
    public static void CleanTrash(string appDirectory) => TryDeleteDirectory(Path.Combine(Path.GetFullPath(appDirectory), TrashFolderName));

    /// <summary>
    /// Takes the folder's install lock, or returns null while another process (an in-app update, Setup or a restore)
    /// holds it. The lock file is removed when released, and Windows releases it if that process dies.
    /// </summary>
    public static IDisposable? TryLockInstall(string appDirectory)
    {
        var path = Path.Combine(Path.GetFullPath(appDirectory), InstallLockName);
        try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        // A sharing violation, or a lock file another process is deleting, both mean someone else holds it.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
    private static IDisposable LockInstall(string appDirectory) => TryLockInstall(appDirectory)
        ?? throw new IOException("Another DegenHub install, update or restore is running in this folder. Nothing was changed. Try again when it finishes.");

    /// <summary>
    /// Puts back the previous version if an install stopped part-way, unless another process is installing right now.
    /// Returns the restored version, or null when nothing was restored.
    /// </summary>
    public static string? RecoverInterruptedInstall(string appDirectory)
    {
        if (!HasInterruptedInstall(appDirectory)) return null;
        // An unfinished journal also describes an install that is still running in another process. Only roll back
        // when nobody holds the install lock, so recovery never moves files under a live update.
        using var held = TryLockInstall(appDirectory);
        if (held is null || ReadJournal(appDirectory) is not { Completed: false } journal) return null;
        Restore(Path.GetFullPath(appDirectory), journal);
        return journal.FromVersion;
    }

    /// <summary>Applies an extracted update. On failure the original files are restored and the exception rethrown.</summary>
    public static void Apply(string extractedDirectory, string appDirectory, string fromVersion, string toVersion)
    {
        appDirectory = Path.GetFullPath(appDirectory);
        using var held = LockInstall(appDirectory);
        // A framework-dependent package over a self-contained install would leave an app that needs a system .NET runtime.
        foreach (var runtimeFile in new[] { "coreclr.dll", "hostfxr.dll" })
            if (File.Exists(Path.Combine(appDirectory, runtimeFile)) && !File.Exists(Path.Combine(extractedDirectory, runtimeFile)))
                throw new InvalidDataException("This update package does not include the .NET runtime that this DegenHub install uses. Nothing was changed.");
        var backup = Path.Combine(appDirectory, BackupFolderName);
        if (Directory.Exists(backup)) MoveDirectory(backup, Path.Combine(appDirectory, TrashFolderName, "old-backup-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(backup);
        var journal = new Journal { FromVersion = fromVersion, ToVersion = toVersion };
        SaveJournal(appDirectory, journal);
        try
        {
            var files = Directory.EnumerateFiles(extractedDirectory, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(extractedDirectory, file))
                // Swap the entry assembly and launcher last so the old app stays whole for as long as possible.
                .OrderBy(relative => relative.Equals(ExecutableName, StringComparison.OrdinalIgnoreCase) ? 2 :
                    relative.Equals(EntryAssemblyName, StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToList();
            // Stage additions on the target volume before recording the plan. A staged copy proves the atomic move
            // never took place, even if another program created the destination in the meantime.
            journal.AdditionStagingId = Guid.NewGuid();
            var additionStaging = AdditionStaging(backup, journal.AdditionStagingId.Value);
            var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var relative in files)
            {
                if (File.Exists(Inside(appDirectory, relative))) { journal.Replaced.Add(relative); replaced.Add(relative); }
                else
                {
                    var staged = Inside(additionStaging, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                    File.Copy(Path.Combine(extractedDirectory, relative), staged, false);
                    journal.Added.Add(relative);
                }
            }
            SaveJournal(appDirectory, journal);
            foreach (var relative in files)
            {
                var target = Inside(appDirectory, relative);
                if (replaced.Contains(relative))
                {
                    if (!File.Exists(target)) throw new IOException("A program file changed during the update: " + relative);
                    MoveInto(target, Inside(backup, relative));
                    File.Copy(Path.Combine(extractedDirectory, relative), target, false);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(Inside(additionStaging, relative), target, false);
                }
            }
            journal.Completed = true; SaveJournal(appDirectory, journal);
        }
        catch
        {
            Restore(appDirectory, journal);
            throw;
        }
    }

    /// <summary>Restores the version recorded in the backup folder and returns it. Safe to repeat after a partial failure.</summary>
    public static string RestorePrevious(string appDirectory)
    {
        appDirectory = Path.GetFullPath(appDirectory);
        using var held = LockInstall(appDirectory);
        var journal = ReadJournal(appDirectory) ?? throw new InvalidOperationException("No previous version is available to restore.");
        Restore(appDirectory, journal);
        return journal.FromVersion;
    }

    private static void Restore(string appDirectory, Journal journal)
    {
        var backup = Path.Combine(appDirectory, BackupFolderName);
        var trash = Path.Combine(appDirectory, TrashFolderName, "rollback-" + Guid.NewGuid().ToString("N"));
        var errors = new List<string>();
        // Each entry leaves the journal only once it is fully undone, so a repeated restore never touches finished work.
        foreach (var relative in journal.Added.ToList())
        {
            try
            {
                var current = Inside(appDirectory, relative);
                var stillStaged = journal.AdditionStagingId is { } id && File.Exists(Inside(AdditionStaging(backup, id), relative));
                if (!stillStaged && File.Exists(current)) MoveInto(current, Inside(trash, relative));
                journal.Added.Remove(relative); SaveJournal(appDirectory, journal);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(relative + ": " + ex.Message); }
        }
        foreach (var relative in journal.Replaced.ToList())
        {
            try
            {
                var saved = Inside(backup, relative);
                // No backup copy means the original was never moved, so the file in place is still the original.
                if (File.Exists(saved))
                {
                    var current = Inside(appDirectory, relative);
                    if (File.Exists(current)) MoveInto(current, Inside(trash, relative));
                    MoveInto(saved, current);
                }
                journal.Replaced.Remove(relative); SaveJournal(appDirectory, journal);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(relative + ": " + ex.Message); }
        }
        if (errors.Count == 0) MoveDirectory(backup, Path.Combine(appDirectory, TrashFolderName, "used-backup-" + Guid.NewGuid().ToString("N")));
        else throw new IOException("Some files could not be restored. Try Restore again after closing other programs. The previous files remain in " + backup + ".\n" + string.Join("\n", errors.Take(5)));
    }

    /// <summary>Writes the journal through a flushed temporary file and an atomic replace, so a crash never leaves it truncated.</summary>
    private static void SaveJournal(string appDirectory, Journal journal)
    {
        var folder = Path.Combine(appDirectory, BackupFolderName);
        var temporary = Path.Combine(folder, JournalName + "." + Guid.NewGuid().ToString("N") + ".tmp");
        using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { JsonSerializer.Serialize(output, journal); output.Flush(true); }
        File.Move(temporary, Path.Combine(folder, JournalName), true);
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
    private static string AdditionStaging(string backup, Guid id) => Path.Combine(backup, ".pending-additions-" + id.ToString("N"));
    private static void MoveDirectory(string source, string destination)
    {
        if (!Directory.Exists(source)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        Directory.Move(source, destination);
    }
    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
