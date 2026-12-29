using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    public const string OwnershipManifestName = ".degenhub-files.json";
    /// <summary>Held for the whole of <see cref="Apply"/> and <see cref="RestorePrevious"/>, by any process.</summary>
    public const string InstallLockName = ".update-install.lock";
    private const int MaximumEntries = 4000;
    private const long MaximumExpandedBytes = 2L * 1024 * 1024 * 1024;
    public sealed class Journal
    {
        [JsonRequired] public string FromVersion { get; set; } = "";
        [JsonRequired] public string ToVersion { get; set; } = "";
        /// <summary>Set only after every file is in place. A journal without it marks an interrupted install.</summary>
        [JsonRequired] public bool Completed { get; set; }
        [JsonRequired] public List<string> Replaced { get; set; } = [];
        [JsonRequired] public List<string> Added { get; set; } = [];
        /// <summary>A staged addition remains here until its atomic move into the app directory succeeds.</summary>
        public Guid? AdditionStagingId { get; set; }
        public bool ManifestTracked { get; set; }
    }

    /// <summary>Refuses development output, network or linked folders, and folders the current user cannot write.</summary>
    public static void EnsureInstallable(string appDirectory)
    {
        EnsureInstallableLocation(appDirectory);
        if (ReadOwnershipManifest(appDirectory) is null)
            throw new InvalidOperationException("Program-file ownership is unknown. Use the official manual package in a new dedicated folder; the current files are preserved.");
        var full = Path.GetFullPath(appDirectory);
        var probe = Path.Combine(full, ".update-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new InvalidOperationException("DegenHub cannot write to its folder (" + full + "). Install the update manually from the releases page.", ex); }
    }

    /// <summary>Location suitability before any download; does not infer ownership from existing files.</summary>
    public static void EnsureInstallableLocation(string appDirectory)
    {
        var full = Path.GetFullPath(appDirectory);
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Network)
            throw new InvalidOperationException("DegenHub is running from a network location. Updates install only into a local folder.");
        if (Regex.IsMatch(full, @"[\\/]bin[\\/](Debug|Release)[\\/]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidOperationException("This copy is a development build. Updates install only into an installed or portable DegenHub folder.");
        try { RejectOwnedLinks(full); }
        catch (IOException ex) { throw new InvalidOperationException("DegenHub's folder (" + full + ") is inside a linked folder. Install the update manually from the releases page.", ex); }
        if (!File.Exists(Path.Combine(full, ExecutableName))) throw new InvalidOperationException("The app folder does not contain " + ExecutableName + ".");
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

    /// <summary>
    /// Establishes program-file ownership for an untouched copy extracted from the exact authenticated
    /// current release. The signed archive is compared without extracting or copying its contents.
    /// Files not in the archive are never adopted; no path is overwritten. Keep the same folder lease
    /// through initialization and update, and refuse pre-existing ownership/rollback state.
    /// </summary>
    public static void InitializePortableOwnership(VerifiedPortableInventory inventory, string appDirectory, string installedVersion,
        InstallLease? transaction = null)
    {
        if (!AppVersion.TryParse(installedVersion, out var version) || version!.ToString() != installedVersion || inventory.Version != installedVersion)
            throw new InvalidDataException("Portable inventory does not match the running version.");
        appDirectory = Path.GetFullPath(appDirectory);
        EnsureInstallableLocation(appDirectory);
        using var held = transaction is null ? LockInstall(appDirectory) : null;
        (transaction ?? held!).Verify(appDirectory);
        RejectOwnedLinks(appDirectory);
        var manifestPath = Path.Combine(appDirectory, OwnershipManifestName);
        if (ReadOwnershipManifest(appDirectory) is not null || Directory.Exists(manifestPath) || ReadJournal(appDirectory) is not null)
            throw new IOException("Existing ownership or rollback data must be reviewed. No portable ownership was written.");
        UpdateCheckpointStore.SafePath(inventory.Path);
        using var input = new FileStream(inventory.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != inventory.SizeBytes || Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant() != inventory.Sha256)
            throw new InvalidDataException("The portable inventory no longer matches its signed hash.");
        input.Position = 0;
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        Inspect(zip);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var handles = new List<FileStream>();
        string? temporary = null;
        try
        {
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
                var relative = ValidateRelativePath(entry.FullName);
                if (!names.Add(relative)) throw new InvalidDataException("Duplicate portable inventory path.");
                var path = Inside(appDirectory, relative);
                // Fail closed on missing, modified, linked, or inaccessible program files. These
                // read handles prevent write/delete sharing while the complete ownership record is committed.
                var existing = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                handles.Add(existing);
                using var expected = entry.Open();
                if (existing.Length != entry.Length || !SHA256.HashData(existing).AsSpan().SequenceEqual(SHA256.HashData(expected)))
                    throw new InvalidDataException("Portable program file differs from its signed release: " + relative + ". Nothing was adopted.");
            }
            if (!names.Contains(ExecutableName) || names.Count is < 1 or > MaximumEntries)
                throw new InvalidDataException("Invalid portable inventory file plan.");
            var bytes = JsonSerializer.SerializeToUtf8Bytes(names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray());
            if (bytes.Length > 1024 * 1024) throw new InvalidDataException("Program-file manifest limit exceeded.");
            var staged = Path.Combine(appDirectory, ".portable-ownership-" + Guid.NewGuid().ToString("N") + ".tmp");
            RejectOwnedLinks(staged);
            using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporary = staged;
                output.Write(bytes); output.Flush(true);
            }
            RejectOwnedLinks(manifestPath); RejectOwnedLinks(staged);
            File.Move(staged, manifestPath, false);
            temporary = null;
        }
        finally
        {
            foreach (var stream in handles) stream.Dispose();
            if (temporary is not null)
            {
                try { RejectOwnedLinks(temporary); File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private static void Inspect(ZipArchive zip)
    {
        if (zip.Entries.Count is < 1 or > MaximumEntries) throw new InvalidDataException("Invalid update archive entry count.");
        long size = 0; var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/'); size += entry.Length;
            ValidateRelativePath(name.TrimEnd('/'));
            var first = name.Split('/')[0];
            if (name.Length is 0 or > 512 || name.StartsWith('/') || name.Contains(':') || name.Split('/').Any(part => part == "..") || !names.Add(name) ||
                (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 || entry.Length > UpdateManifestVerifier.MaximumPackageBytes || size > MaximumExpandedBytes ||
                first.Equals(BackupFolderName, StringComparison.OrdinalIgnoreCase) || first.Equals(TrashFolderName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe or oversized update archive.");
        }
        if (!names.Contains(ExecutableName)) throw new InvalidDataException("This package does not contain " + ExecutableName + ".");
    }

    // A missing backup is normal; an existing but unreadable backup is never normal.
    public static Journal? ReadJournal(string appDirectory)
    {
        var backup = Path.Combine(Path.GetFullPath(appDirectory), BackupFolderName);
        RejectOwnedLinks(backup);
        if (!Directory.Exists(backup))
        {
            if (File.Exists(backup)) throw new IOException("The rollback location is not a directory.");
            return null;
        }
        var path = Path.Combine(backup, JournalName);
        RejectOwnedLinks(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var maximum = 1024 * 1024;
        if (input.Length is <= 0 or > 1024 * 1024) throw new InvalidDataException("Invalid rollback journal size.");
        var bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        var journal = StrictJson.Read<Journal>(bytes, maximum);
        if (!AppVersion.TryParse(journal.FromVersion, out _) || !AppVersion.TryParse(journal.ToVersion, out _) ||
            journal.Replaced is null || journal.Added is null ||
            (long)journal.Replaced.Count + journal.Added.Count > MaximumEntries ||
            (journal.Added.Count > 0 && (journal.AdditionStagingId is null || journal.AdditionStagingId == Guid.Empty)))
            throw new InvalidDataException("Invalid rollback journal plan.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (journal.Added.Any(r => string.Equals(r, OwnershipManifestName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Ownership metadata cannot be an added package file.");
        foreach (var relative in journal.Replaced.Concat(journal.Added))
        {
            var canonical = ValidateJournalPath(relative, journal.ManifestTracked);
            if (!seen.Add(canonical)) throw new InvalidDataException("Duplicate rollback journal file.");
            Inside(appDirectory, relative, journal.ManifestTracked);
            Inside(backup, relative, journal.ManifestTracked);
            if (journal.AdditionStagingId is { } staging && !string.Equals(relative, OwnershipManifestName, StringComparison.OrdinalIgnoreCase)) Inside(AdditionStaging(backup, staging), relative);
        }
        if (journal.Completed)
        {
            if (journal.Replaced.Count + journal.Added.Count == 0)
                throw new InvalidDataException("Completed rollback journal has no file plan. Keep the backup for review.");
            foreach (var relative in journal.Replaced)
                if (!File.Exists(Inside(backup, relative, journal.ManifestTracked)))
                    throw new InvalidDataException("Completed rollback is missing a required saved file. Keep the backup for review.");
            foreach (var relative in journal.Added)
            {
                var staged = Inside(AdditionStaging(backup, journal.AdditionStagingId!.Value), relative);
                if (File.Exists(staged) || Directory.Exists(staged) || !File.Exists(Inside(appDirectory, relative)))
                    throw new InvalidDataException("Completed rollback contains inconsistent addition state. Keep the backup for review.");
            }
        }
        // A structurally valid journal does not prove an arbitrary file in the backup is owned.
        // Verify the physical backup tree without following reparse points, before retiring it.
        var replaced = new HashSet<string>(journal.Replaced.Select(r => ValidateJournalPath(r, journal.ManifestTracked)), StringComparer.OrdinalIgnoreCase);
        var pendingName = journal.AdditionStagingId is { } pendingId ? ".pending-additions-" + pendingId.ToString("N") : null;
        var queue = new Stack<string>();
        queue.Push(backup);
        int inspected = 0;
        while (queue.TryPop(out var directory))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++inspected > MaximumEntries * 4) throw new InvalidDataException("Rollback folder contains too many entries.");
                RejectOwnedLinks(entry);
                if (Directory.Exists(entry)) { queue.Push(entry); continue; }
                var relative = Path.GetRelativePath(backup, entry);
                if (relative.Equals(JournalName, StringComparison.OrdinalIgnoreCase)) continue;
                if (Regex.IsMatch(relative, @"\Aupdate-journal\.json\.[0-9a-f]{32}\.tmp\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
                if (pendingName is not null && relative.StartsWith(pendingName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    ValidateRelativePath(relative[(pendingName.Length + 1)..]);
                    continue; // Preserve staged data even after a completed rollback entry was removed.
                }
                if (!replaced.Contains(ValidateJournalPath(relative, journal.ManifestTracked)))
                    throw new InvalidDataException("Rollback folder contains an unidentified file. Keep it for review.");
            }
        }
        return journal;
    }

    private static string ValidateJournalPath(string? path, bool manifestTracked) =>
        manifestTracked && string.Equals(path, OwnershipManifestName, StringComparison.OrdinalIgnoreCase)
            ? OwnershipManifestName : ValidateRelativePath(path);

    public static IReadOnlyList<string>? ReadOwnershipManifest(string folder)
    {
        var path = Path.Combine(folder, OwnershipManifestName);
        RejectOwnedLinks(path);
        if (!File.Exists(path)) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is <= 0 or > 1024 * 1024) throw new InvalidDataException("Invalid program-file manifest.");
        var bytes = new byte[(int)input.Length]; input.ReadExactly(bytes);
        var listed = StrictJson.Read<List<string>>(bytes, 1024 * 1024);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (listed.Count is < 1 or > MaximumEntries) throw new InvalidDataException("Invalid program-file manifest count.");
        foreach (var relative in listed)
            if (!names.Add(ValidateRelativePath(relative))) throw new InvalidDataException("Duplicate program-file manifest path.");
        if (!names.Contains(ExecutableName)) throw new InvalidDataException("Program-file manifest does not own the app executable.");
        return names.ToArray();
    }

    // Destructive install operations reject every reparse point, including unfamiliar tags.
    public static void RejectOwnedLinks(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked install paths are not supported.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    public static string ValidateRelativePath(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.Length > 512 || Path.IsPathRooted(relative))
            throw new InvalidDataException("Invalid owned relative path.");
        var parts = relative.Replace('\\', '/').Split('/');
        if (parts.Any(part => part.Length == 0 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ') ||
            part.Any(c => char.IsControl(c) || "<>:\"|?*".Contains(c)) ||
            Regex.IsMatch(part.Split('.')[0], @"\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            throw new InvalidDataException("Invalid owned relative path.");
        if (new[] { BackupFolderName, TrashFolderName, InstallLockName, JournalName, OwnershipManifestName }
            .Contains(parts[0], StringComparer.OrdinalIgnoreCase) || parts[0].StartsWith(".pending-additions-", StringComparison.OrdinalIgnoreCase) ||
            parts[0].StartsWith(".degenhub-rollback-prep-", StringComparison.OrdinalIgnoreCase) ||
            parts[0].StartsWith(".portable-ownership-", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Reserved owned relative path.");
        return string.Join(Path.DirectorySeparatorChar, parts);
    }

    /// <summary>True when an install stopped before finishing and its files should be put back before the app starts.</summary>
    public static bool HasInterruptedInstall(string appDirectory) => ReadJournal(appDirectory) is { Completed: false };

    /// <summary>Checks rollback state and retains leftover files until ownership can be established.</summary>
    public static void CleanTrash(string appDirectory)
    {
        using var held = LockInstall(appDirectory);
        if (ReadJournal(appDirectory) is { Completed: false }) throw new IOException("An unfinished update must be restored before cleanup.");
        // Do not recursively delete unidentified files from an existing trash directory.
        // Previous verified rollback data is retained for manual inspection.
    }

    /// <summary>
    /// Takes the folder's install lock, or returns null while another process (an in-app update, Setup or a restore)
    /// holds it. The lock file is removed when released, and Windows releases it if that process dies.
    /// </summary>
    public sealed class InstallLease : IDisposable
    {
        private readonly FileStream stream;
        private readonly FileStream? legacy;
        internal InstallLease(string folder, FileStream stream, FileStream? legacy) { Folder = folder; this.stream = stream; this.legacy = legacy; }
        internal string Folder { get; }
        internal bool Disposed { get; private set; }
        public void Dispose() { if (!Disposed) { Disposed = true; legacy?.Dispose(); stream.Dispose(); } }
        public void Verify(string folder)
        {
            if (Disposed || !string.Equals(Folder, Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Install transaction does not own this folder.");
        }
    }

    public static InstallLease? TryLockInstall(string appDirectory)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDirectory));
        var parent = Path.GetDirectoryName(full) ?? throw new IOException("Install path has no parent.");
        RejectOwnedLinks(parent);
        var hash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(full.ToUpperInvariant())));
        var path = Path.Combine(parent, ".degenhub-transaction-" + hash + ".lock");
        RejectOwnedLinks(path);
        try
        {
            var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            try
            {
                // Interoperate with the previous updater while the candidate is first installed.
                FileStream? legacy = null;
                if (File.Exists(Path.Combine(full, ExecutableName)))
                {
                    var oldLock = Path.Combine(full, InstallLockName);
                    RejectOwnedLinks(oldLock);
                    legacy = new FileStream(oldLock, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                }
                return new InstallLease(full, stream, legacy);
            }
            catch { stream.Dispose(); throw; }
        }
        // A sharing violation, or a lock file another process is deleting, both mean someone else holds it.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
    public static InstallLease LockInstall(string appDirectory) => TryLockInstall(appDirectory)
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
    public static void Apply(string extractedDirectory, string appDirectory, string fromVersion, string toVersion, InstallLease? transaction = null)
    {
        appDirectory = Path.GetFullPath(appDirectory);
        using var held = transaction is null ? LockInstall(appDirectory) : null;
        (transaction ?? held!).Verify(appDirectory);
        if (ReadJournal(appDirectory) is { Completed: false }) throw new IOException("Restore the unfinished update before installing another version.");
        if (!AppVersion.TryParse(fromVersion, out _) || !AppVersion.TryParse(toVersion, out _))
            throw new InvalidDataException("Invalid update version.");
        RejectOwnedLinks(extractedDirectory);
        // A framework-dependent package over a self-contained install would leave an app that needs a system .NET runtime.
        foreach (var runtimeFile in new[] { "coreclr.dll", "hostfxr.dll" })
            if (File.Exists(Path.Combine(appDirectory, runtimeFile)) && !File.Exists(Path.Combine(extractedDirectory, runtimeFile)))
                throw new InvalidDataException("This update package does not include the .NET runtime that this DegenHub install uses. Nothing was changed.");
        // Verify every package path and any existing collision before changing the prior rollback.
        var files = Directory.EnumerateFiles(extractedDirectory, "*", SearchOption.AllDirectories)
            .Select(file => { RejectOwnedLinks(file); return ValidateRelativePath(Path.GetRelativePath(extractedDirectory, file)); })
            .OrderBy(relative => relative.Equals(ExecutableName, StringComparison.OrdinalIgnoreCase) ? 2 :
                relative.Equals(EntryAssemblyName, StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToList();
        if (files.Count is < 1 or > MaximumEntries || !files.Contains(ExecutableName, StringComparer.OrdinalIgnoreCase) ||
            files.Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Count)
            throw new InvalidDataException("Invalid extracted update file plan.");
        var previousOwnership = ReadOwnershipManifest(appDirectory) ??
            throw new InvalidDataException("Program-file ownership is unknown. Use the official manual package in a new dedicated folder; nothing was changed.");
        var owned = new HashSet<string>(previousOwnership, StringComparer.OrdinalIgnoreCase);
        var existingTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var relative in files)
        {
            var target = Inside(appDirectory, relative);
            if (Directory.Exists(target) || (File.Exists(target) && !owned.Contains(relative)))
                throw new IOException("A package target belongs to unknown files: " + relative + ". Nothing was changed.");
            if (File.Exists(target)) existingTargets.Add(relative);
        }
        byte[] nextManifest;
        {
            owned.UnionWith(files);
            if (owned.Count > MaximumEntries) throw new InvalidDataException("Program-file manifest limit exceeded.");
            nextManifest = JsonSerializer.SerializeToUtf8Bytes(owned.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray());
            if (nextManifest.Length > 1024 * 1024) throw new InvalidDataException("Program-file manifest limit exceeded.");
            files.Add(OwnershipManifestName);
            existingTargets.Add(OwnershipManifestName);
            if (files.Count > MaximumEntries) throw new InvalidDataException("Too many journal files.");
        }
        var backup = Path.Combine(appDirectory, BackupFolderName);
        var trashRoot = Path.Combine(appDirectory, TrashFolderName);
        RejectOwnedLinks(trashRoot);
        // Prepare durable identity before touching the canonical backup. If interrupted here,
        // the existing installation has not been modified, and this unique preparation
        // directory is intentionally not adopted or deleted automatically.
        var prepared = Path.Combine(appDirectory, ".degenhub-rollback-prep-" + Guid.NewGuid().ToString("N"));
        RejectOwnedLinks(prepared);
        if (Directory.Exists(prepared) || File.Exists(prepared)) throw new IOException("Rollback preparation location already exists.");
        Directory.CreateDirectory(prepared);
        var journal = new Journal { FromVersion = fromVersion, ToVersion = toVersion, ManifestTracked = true, AdditionStagingId = Guid.NewGuid() };
        SaveJournalAt(prepared, journal);
        // ReadJournal already validated the previous backup under the same transaction lease.
        if (Directory.Exists(backup)) MoveDirectory(backup, Path.Combine(trashRoot, "old-backup-" + Guid.NewGuid().ToString("N")));
        RejectOwnedLinks(backup);
        Directory.Move(prepared, backup); // Same-volume, no overwrite; the canonical backup is never born without a journal.
        try
        {
            // Stage additions on the target volume under the already durable staging identity.
            var additionStaging = AdditionStaging(backup, journal.AdditionStagingId.Value);
            var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var relative in files)
            {
                var targetExists = File.Exists(Inside(appDirectory, relative, journal.ManifestTracked));
                if (targetExists != existingTargets.Contains(relative))
                    throw new IOException("A program file changed during preparation: " + relative);
                if (targetExists) { journal.Replaced.Add(relative); replaced.Add(relative); }
                else
                {
                    if (relative == OwnershipManifestName) throw new IOException("Ownership manifest changed before apply.");
                    var staged = Inside(additionStaging, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                    File.Copy(Path.Combine(extractedDirectory, relative), staged, false);
                    journal.Added.Add(relative);
                }
            }
            SaveJournal(appDirectory, journal);
            foreach (var relative in files)
            {
                var target = Inside(appDirectory, relative, journal.ManifestTracked);
                if (replaced.Contains(relative))
                {
                    if (!File.Exists(target)) throw new IOException("A program file changed during the update: " + relative);
                    MoveInto(target, Inside(backup, relative, journal.ManifestTracked));
                    if (relative == OwnershipManifestName)
                    {
                        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        output.Write(nextManifest); output.Flush(true);
                    }
                    else File.Copy(Path.Combine(extractedDirectory, relative), target, false);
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
    public static string RestorePrevious(string appDirectory, InstallLease? transaction = null)
    {
        appDirectory = Path.GetFullPath(appDirectory);
        using var held = transaction is null ? LockInstall(appDirectory) : null;
        (transaction ?? held!).Verify(appDirectory);
        var journal = ReadJournal(appDirectory) ?? throw new InvalidOperationException("No previous version is available to restore.");
        Restore(appDirectory, journal);
        return journal.FromVersion;
    }

    private static void Restore(string appDirectory, Journal journal)
    {
        var backup = Path.Combine(appDirectory, BackupFolderName);
        var trash = Path.Combine(appDirectory, TrashFolderName, "rollback-" + Guid.NewGuid().ToString("N"));
        var errors = new List<string>();
        if (journal.Completed)
        {
            journal.Completed = false;
            SaveJournal(appDirectory, journal);
        }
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
                var saved = Inside(backup, relative, journal.ManifestTracked);
                // No backup copy means the original was never moved, so the file in place is still the original.
                if (File.Exists(saved))
                {
                    var current = Inside(appDirectory, relative, journal.ManifestTracked);
                    if (File.Exists(current)) MoveInto(current, Inside(trash, relative, journal.ManifestTracked));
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
    private static void SaveJournal(string appDirectory, Journal journal) =>
        SaveJournalAt(Path.Combine(appDirectory, BackupFolderName), journal);

    private static void SaveJournalAt(string folder, Journal journal)
    {
        RejectOwnedLinks(folder); RejectOwnedLinks(Path.Combine(folder, JournalName));
        var temporary = Path.Combine(folder, JournalName + "." + Guid.NewGuid().ToString("N") + ".tmp");
        using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { JsonSerializer.Serialize(output, journal); output.Flush(true); }
        File.Move(temporary, Path.Combine(folder, JournalName), true);
    }

    private static string Inside(string root, string relative, bool manifestTracked = false)
    {
        var baseDirectory = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(baseDirectory, ValidateJournalPath(relative, manifestTracked)));
        if (!full.StartsWith(baseDirectory, StringComparison.OrdinalIgnoreCase)) throw new IOException("Path escapes the app folder: " + relative);
        RejectOwnedLinks(full);
        return full;
    }
    private static void MoveInto(string source, string destination)
    { RejectOwnedLinks(source); RejectOwnedLinks(destination); Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Move(source, destination, false); }
    private static string AdditionStaging(string backup, Guid id) => Path.Combine(backup, ".pending-additions-" + id.ToString("N"));
    private static void MoveDirectory(string source, string destination)
    {
        if (!Directory.Exists(source)) return;
        RejectOwnedLinks(source); RejectOwnedLinks(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        Directory.Move(source, destination);
    }
    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
