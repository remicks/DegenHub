using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using DegenHub.Core;
using DegenHub.Infrastructure;
using Microsoft.Win32.SafeHandles;

namespace DegenHub.Windows;

/// <summary>Only machine-installed program trees that match their publisher's signed release can treat an explicit Launch click as consent.</summary>
public static class ManagedLaunchProof
{
    public const string ManifestName = "RMPCS.files.txt";
    // RMPCS 2.0.0 is the first release whose machine install layout was reviewed for one-click Launch. Older versions keep the prompt.
    private static readonly AppVersion FirstReviewed = AppVersion.TryParse("2.0.0", out var first) ? first! : throw new InvalidDataException("Invalid built-in version.");
    /// <summary>The release archive whose RMPCS.files.txt is the reference. The MSI installs the same published app files.</summary>
    public static string ArchiveName(AppVersion version) => "RMPCS-v" + version + "-win-x64-portable.zip";

    /// <summary>
    /// Returns held handles when the installed RMPCS matches its publisher's release, or null so the caller asks as usual.
    /// <paramref name="publishedListDigest"/> gives the SHA-256 of RMPCS.files.txt as published in the installed version's
    /// release archive, which must match the checksum list signed with RMPCS's pinned key. No installed receipt, saved
    /// digest or local file decides it. Any failure, including no network, means the usual confirmation.
    /// </summary>
    public static async Task<IDisposable?> TryAcquireAsync(ManagementPlan plan, Func<AppVersion, CancellationToken, Task<string>> publishedListDigest, CancellationToken token)
    {
        if (plan is not { Action: AppAction.Launch, App.Id: "rmpcs", Installation: { Scope: "Machine / MSI", ExecutablePresent: true } app } ||
            !Guid.TryParseExact(app.ProductCode, "B", out _) ||
            !PackagePolicy.TryInstalledVersion(app.Version, out var version) || version is null || version.Prerelease.Length > 0 ||
            version.CompareTo(FirstReviewed) < 0) return null;

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!Path.IsPathFullyQualified(programFiles)) return null;
        string vendor = Path.Combine(programFiles, WindowsInventory.RmpcsVendorFolder), folder = Path.Combine(vendor, WindowsInventory.RmpcsFolderName);
        if (!string.Equals(app.Path, Path.Combine(folder, "RMPCS.exe"), StringComparison.OrdinalIgnoreCase)) return null;
        var held = new Handles();
        try
        {
            UpdateCheckpointStore.SafePath(folder);
            foreach (var directory in new[] { programFiles, vendor, folder })
            {
                held.Add(LockDirectory(directory));
                // Test each right individually; one denied right does not imply the others are denied.
                foreach (uint right in new uint[] { 0x2, 0x4, 0x40, 0x10000, 0x40000, 0x80000 })
                {
                    using var probe = OpenDirectory(directory, right);
                    if (!probe.IsInvalid || Marshal.GetLastPInvokeError() != 5)
                        throw new InvalidDataException("The installed folder is writable or its access could not be verified.");
                }
            }
            // Only a protected install gets this far, so the signed release is fetched only when it can make a difference.
            var trusted = await publishedListDigest(version, token).ConfigureAwait(false);
            UpdateCheckpointStore.SafePath(folder);
            held.Add(await VerifyInventoryAsync(folder, trusted, token, requireProtectedFiles: true).ConfigureAwait(false));
            return held;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { held.Dispose(); return null; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException or
            NotSupportedException or System.Security.SecurityException or System.Net.Http.HttpRequestException or System.Security.Cryptography.CryptographicException)
        { held.Dispose(); return null; }
        catch { held.Dispose(); throw; }
    }

