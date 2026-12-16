using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text.Json;
using DegenHub.Core;
using DegenHub.Infrastructure;
using Microsoft.Win32;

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
    public const string ManifestName = ".degenhub-files.json";
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
    public const string FamilyFolderName = "Degenerate Apps";
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FamilyFolderName, ProductName);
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
    public static void InstallFiles(string zipPath, string folder, string workFolder, string version)
    {
        folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        if (!IsSafeTarget(folder)) throw new InvalidOperationException("Choose a dedicated folder for DegenHub, not " + folder + ".");
        var parent = Path.GetDirectoryName(folder)!;
        UpdateCheckpointStore.SafePath(parent);
        Directory.CreateDirectory(parent);
        var lockKey = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder.ToUpperInvariant())));
        // Per session: installs are per user, and a Global name could be taken first by any other session to block Setup.
        using var gate = new Mutex(false, @"Local\DegenHub.Setup." + lockKey);
        bool entered = false;
        try
        {
            try { entered = gate.WaitOne(0); }
            catch (AbandonedMutexException) { entered = true; }
            if (!entered) throw new IOException("Another Setup is using this folder. Try again when it finishes.");
            if (!IsEmptyOrExistingInstall(folder)) throw new InvalidOperationException("That folder already has other files in it. Choose an empty folder or an existing DegenHub folder.");
            UpdateCheckpointStore.SafePath(folder);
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
                    SelfUpdateInstaller.Apply(staged, folder, from, version);
                    SelfUpdateInstaller.CleanTrash(folder);
                    RecordProgramFiles(folder, files);
                }
                else
                {
                    RecordProgramFiles(staged, files);
                    UpdateCheckpointStore.SafePath(folder);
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
            finally { try { if (Directory.Exists(staged)) { UpdateCheckpointStore.SafePath(staged); Directory.Delete(staged, true); } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }
        finally { if (entered) gate.ReleaseMutex(); }
    }

    /// <summary>The program files DegenHub put in an install folder, relative to it. Uninstall removes only these.</summary>
    public static IReadOnlyList<string>? ReadProgramFiles(string folder)
    {
        try
        {
            var path = Path.Combine(folder, ManifestName);
            if (!File.Exists(path) || new FileInfo(path).Length > 1024 * 1024) return null;
            return JsonSerializer.Deserialize<List<string>>(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
    /// <summary>Adds files to the folder's program-file list. Updates only ever add to it.</summary>
    public static void RecordProgramFiles(string folder, IEnumerable<string> relativeFiles)
    {
        var all = new SortedSet<string>(ReadProgramFiles(folder) ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var file in relativeFiles)
        {
            var relative = file.Replace('/', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(relative) || relative.Split(Path.DirectorySeparatorChar).Any(p => p is "" or "." or "..")) continue;
            all.Add(relative);
        }
        SafeFiles.WriteAtomicAsync(Path.Combine(folder, ManifestName), JsonSerializer.SerializeToUtf8Bytes(all.ToList()), "Linked install folders are not supported.", CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Register(string folder, string version)
    {
        var exe = Path.Combine(folder, ExecutableName);
        long bytes = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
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
    public void RemoveLegacyRegistration(string folder)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(LegacyUninstallKey))
            if (key?.GetValue("InstallLocation") is string legacy && !string.Equals(Path.GetFullPath(legacy).TrimEnd(Path.DirectorySeparatorChar), folder, StringComparison.OrdinalIgnoreCase))
                return; // A separate old install elsewhere: leave it for the user to remove from Installed apps.
        foreach (var file in InnoUninstallerFiles(folder))
            try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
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
        if (desktop) Shortcut.Create(DesktopShortcut, exe, folder, description); else RemoveShortcut(DesktopShortcut, folder);
    }

    private void EnsureFamilyStartMenuShortcut(string folder, string description, bool allowCreate = true)
    {
        var exe = Path.Combine(folder, ExecutableName);
        UpdateCheckpointStore.SafePath(StartMenuShortcut);
        if (File.Exists(StartMenuShortcut))
        {
            if (!IsOwnedShortcut(StartMenuShortcut, folder))
                throw new IOException("The Degenerate Apps shortcut already belongs to another install or application. No shortcut was replaced.");
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StartMenuShortcut)!);
            UpdateCheckpointStore.SafePath(StartMenuShortcut);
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

    private static bool IsOwnedShortcut(string link, string folder)
    {
        if (!File.Exists(link)) return false;
        try
        {
            UpdateCheckpointStore.SafePath(link);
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
        var temp = Path.GetTempPath();
        var name = "DegenHub-uninstall-" + Guid.NewGuid().ToString("N");
        if (string.Equals(Path.GetPathRoot(temp), Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase)) return Path.Combine(temp, name);
        return Path.Combine(Path.GetDirectoryName(full) ?? Path.GetPathRoot(full)!, "." + name);
    }

    /// <summary>
    /// Removes DegenHub's program files from <paramref name="folder"/>, then its shortcuts and Installed apps entry.
    /// Only files DegenHub put there are removed (its program-file list plus update backups); anything else is kept, and
    /// settings and history in %LOCALAPPDATA%\DegenHub are never touched. Files in use, including the running EXE, are
    /// moved into <paramref name="trash"/>, which must be on the same drive.
    /// </summary>
    public void Uninstall(string folder, string trash)
    {
        folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        if (!IsSafeTarget(folder) || !File.Exists(Path.Combine(folder, ExecutableName))) throw new InvalidOperationException("This does not look like a DegenHub install folder: " + folder);
        UpdateCheckpointStore.SafePath(folder);
        var root = folder + Path.DirectorySeparatorChar;
        var exe = Path.Combine(folder, ExecutableName);
        var listed = ReadProgramFiles(folder);
        // Installs made by the old Inno installer have no list: remove the files of a DegenHub publish, never unknown extras.
        IEnumerable<string> ours = (listed ?? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Where(IsPublishFile))
            .Select(r => Path.GetFullPath(Path.Combine(root, r))).Where(f => f.StartsWith(root, StringComparison.OrdinalIgnoreCase));
        var files = ours.Append(exe).Append(Path.Combine(folder, ManifestName))
            .Concat(new[] { SelfUpdateInstaller.BackupFolderName, SelfUpdateInstaller.TrashFolderName }.Select(d => Path.Combine(folder, d)).Where(Directory.Exists)
                .SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)))
            .Concat(InnoUninstallerFiles(folder))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f.Equals(exe, StringComparison.OrdinalIgnoreCase)).ToList();
        // Files first: if this fails, the Installed apps entry stays so the user can try again.
        foreach (var file in files.Where(File.Exists))
        {
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var target = Path.Combine(trash, Path.GetRelativePath(folder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(file, target, true);
            }
        }
        foreach (var dir in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch (IOException) { }
        try { if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); } catch (IOException) { }
        foreach (var link in new[] { StartMenuShortcut, LegacyStartMenuShortcut, DesktopShortcut }) RemoveShortcut(link, folder);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        using (var legacy = Registry.CurrentUser.OpenSubKey(LegacyUninstallKey))
            if (legacy?.GetValue("InstallLocation") is string old && string.Equals(Path.GetFullPath(old).TrimEnd(Path.DirectorySeparatorChar), folder, StringComparison.OrdinalIgnoreCase))
            { legacy.Dispose(); Registry.CurrentUser.DeleteSubKeyTree(LegacyUninstallKey, false); }
    }
    /// <summary>The previous Inno installer's own files (unins000.exe/.dat/.msg), never other files that start with "unins".</summary>
    private static IEnumerable<string> InnoUninstallerFiles(string folder) =>
        Directory.EnumerateFiles(folder, "unins*.*", SearchOption.TopDirectoryOnly).Where(f => InnoUninstallerName.IsMatch(Path.GetFileName(f)));
    private static readonly System.Text.RegularExpressions.Regex InnoUninstallerName =
        new(@"\Aunins[0-9]{3}\.(exe|dat|msg)\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly string[] PublishedDocuments = ["README.md", "SECURITY.md", "THIRD-PARTY-NOTICES.md", "RELEASE-NOTES.md", "LICENSE", "CODE-SIGNING-POLICY.md"];
    /// <summary>Files a DegenHub publish contains, for old installs that have no program-file list.</summary>
    private static bool IsPublishFile(string relative)
    {
        var first = relative.Split(Path.DirectorySeparatorChar)[0];
        if (first.Equals("licenses", StringComparison.OrdinalIgnoreCase)) return true;
        if (relative.Contains(Path.DirectorySeparatorChar)) return false;
        return Path.GetExtension(relative).ToLowerInvariant() is ".dll" or ".exe" or ".json" or ".pdb" || PublishedDocuments.Contains(relative, StringComparer.OrdinalIgnoreCase);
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
