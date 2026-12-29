using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text.Json;
using DegenHub.Core;
using DegenHub.Infrastructure;
using Microsoft.Win32;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DegenHub.Tests")]

namespace DegenHub.Windows;

/// <summary>
/// Per-user installation of DegenHub itself: program files, shortcuts and the Windows "Installed apps" entry.
/// Used by DegenHub-Setup to install and by DegenHub.App's <c>--uninstall</c>. No administrator rights are used.
/// </summary>
public sealed class HubInstallation
{
    public const string ProductName = "DegenHub", Publisher = "Degenerates Inc.", ExecutableName = SelfUpdateInstaller.ExecutableName;
    /// <summary>The Inno Setup registration used by DegenHub 0.2.17 and earlier. Setup moves an install from it to <see cref="UninstallKey"/>.</summary>
    public const string LegacyInnoKeyName = "{AEAF7B1C-4E20-4999-AF36-8982E24C8AA8}_is1";
    public const string ManifestName = SelfUpdateInstaller.OwnershipManifestName;
    public const string RemovalReceiptName = "degenhub-removal-recovery.json";
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
    public const string FamilyFolderName = "Degenerate Apps";
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FamilyFolderName, ProductName);
    // One current-user registration domain across different target folders and Windows sessions.
    public string RegistrationLockPath { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DegenHub", ".registration.lock");
    public sealed class RegistrationLease : IDisposable
    {
        private readonly FileStream stream;
        internal RegistrationLease(string path, FileStream stream) { Path = path; this.stream = stream; }
        internal string Path { get; }
        public void Dispose() => stream.Dispose();
        internal void Verify(string path)
        {
            if (stream.SafeFileHandle.IsClosed || !string.Equals(Path, System.IO.Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Registration transaction does not own this lock.");
        }
    }

    public RegistrationLease LockRegistration()
    {
        var path = Path.GetFullPath(RegistrationLockPath);
        var parent = Path.GetDirectoryName(path)!;
        SelfUpdateInstaller.RejectOwnedLinks(parent);
        Directory.CreateDirectory(parent);
        SelfUpdateInstaller.RejectOwnedLinks(path);
        try { return new RegistrationLease(path, new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new IOException("Another DegenHub registration transaction is active. Nothing was changed.", ex); }
    }

    public string UninstallKey { get; init; } = UninstallRoot + "DegenHub";
    public string LegacyUninstallKey { get; init; } = UninstallRoot + LegacyInnoKeyName;
    public string StartMenuFolder { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    public string DesktopFolder { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public string StartMenuShortcut => Path.Combine(StartMenuFolder, FamilyFolderName, "DegenHub.lnk");
    public string LegacyStartMenuShortcut => Path.Combine(StartMenuFolder, "DegenHub.lnk");
    public string DesktopShortcut => Path.Combine(DesktopFolder, "DegenHub.lnk");

    /// <summary>Folder of an existing install from its Installed apps entry, including one made by the old Inno Setup installer.</summary>
    public string? ExistingFolder()
    {
        foreach (var name in new[] { UninstallKey, LegacyUninstallKey })
        {
            using var key = Registry.CurrentUser.OpenSubKey(name);
            if (key?.GetValue("InstallLocation") is string folder && folder.Length > 0 && File.Exists(Path.Combine(folder, ExecutableName)))
                return Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        }
        return null;
    }
    /// <summary>True when the current install came from the old Inno Setup installer and has not been moved over yet.</summary>
    public bool HasLegacyRegistration()
    {
        using var key = Registry.CurrentUser.OpenSubKey(LegacyUninstallKey);
        return key is not null;
    }

    /// <summary>Refuses drive roots, shared system folders and network paths.</summary>
    public static bool IsSafeTarget(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal) || folder.Length > 240) return false;
        var full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        if (full.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        try { if (new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Network) return false; }
        catch (ArgumentException) { return false; }
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] forbidden = [Path.GetPathRoot(full)!, Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            local, Path.Combine(local, "Programs"), Path.Combine(local, FamilyFolderName), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            // DegenHub's own data folder holds settings and history, never program files.
            Path.Combine(local, "DegenHub")];
        return !forbidden.Any(f => f.Length > 0 && string.Equals(f.TrimEnd(Path.DirectorySeparatorChar), full, StringComparison.OrdinalIgnoreCase));
    }
    /// <summary>True for a folder that does not exist yet, is empty, or already holds DegenHub. Setup never installs into a folder with unrelated files.</summary>
    public static bool IsEmptyOrExistingInstall(string folder) =>
        !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any() || File.Exists(Path.Combine(folder, ExecutableName));

    /// <summary>
    /// Installs the portable package into <paramref name="folder"/>. Over an existing install the files are swapped with a
    /// backup, exactly like an in-app update, so a failure puts the old version back.
    /// </summary>
    public static void InstallFiles(string zipPath, string folder, string workFolder, string version, SelfUpdateInstaller.InstallLease? transaction = null)
    {
        folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        if (!IsSafeTarget(folder)) throw new InvalidOperationException("Choose a dedicated folder for DegenHub, not " + folder + ".");
        var parent = Path.GetDirectoryName(folder)!;
        SelfUpdateInstaller.RejectOwnedLinks(parent);
        Directory.CreateDirectory(parent);
        using var gate = transaction is null ? SelfUpdateInstaller.LockInstall(folder) : null;
        var held = transaction ?? gate!; held.Verify(folder);
        var lockKey = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder.ToUpperInvariant())));
        // Older Setup versions coordinate within the same session using this mutex.
        using var legacySetup = new Mutex(false, @"Local\DegenHub.Setup." + lockKey);
        bool enteredLegacy = false;
        try
        {
            try { enteredLegacy = legacySetup.WaitOne(0); }
            catch (AbandonedMutexException) { enteredLegacy = true; }
            if (!enteredLegacy) throw new IOException("Another Setup is using this folder. Try again when it finishes.");
            if (!IsEmptyOrExistingInstall(folder)) throw new InvalidOperationException("That folder already has other files in it. Choose an empty folder or an existing DegenHub folder.");
            SelfUpdateInstaller.RejectOwnedLinks(folder);
            var info = new FileInfo(zipPath);
            string sha;
            using (var input = info.OpenRead()) sha = Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
            // Stage fresh installs on the destination volume so commit is one non-overwriting rename.
            var exe = Path.Combine(folder, ExecutableName);
            bool existing = File.Exists(exe);
            var scratch = Path.Combine(existing ? workFolder : parent, "DegenHub-stage-" + Guid.NewGuid().ToString("N"));
            var staged = SelfUpdateInstaller.Extract(new VerifiedUpdatePackage(info.FullName, version, info.Length, sha), scratch);
            try
            {
                var files = Directory.EnumerateFiles(staged, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(staged, f)).ToArray();
                if (existing)
                {
                    var from = FileVersionInfo.GetVersionInfo(exe).ProductVersion?.Split('+')[0] ?? "0.0.0";
                    if (ReadProgramFiles(folder) is null)
                        throw new InvalidDataException("Existing installation ownership is unknown. Use the original installer or the official manual package in a new dedicated folder; existing files are preserved.");
                    SelfUpdateInstaller.Apply(staged, folder, from, version, held);
                }
                else
                {
                    RecordProgramFiles(staged, files);
                    SelfUpdateInstaller.RejectOwnedLinks(folder);
                    bool removedEmptyFolder = Directory.Exists(folder);
                    if (removedEmptyFolder) Directory.Delete(folder, recursive: false);
                    try { Directory.Move(staged, folder); }
                    catch (IOException)
                    {
                        // Recreate only the empty placeholder, never displace a path created by somebody else.
                        try { if (removedEmptyFolder && !Directory.Exists(folder) && !File.Exists(folder)) Directory.CreateDirectory(folder); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                        throw;
                    }
                }
            }
            finally { try { if (Directory.Exists(staged)) { SelfUpdateInstaller.RejectOwnedLinks(staged); Directory.Delete(staged, true); } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }
        finally { if (enteredLegacy) legacySetup.ReleaseMutex(); }
    }

    /// <summary>The program files DegenHub put in an install folder, relative to it. Uninstall removes only these.</summary>
    public static IReadOnlyList<string>? ReadProgramFiles(string folder) => SelfUpdateInstaller.ReadOwnershipManifest(folder);
    /// <summary>Adds files to the folder's program-file list. Updates only ever add to it.</summary>
    public static void RecordProgramFiles(string folder, IEnumerable<string> relativeFiles)
    {
        var all = new SortedSet<string>(ReadProgramFiles(folder) ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var file in relativeFiles)
        {
            var relative = SelfUpdateInstaller.ValidateRelativePath(file);
            all.Add(relative);
        }
        SafeFiles.WriteAtomicAsync(Path.Combine(folder, ManifestName), JsonSerializer.SerializeToUtf8Bytes(all.ToList()), "Linked install folders are not supported.", CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Register(string folder, string version, RegistrationLease? registration = null)
    {
        using var heldRegistration = registration is null ? LockRegistration() : null;
        (registration ?? heldRegistration!).Verify(RegistrationLockPath);
        var exe = Path.Combine(folder, ExecutableName);
        RequireRegistrationAvailable(folder);
        long bytes = (ReadProgramFiles(folder) ?? throw new InvalidDataException("Program-file manifest is missing."))
            .Select(r => Path.Combine(folder, r)).Where(File.Exists).Sum(f => new FileInfo(f).Length);
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", ProductName); key.SetValue("DisplayVersion", version); key.SetValue("Publisher", Publisher);
        key.SetValue("InstallLocation", folder); key.SetValue("DisplayIcon", exe + ",0");
        key.SetValue("UninstallString", "\"" + exe + "\" --uninstall"); key.SetValue("QuietUninstallString", "\"" + exe + "\" --uninstall --quiet");
        key.SetValue("URLInfoAbout", "https://github.com/remicks/DegenHub"); key.SetValue("HelpLink", "https://github.com/remicks/DegenHub/issues");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord); key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, bytes / 1024), RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture));
    }
    /// <summary>After an in-app update, keeps the Installed apps entry's version current. Only touches an entry for this folder.</summary>
    public void RefreshVersion(string folder, string version, string? updatedFrom = null)
    {
        using var registration = LockRegistration();
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey, writable: true);
        if (key?.GetValue("InstallLocation") is not string registered ||
            !string.Equals(Path.GetFullPath(registered).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
            !IsSafeTarget(folder)) return;
        if (key.GetValue("DisplayVersion") as string != version) key.SetValue("DisplayVersion", version);
        // Existing in-app update/restore paths never move binaries. Relocate only an existing, owned link.
        if (updatedFrom is not null && SelfUpdateInstaller.ReadJournal(folder) is { Completed: true } completed &&
            string.Equals(completed.FromVersion, updatedFrom, StringComparison.Ordinal) &&
            string.Equals(completed.ToVersion, version, StringComparison.Ordinal) &&
            IsOwnedShortcut(LegacyStartMenuShortcut, folder))
            EnsureFamilyStartMenuShortcut(folder, "Install, update and manage your Degenerates Inc. apps", allowCreate: false);
    }

    /// <summary>
    /// Moves an install made by the old Inno Setup installer over to this installer: removes Inno's uninstaller files
    /// and its registration, so Windows shows one DegenHub entry. Call only after <see cref="Register"/>.
    /// </summary>
    public void RemoveLegacyRegistration(string folder, RegistrationLease? registration = null)
    {
        using var heldRegistration = registration is null ? LockRegistration() : null;
        (registration ?? heldRegistration!).Verify(RegistrationLockPath);
        if (!OwnsRegistration(LegacyUninstallKey, folder)) return;
        // Preserve old uninstaller files whose ownership cannot be proved from our manifest.
        Registry.CurrentUser.DeleteSubKeyTree(LegacyUninstallKey, false);
    }

    public bool HasOwnedStartMenuShortcut(string folder) =>
        IsOwnedShortcut(StartMenuShortcut, folder) || IsOwnedShortcut(LegacyStartMenuShortcut, folder);

    public void CreateShortcuts(string folder, bool startMenu, bool desktop)
    {
        var exe = Path.Combine(folder, ExecutableName);
        const string description = "Install, update and manage your Degenerates Inc. apps";
        if (startMenu) EnsureFamilyStartMenuShortcut(folder, description);
        else
        {
            RemoveShortcut(StartMenuShortcut, folder);
            RemoveShortcut(LegacyStartMenuShortcut, folder);
        }
        if (desktop)
        {
            SelfUpdateInstaller.RejectOwnedLinks(DesktopShortcut);
            if (File.Exists(DesktopShortcut))
            {
                if (!IsOwnedShortcut(DesktopShortcut, folder)) throw new IOException("Desktop shortcut belongs to another app. No shortcut was replaced.");
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DesktopShortcut)!);
                var staged = Path.Combine(Path.GetDirectoryName(DesktopShortcut)!, ".DegenHub-" + Guid.NewGuid().ToString("N") + ".lnk");
                try
                {
                    Shortcut.Create(staged, exe, folder, description);
                    if (!IsOwnedShortcut(staged, folder)) throw new IOException("New desktop shortcut could not be verified.");
                    File.Move(staged, DesktopShortcut, false);
                }
                finally { try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            }
        }
        else RemoveShortcut(DesktopShortcut, folder);
    }

    private void EnsureFamilyStartMenuShortcut(string folder, string description, bool allowCreate = true)
    {
        var exe = Path.Combine(folder, ExecutableName);
        SelfUpdateInstaller.RejectOwnedLinks(StartMenuShortcut);
        if (File.Exists(StartMenuShortcut))
        {
            if (!IsOwnedShortcut(StartMenuShortcut, folder))
                throw new IOException("The Degenerate Apps shortcut already belongs to another install or application. No shortcut was replaced.");
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StartMenuShortcut)!);
            SelfUpdateInstaller.RejectOwnedLinks(StartMenuShortcut);
            // Preserve the verified old link and its arguments. An atomic no-overwrite move keeps it usable on failure.
            if (IsOwnedShortcut(LegacyStartMenuShortcut, folder))
                File.Move(LegacyStartMenuShortcut, StartMenuShortcut);
            else
            {
                if (!allowCreate) return;
                var staged = Path.Combine(Path.GetDirectoryName(StartMenuShortcut)!, ".DegenHub-" + Guid.NewGuid().ToString("N") + ".lnk");
                try
                {
                    Shortcut.Create(staged, exe, folder, description);
                    if (!IsOwnedShortcut(staged, folder)) throw new IOException("Setup could not verify the new DegenHub shortcut.");
                    File.Move(staged, StartMenuShortcut);
                }
                finally { try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            }
        }
        if (!IsOwnedShortcut(StartMenuShortcut, folder)) throw new IOException("Setup could not verify the family Start menu shortcut.");
        RemoveShortcut(LegacyStartMenuShortcut, folder);
    }

    public static bool IsOwnedShortcut(string link, string folder)
    {
        if (!File.Exists(link)) return false;
        try
        {
            SelfUpdateInstaller.RejectOwnedLinks(link);
            return Shortcut.TargetOf(link) is { } target && Path.IsPathFullyQualified(target) &&
                string.Equals(Path.GetFullPath(target), Path.GetFullPath(Path.Combine(folder, ExecutableName)), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or COMException) { return false; }
    }

    private static void RemoveShortcut(string link, string folder)
    {
        if (IsOwnedShortcut(link, folder)) File.Delete(link);
    }

    /// <summary>Where uninstall moves files that are in use: a folder on the same drive, so the move never becomes a copy.</summary>
    public static string TrashFolderFor(string folder)
    {
        var full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        var name = ".DegenHub-uninstall-" + Guid.NewGuid().ToString("N");
        return Path.Combine(Path.GetDirectoryName(full) ?? Path.GetPathRoot(full)!, name);
    }

    /// <summary>
    /// Quarantines only manifest-listed program files from the registered folder, then its owned shortcuts and registration.
    /// Rollback files, unknown files and settings are retained. The quarantine must be a fresh same-volume directory.
    /// </summary>
    public IReadOnlyList<string> Uninstall(string folder, string trash, RegistrationLease? registration = null)
    {
        using var heldRegistration = registration is null ? LockRegistration() : null;
        (registration ?? heldRegistration!).Verify(RegistrationLockPath);
        folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        if (!IsSafeTarget(folder) || !File.Exists(Path.Combine(folder, ExecutableName))) throw new InvalidOperationException("This does not look like a DegenHub install folder: " + folder);
        SelfUpdateInstaller.RejectOwnedLinks(folder);
        using var held = SelfUpdateInstaller.LockInstall(folder);
        if (!OwnsRegistration(UninstallKey, folder))
            throw new InvalidOperationException("This copy does not own the registered DegenHub installation. Nothing was removed.");
        var root = folder + Path.DirectorySeparatorChar;
        var exe = Path.Combine(folder, ExecutableName);
        var listed = ReadProgramFiles(folder) ?? throw new InvalidDataException("Program-file ownership is unknown. Nothing was removed. Reinstall the same version or use the original installer.");
        // Retain rollback/trash data and never infer ownership from an extension.
        if (SelfUpdateInstaller.ReadJournal(folder) is { Completed: false }) throw new IOException("Restore the unfinished update before uninstalling.");
        var manifest = Path.Combine(folder, ManifestName);
        var files = listed.Select(r => Path.GetFullPath(Path.Combine(root, SelfUpdateInstaller.ValidateRelativePath(r))))
            .Append(manifest).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f.Equals(manifest, StringComparison.OrdinalIgnoreCase) ? 2 : f.Equals(exe, StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToList();
        // Validate every target before first mutation; do not walk unknown directories or reparse points.
        foreach (var file in files)
        {
            if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Directory.Exists(file))
                throw new IOException("Invalid uninstall target. Nothing was removed.");
            SelfUpdateInstaller.RejectOwnedLinks(file);
        }
        SelfUpdateInstaller.RejectOwnedLinks(trash);
        if (Directory.Exists(trash) || File.Exists(trash) || Path.GetFullPath(trash).StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetPathRoot(trash), Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Uninstall trash location is not empty and separate.");
        // Capture exact registration values before the final commit; never reconstruct from guesses.
        (string Name, object Value, RegistryValueKind Kind)[] originalRegistration;
        using (var originalKey = Registry.CurrentUser.OpenSubKey(UninstallKey) ?? throw new IOException("Registration disappeared."))
            originalRegistration = originalKey.GetValueNames().Select(n =>
                (n, originalKey.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) ??
                    throw new IOException("Registration cannot be read."), originalKey.GetValueKind(n))).ToArray();
        try
        {
            QuarantineAndCommit(folder, trash, files, () =>
            {
                if (!OwnsRegistration(UninstallKey, folder)) throw new IOException("Registration ownership changed before commit.");
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            });
        }
        catch (Exception original)
        {
            // If deletion partially succeeded, restore only if no competing registration appeared.
            try
            {
                using var existing = Registry.CurrentUser.OpenSubKey(UninstallKey);
                if (existing is null)
                {
                    using var restored = Registry.CurrentUser.CreateSubKey(UninstallKey);
                    foreach (var (name, value, kind) in originalRegistration) restored.SetValue(name, value, kind);
                }
                else if (!OwnsRegistration(UninstallKey, folder))
                    throw new IOException("Another installation now owns the registration; it was preserved.");
            }
            catch (Exception correction) when (correction is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { throw new IOException("Uninstall recovery requires review. Recovery location: " + trash, new AggregateException(original, correction)); }
            throw;
        }
        var warnings = new List<string>();
        // Only prune parents of owned files, not arbitrary empty user folders.
        foreach (var dir in files.Select(Path.GetDirectoryName).Where(d => d is not null && d.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            .Select(d => d!).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(d => d.Length))
        {
            try
            {
                SelfUpdateInstaller.RejectOwnedLinks(dir);
                if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add("An empty program folder could not be removed."); }
        }
        // The legacy lock may still be open in the root. Leave the empty root until a later install.
        foreach (var link in new[] { StartMenuShortcut, LegacyStartMenuShortcut, DesktopShortcut })
        {
            try { RemoveShortcut(link, folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or System.Security.SecurityException)
            { warnings.Add("An owned shortcut could not be removed."); }
        }
        try { if (OwnsRegistration(LegacyUninstallKey, folder)) Registry.CurrentUser.DeleteSubKeyTree(LegacyUninstallKey, false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { warnings.Add("The old installer registration could not be removed."); }
        return warnings;
    }

    // Primary transaction: if the registration commit fails, compensate every completed move.
    // The callback is deliberately narrow; tests inject a downstream commit failure on dummy files.
    internal static void QuarantineAndCommit(string folder, string trash, IReadOnlyList<string> files, Action commit)
    {
        var moved = new List<(string Source, string Destination)>();
        SelfUpdateInstaller.RejectOwnedLinks(trash);
        if (Directory.Exists(trash) || File.Exists(trash)) throw new IOException("Recovery location already exists.");
        Directory.CreateDirectory(trash);
        var receipt = Path.Combine(trash, RemovalReceiptName);
        using (var output = new FileStream(receipt, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(output, new { Schema = 1, OriginalFolder = folder, Files = files.Select(f => Path.GetRelativePath(folder, f)).ToArray() });
            output.Flush(true);
        }
        try
        {
            foreach (var file in files.Where(File.Exists))
            {
                SelfUpdateInstaller.RejectOwnedLinks(file);
                var target = Path.Combine(trash, Path.GetRelativePath(folder, file));
                SelfUpdateInstaller.RejectOwnedLinks(target);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(file, target, false);
                moved.Add((file, target));
            }
            commit();
        }
        catch (Exception original)
        {
            var errors = new List<Exception> { original };
            foreach (var (source, destination) in moved.AsEnumerable().Reverse())
            {
                try
                {
                    SelfUpdateInstaller.RejectOwnedLinks(source);
                    SelfUpdateInstaller.RejectOwnedLinks(destination);
                    if (File.Exists(source) || Directory.Exists(source)) throw new IOException("A destination was occupied during recovery.");
                    File.Move(destination, source, false);
                }
                catch (Exception correction) when (correction is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                { errors.Add(correction); }
            }
            if (errors.Count > 1)
                throw new IOException("Uninstall recovery requires review. Recovery location: " + trash, new AggregateException(errors));
            throw;
        }
    }

    public sealed record RemovalRecoveryCandidate(string Quarantine, int QuarantinedFiles, int Conflicts, int Missing);
    public sealed record RemovalRecoveryReport(string Folder, bool MissingExecutable, bool SearchIncomplete,
        IReadOnlyList<RemovalRecoveryCandidate> Candidates)
    {
        public string Describe()
        {
            var lines = new List<string> {
                "Windows still records DegenHub in " + Folder + ".",
                MissingExecutable ? "Its executable is missing. An interrupted uninstall or missing program files may be responsible." :
                    "Program-file recovery may be incomplete.",
                "Setup has not changed your program files, recovery copies, shortcuts or Installed apps entry."
            };
            if (SearchIncomplete) lines.Add("Some recovery locations could not be reviewed safely.");
            if (Candidates.Count == 0) lines.Add("No associated, structurally valid quarantine receipt with remaining files was found.");
            else foreach (var candidate in Candidates)
                lines.Add("Candidate: " + candidate.Quarantine + "\n" +
                    $"{candidate.QuarantinedFiles} quarantined file(s); {candidate.Conflicts} occupied original path(s); {candidate.Missing} unaccounted path(s).");
            lines.Add("Keep the original folder and every recovery copy. A receipt describes planned moves; it does not authenticate file contents. Review and verify the exact files against the publisher-signed release before any manual restore. Never overwrite an occupied path. Close Setup until recovery is reviewed, then rerun it.");
            return string.Join("\n\n", lines);
        }
    }

    private sealed class RemovalReceipt
    {
        [System.Text.Json.Serialization.JsonRequired] public int Schema { get; set; }
        [System.Text.Json.Serialization.JsonRequired] public string OriginalFolder { get; set; } = "";
        [System.Text.Json.Serialization.JsonRequired] public string[] Files { get; set; } = [];
    }

    /// <summary>
    /// Read-only lookup of the current registration even when its executable was quarantined.
    /// A surviving registration is not authorization to remove it, trust a receipt, or restore files.
    /// </summary>
    public RemovalRecoveryReport? FindRegisteredRemovalRecovery()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            if (key is null) return null; // Completed removals have no current owned registration.
            if (key.GetValue("InstallLocation", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string folder ||
                !IsSafeTarget(folder))
                return new RemovalRecoveryReport("(unreadable registered location)", true, true, []);
            return InspectRemovalRecovery(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        { return new RemovalRecoveryReport("(unreadable registered location)", true, true, []); }
    }

    /// <summary>
    /// Bounded, non-mutating scan of the registered folder's immediate sibling quarantine receipts.
    /// Never follows links, adopts files, enumerates unrelated directory contents, or claims that
    /// receipt contents are cryptographically verified. Distinct/malformed receipts remain untouched.
    /// </summary>
    internal static RemovalRecoveryReport? InspectRemovalRecovery(string folder)
    {
        const int maximumReceipts = 128, maximumFiles = 4001, maximumTotalFiles = 16000, maximumMetadata = 1024 * 1024;
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!IsSafeTarget(folder)) return new RemovalRecoveryReport(folder, true, true, []);
        var matches = new List<RemovalRecoveryCandidate>();
        var missingOwnedFiles = new List<string>();
        bool missingExecutable = !File.Exists(Path.Combine(folder, ExecutableName)), incomplete = false;
        try
        {
            SelfUpdateInstaller.RejectOwnedLinks(folder);
            // Successful uninstall intentionally retains its old quarantine. If the current registered
            // copy's ownership manifest and every listed file are present, an old receipt for the same
            // location is historical (or was fully compensated), not evidence of missing program files.
            // A real partial move removes at least one manifest-owned file or the manifest itself.
            try
            {
                if (!missingExecutable && ReadProgramFiles(folder) is { } current)
                {
                    foreach (var relative in current)
                    {
                        var file = Path.Combine(folder, relative);
                        SelfUpdateInstaller.RejectOwnedLinks(file);
                        if (!File.Exists(file)) missingOwnedFiles.Add(relative);
                    }
                    if (missingOwnedFiles.Count == 0) return null;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException)
            { incomplete = true; /* Keep looking for safe, associated receipts. */ }
            var parent = Path.GetDirectoryName(folder)!;
            SelfUpdateInstaller.RejectOwnedLinks(parent);
            if (!Directory.Exists(parent)) return missingExecutable ? new RemovalRecoveryReport(folder, true, false, []) : null;
            int scanned = 0, inspectedFiles = 0;
            // A malformed receipt cannot authenticate its origin. Corroborate an unresolved
            // receipt only with a specific missing file from this registered copy's validated
            // ownership manifest at the same ordinary relative path in the exact-shaped sibling.
            // Check presence only; do not open or enumerate the sibling's other files, expose
            // the sibling as a recovery candidate, or authorize a restoration.
            bool CorroboratesMissingOwnedFile(string candidate)
            {
                foreach (var relative in missingOwnedFiles)
                {
                    if (++inspectedFiles > maximumTotalFiles) { incomplete = true; return false; }
                    try
                    {
                        var saved = Path.Combine(candidate, relative);
                        SelfUpdateInstaller.RejectOwnedLinks(saved);
                        if (File.Exists(saved)) return true;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Security.SecurityException)
                    { /* A linked or unreviewable path is not corroboration. */ }
                }
                return false;
            }
            foreach (var candidate in Directory.EnumerateFileSystemEntries(parent, ".DegenHub-uninstall-*", SearchOption.TopDirectoryOnly))
            {
                if (++scanned > maximumReceipts || inspectedFiles >= maximumTotalFiles) { incomplete = true; break; }
                if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(candidate), @"\A\.DegenHub-uninstall-[a-f0-9]{32}\z",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)) continue;
                bool unresolvedReceipt = false;
                try
                {
                    SelfUpdateInstaller.RejectOwnedLinks(candidate);
                    if (!Directory.Exists(candidate)) continue;
                    var receiptPath = Path.Combine(candidate, RemovalReceiptName);
                    unresolvedReceipt = true;
                    FileAttributes receiptAttributes;
                    try { receiptAttributes = File.GetAttributes(receiptPath); }
                    catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { continue; }
                    if ((receiptAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                    SelfUpdateInstaller.RejectOwnedLinks(receiptPath);
                    RemovalReceipt receipt;
                    using (var input = new FileStream(receiptPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        if (input.Length is <= 0 or > maximumMetadata)
                        {
                            if (CorroboratesMissingOwnedFile(candidate)) incomplete = true;
                            continue;
                        }
                        var bytes = new byte[(int)input.Length]; input.ReadExactly(bytes);
                        receipt = StrictJson.Read<RemovalReceipt>(bytes, maximumMetadata);
                    }
                    if (!Path.IsPathFullyQualified(receipt.OriginalFolder))
                    {
                        if (CorroboratesMissingOwnedFile(candidate)) incomplete = true;
                        continue;
                    }
                    if (!string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(receipt.OriginalFolder)), folder, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (receipt.Schema != 1)
                    {
                        // Exact registered-folder identity is already established. An
                        // unsupported plan is not interpretable even without file witnesses.
                        incomplete = true;
                        continue;
                    }
                    unresolvedReceipt = false;
                    // Once the receipt is associated with the registration, any unsafe plan is a
                    // reason to stop, not an invitation to guess which files belong to the install.
                    try
                    {
                        if (receipt.Files is null || receipt.Files.Length is < 2 or > maximumFiles)
                            throw new InvalidDataException("Invalid recovery file count.");
                        inspectedFiles += receipt.Files.Length;
                        if (inspectedFiles > maximumTotalFiles) { incomplete = true; break; }
                        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        int quarantined = 0, conflicts = 0, missing = 0;
                        foreach (var file in receipt.Files)
                        {
                            var relative = string.Equals(file, ManifestName, StringComparison.OrdinalIgnoreCase)
                                ? ManifestName : SelfUpdateInstaller.ValidateRelativePath(file);
                            if (relative.Equals(RemovalReceiptName, StringComparison.OrdinalIgnoreCase) || !names.Add(relative))
                                throw new InvalidDataException("Invalid or duplicate recovery path.");
                            var original = Path.Combine(folder, relative);
                            var saved = Path.Combine(candidate, relative);
                            SelfUpdateInstaller.RejectOwnedLinks(original); SelfUpdateInstaller.RejectOwnedLinks(saved);
                            bool inOriginal = File.Exists(original), inQuarantine = File.Exists(saved);
                            if (Directory.Exists(saved)) throw new InvalidDataException("Unexpected directory in quarantine.");
                            if (inQuarantine) { quarantined++; if (inOriginal || Directory.Exists(original)) conflicts++; }
                            else if (!inOriginal) missing++;
                        }
                        if (!names.Contains(ExecutableName) || !names.Contains(ManifestName)) throw new InvalidDataException("Missing recovery identities.");
                        if (quarantined > 0) matches.Add(new(candidate, quarantined, conflicts, missing));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Security.SecurityException)
                    { incomplete = true; }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Security.SecurityException)
                {
                    // An unassociated sibling is not evidence of ownership. Require both
                    // the unresolved exact receipt and a matching missing program file.
                    if (unresolvedReceipt && CorroboratesMissingOwnedFile(candidate)) incomplete = true;
                    continue;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Security.SecurityException)
        { incomplete = true; }
        return missingExecutable || incomplete || matches.Count > 0 ? new RemovalRecoveryReport(folder, missingExecutable, incomplete, matches) : null;
    }

    public void RequireRegistrationAvailable(string folder)
    {
        using var existing = Registry.CurrentUser.OpenSubKey(UninstallKey);
        if (existing is not null && !OwnsRegistration(UninstallKey, folder))
            throw new IOException("Another DegenHub installation owns the registration.");
    }

    private static bool OwnsRegistration(string keyName, string folder)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyName);
        return key?.GetValue("InstallLocation") is string registered && Path.IsPathFullyQualified(registered) &&
            string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(registered)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), StringComparison.OrdinalIgnoreCase);
    }

}

/// <summary>.lnk files through the Windows shell link COM object.</summary>
public static class Shortcut
{
    public static void Create(string path, string target, string workingFolder, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var link = (IShellLinkW)new ShellLink();
        try
        {
            link.SetPath(target); link.SetWorkingDirectory(workingFolder); link.SetDescription(description); link.SetIconLocation(target, 0);
            ((IPersistFile)link).Save(path, true);
        }
        finally { Marshal.FinalReleaseComObject(link); }
    }
    public static string? TargetOf(string path)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(path, 0);
            var buffer = new char[1024]; link.GetPath(buffer, buffer.Length, IntPtr.Zero, 0);
            var text = new string(buffer).TrimEnd('\0'); return text.Length > 0 ? text : null;
        }
        catch (COMException) { return null; }
        finally { Marshal.FinalReleaseComObject(link); }
    }
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink { }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] file, int max, IntPtr data, int flags);
        void GetIDList(out IntPtr list); void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] name, int max); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] dir, int max); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] args, int max); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key); void SetHotkey(short key); void GetShowCmd(out int cmd); void SetShowCmd(int cmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] path, int max, out int index); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved); void Resolve(IntPtr hwnd, int flags); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