    /// <summary>Verify a flat inventory against a trusted manifest hash. Production takes it from the signed release.</summary>
    public static async Task<IDisposable> VerifyInventoryAsync(string directory, string trustedDigest, CancellationToken token, bool requireProtectedFiles = false)
    {
        UpdateCheckpointStore.SafePath(directory);
        var held = new Handles();
        try
        {
            var listPath = Path.Combine(directory, ManifestName);
            UpdateCheckpointStore.SafePath(listPath);
            if (requireProtectedFiles) RequireReadOnly(listPath);
            var list = new FileStream(listPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            held.Add(list);
            var raw = await SafeFiles.ReadBoundedAsync(list, 65_536, "Installed file list is too large.", token).ConfigureAwait(false);
            if (!Convert.ToHexString(SHA256.HashData(raw)).Equals(trustedDigest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Installed file list does not match the publisher's reviewed release.");
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in new UTF8Encoding(false, true).GetString(raw).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var row = line.TrimEnd('\r');
                if (row.Length is < 67 or > 220 || row[64..66] != "  " || !row.AsSpan(0, 64).ToArray().All(char.IsAsciiHexDigit))
                    throw new InvalidDataException("Malformed installed file inventory.");
                string name = row[66..];
                if (name is "." or ".." || !char.IsAsciiLetterOrDigit(name[0]) || name.EndsWith('.') || name.EndsWith(' ') ||
                    !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ' ') ||
                    !names.TryAdd(name, row[..64]) || names.Count > 350)
                    throw new InvalidDataException("Unsafe or repeated file inventory entry.");
            }
            if (!names.ContainsKey("RMPCS.exe")) throw new InvalidDataException("Missing RMPCS launch entry.");

            long total = 0;
            foreach (var (name, sha) in names)
            {
                token.ThrowIfCancellationRequested();
                var path = Path.Combine(directory, name);
                UpdateCheckpointStore.SafePath(path);
                if (requireProtectedFiles) RequireReadOnly(path);
                var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65_536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                held.Add(input);
                if (input.Length > (512L << 20) - total) throw new InvalidDataException("Installed file inventory exceeds its size limit.");
                total += input.Length;
                if (!Convert.ToHexString(await SHA256.HashDataAsync(input, token).ConfigureAwait(false)).Equals(sha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("An installed runtime file differs from the publisher build.");
            }

            // The MSI adds TaskCleanup.ps1 as an uninstall custom-action resource, not an application load input.
            // No additional assemblies, redirects (.local), plugins, subfolders, or unmanaged runtime files are accepted.
            foreach (var path in Directory.EnumerateFileSystemEntries(directory).Take(names.Count + 3))
            {
                var name = Path.GetFileName(path);
                UpdateCheckpointStore.SafePath(path);
                if (Directory.Exists(path) || !(names.ContainsKey(name) || name.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("TaskCleanup.ps1", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("The program folder contains files outside the publisher build.");
            }
            return held;
        }
        catch { held.Dispose(); throw; }
    }

    private sealed class Handles : IDisposable
    {
        private readonly List<IDisposable> items = [];
        public void Add(IDisposable handle) => items.Add(handle);
        public void Dispose() { foreach (var item in items.AsEnumerable().Reverse()) item.Dispose(); }
    }

    private static void RequireReadOnly(string path)
    {
        foreach (uint right in new uint[] { 0x2, 0x4, 0x100, 0x10000, 0x40000, 0x80000 })
        {
            using var probe = CreateFileW(path, right, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
            if (!probe.IsInvalid || Marshal.GetLastPInvokeError() != 5)
                throw new InvalidDataException("An installed file is writable or its access could not be verified.");
        }
    }
    private static SafeFileHandle LockDirectory(string path)
    {
        var handle = OpenDirectory(path, 0x80); // FILE_READ_ATTRIBUTES
        if (!handle.IsInvalid) return handle;
        var error = Marshal.GetLastPInvokeError(); handle.Dispose();
        throw new System.ComponentModel.Win32Exception(error);
    }

    private static SafeFileHandle OpenDirectory(string path, uint access) => CreateFileW(path, access,
        3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero); // Share read/write, no delete; OPEN_EXISTING; backup semantics + open reparse point.

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
        uint creation, uint flags, IntPtr template);
}
