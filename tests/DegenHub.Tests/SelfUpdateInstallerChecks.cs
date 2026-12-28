using System.IO.Compression;
using System.Security.Cryptography;
using DegenHub.Core;
using DegenHub.Infrastructure;

namespace DegenHub.Tests;
/// <summary>Exercises the file swap in a temporary folder. No real DegenHub install or process is touched.</summary>
internal static class SelfUpdateInstallerChecks
{
    public static Task RunAsync(Action<bool, string> check)
    {
        var temp = Path.Combine(Path.GetTempPath(), "DegenHub-InstallerTests-" + Guid.NewGuid().ToString("N"));
        var app = Path.Combine(temp, "app"); Directory.CreateDirectory(Path.Combine(app, "runtimes"));
        try
        {
            File.WriteAllText(Path.Combine(app, "DegenHub.App.exe"), "old exe");
            File.WriteAllText(Path.Combine(app, "DegenHub.Core.dll"), "old core");
            File.WriteAllText(Path.Combine(app, "runtimes", "keep.dll"), "not in package");
            File.WriteAllText(Path.Combine(app, SelfUpdateInstaller.OwnershipManifestName), """["DegenHub.App.exe","DegenHub.Core.dll"]""");
            SelfUpdateInstaller.EnsureInstallable(app);
            check(true, "A writable local app folder is installable");
            Reject<InvalidOperationException>(() => SelfUpdateInstaller.EnsureInstallable(@"\\server\share\DegenHub"), check, "Network app folders are refused");
            var dev = Path.Combine(temp, "src", "bin", "Release", "net10.0"); Directory.CreateDirectory(dev); File.WriteAllText(Path.Combine(dev, "DegenHub.App.exe"), "dev");
            Reject<InvalidOperationException>(() => SelfUpdateInstaller.EnsureInstallable(dev), check, "Development build output is refused");

            var good = Zip(temp, "good.zip", ("DegenHub.App.exe", "new exe"), ("DegenHub.Core.dll", "new core"), ("Added.dll", "added"));
            Reject<InvalidDataException>(() => SelfUpdateInstaller.Extract(good with { Sha256 = new string('0', 64) }, Path.Combine(temp, "x0")), check, "A package that no longer matches its signed hash is not extracted");
            Reject<InvalidDataException>(() => SelfUpdateInstaller.Extract(Zip(temp, "traversal.zip", ("DegenHub.App.exe", "x"), ("../evil.dll", "x")), Path.Combine(temp, "x1")), check, "Path traversal entries are refused");
            Reject<InvalidDataException>(() => SelfUpdateInstaller.Extract(Zip(temp, "noexe.zip", ("Other.dll", "x")), Path.Combine(temp, "x2")), check, "Packages without DegenHub.App.exe are refused");
            Reject<InvalidDataException>(() => SelfUpdateInstaller.Extract(Zip(temp, "reserved.zip", ("DegenHub.App.exe", "x"), ("_previous-version/a.dll", "x")), Path.Combine(temp, "x3")), check, "Packages cannot write into the rollback folder");
            check(!Directory.Exists(Path.Combine(temp, "x0")), "Rejected packages leave no extracted files");

            var extracted = SelfUpdateInstaller.Extract(good, Path.Combine(temp, "extracted"));
            SelfUpdateInstaller.Apply(extracted, app, "0.1.0", "0.2.0");
            check(File.ReadAllText(Path.Combine(app, "DegenHub.App.exe")) == "new exe" && File.ReadAllText(Path.Combine(app, "DegenHub.Core.dll")) == "new core" &&
                File.ReadAllText(Path.Combine(app, "Added.dll")) == "added", "Apply installs every packaged file");
            check(File.ReadAllText(Path.Combine(app, "runtimes", "keep.dll")) == "not in package", "Files outside the package are left alone");
            var journal = SelfUpdateInstaller.ReadJournal(app);
            check(journal is { FromVersion: "0.1.0", ToVersion: "0.2.0", Completed: true } && journal.Replaced.Count == 3 && journal.ManifestTracked && journal.Added.Count == 1 &&
                !SelfUpdateInstaller.HasInterruptedInstall(app), "The rollback journal records replaced and added files and marks completion");
            Reject<IOException>(() => SelfUpdateInstaller.Extract(good, extracted), check, "Extraction never reuses or deletes an existing folder");
            check(SelfUpdateInstaller.RestorePrevious(app) == "0.1.0" && File.ReadAllText(Path.Combine(app, "DegenHub.App.exe")) == "old exe" &&
                !File.Exists(Path.Combine(app, "Added.dll")) && SelfUpdateInstaller.ReadJournal(app) is null, "Restore puts the previous version back and removes added files");
            // Simulate a crash after the journal recorded a replacement but before the original moved.
            Directory.CreateDirectory(Path.Combine(app, SelfUpdateInstaller.BackupFolderName));
            File.WriteAllText(Path.Combine(app, SelfUpdateInstaller.BackupFolderName, "update-journal.json"),
                """{"FromVersion":"0.1.0","ToVersion":"0.2.0","Completed":false,"Replaced":["DegenHub.App.exe"],"Added":[]}""");
            check(SelfUpdateInstaller.HasInterruptedInstall(app), "An unfinished install is detected at startup");
            using (var held = SelfUpdateInstaller.TryLockInstall(app))
            {
                // A second launch while an update or Setup is still applying files must not roll it back underneath it.
                check(held is not null && SelfUpdateInstaller.TryLockInstall(app) is null, "Only one process at a time holds the install lock");
                check(SelfUpdateInstaller.RecoverInterruptedInstall(app) is null && SelfUpdateInstaller.HasInterruptedInstall(app),
                    "Startup recovery leaves an install that another process is still running alone");
                Reject<IOException>(() => SelfUpdateInstaller.RestorePrevious(app), check, "A restore cannot start while another install holds the lock");
                Reject<IOException>(() => SelfUpdateInstaller.Apply(extracted, app, "0.1.0", "0.2.0"), check, "An update cannot start while another install holds the lock");
            }
            check(SelfUpdateInstaller.RecoverInterruptedInstall(app) == "0.1.0" && !File.Exists(Path.Combine(app, SelfUpdateInstaller.InstallLockName)),
                "Startup recovery rolls back an abandoned install once no process holds the lock");
            check(File.ReadAllText(Path.Combine(app, "DegenHub.App.exe")) == "old exe" && SelfUpdateInstaller.ReadJournal(app) is null,
                "Recovery keeps an original that was never moved with complete journal lists");
            // Simulate a crash after one new file was moved into place, but before a later addition could be moved.
            // A separate writer supplied the later destination after the update planned to add it.
            var backup = Path.Combine(app, SelfUpdateInstaller.BackupFolderName);
            var pending = Path.Combine(backup, ".pending-additions-12345678123412341234123456789abc");
            Directory.CreateDirectory(pending);
            File.WriteAllText(Path.Combine(pending, "Later.dll"), "still staged");
            File.WriteAllText(Path.Combine(app, "Later.dll"), "not installed by DegenHub");
            File.WriteAllText(Path.Combine(app, "Applied.dll"), "installed by DegenHub");
            File.WriteAllText(Path.Combine(backup, "update-journal.json"),
                """{"FromVersion":"0.1.0","ToVersion":"0.2.0","Completed":false,"Replaced":[],"Added":["Applied.dll","Later.dll"],"AdditionStagingId":"12345678-1234-1234-1234-123456789abc"}""");
            check(SelfUpdateInstaller.RecoverInterruptedInstall(app) == "0.1.0" &&
                !File.Exists(Path.Combine(app, "Applied.dll")) &&
                File.ReadAllText(Path.Combine(app, "Later.dll")) == "not installed by DegenHub",
                "Recovery removes published additions but leaves files at destinations of additions still staged");
            File.WriteAllText(Path.Combine(app, "coreclr.dll"), "bundled runtime");
            Reject<InvalidDataException>(() => SelfUpdateInstaller.Apply(extracted, app, "0.1.0", "0.2.0"), check, "A framework-dependent package cannot replace a self-contained install");
            check(File.ReadAllText(Path.Combine(app, "DegenHub.App.exe")) == "old exe" && SelfUpdateInstaller.ReadJournal(app) is null, "A refused package changes no files");
            File.Delete(Path.Combine(app, "coreclr.dll"));
            SelfUpdateInstaller.CleanTrash(app);
            check(Directory.Exists(Path.Combine(app, SelfUpdateInstaller.TrashFolderName)), "Unidentified swap leftovers are retained");
            var badBackup = Path.Combine(app, SelfUpdateInstaller.BackupFolderName);
            Directory.CreateDirectory(badBackup);
            var witness = Path.Combine(badBackup, "witness.dll");
            File.WriteAllText(witness, "do not retire");
            var badJournal = Path.Combine(badBackup, "update-journal.json");
            foreach (var raw in new[] { "null", "{}", "{", "{\"FromVersion\":\"0.1.0\",\"ToVersion\":\"0.2.0\",\"Completed\":false,\"Replaced\":[\"../outside.dll\"],\"Added\":[]}" })
            {
                File.WriteAllText(badJournal, raw);
                Reject<InvalidDataException>(() => SelfUpdateInstaller.Apply(extracted, app, "0.1.0", "0.2.0"), check, "Invalid rollback metadata blocks update before retiring backup");
                check(File.ReadAllText(witness) == "do not retire" && File.ReadAllText(badJournal) == raw, "Invalid journal and backup remain byte-identical");
            }
            foreach (var invalidStaging in new[]
            {
                """{"FromVersion":"0.1.0","ToVersion":"0.2.0","Completed":true,"Replaced":[],"Added":["Added.dll"]}""",
                """{"FromVersion":"0.1.0","ToVersion":"0.2.0","Completed":true,"Replaced":[],"Added":["Added.dll"],"AdditionStagingId":"00000000-0000-0000-0000-000000000000"}"""
            })
            {
                File.WriteAllText(badJournal, invalidStaging);
                Reject<InvalidDataException>(() => SelfUpdateInstaller.RestorePrevious(app), check, "Completed additions require a nonempty staging identity before any dereference");
                check(File.ReadAllText(badJournal) == invalidStaging && File.ReadAllText(witness) == "do not retire", "Invalid staging identity keeps backup and journal unchanged");
            }
            File.WriteAllText(badJournal, """{"FromVersion":"0.1.0","ToVersion":"0.2.0","Completed":false,"Replaced":[],"Added":[]}""");
            Reject<InvalidDataException>(() => SelfUpdateInstaller.RecoverInterruptedInstall(app), check, "Valid-looking empty plan cannot retire unidentified backup files");
            check(File.ReadAllText(witness) == "do not retire", "Unidentified backup file stays in original location");
            File.Delete(badJournal);
            Reject<IOException>(() => SelfUpdateInstaller.Apply(extracted, app, "0.1.0", "0.2.0"), check, "Missing journal in existing backup refuses update");
            check(File.ReadAllText(witness) == "do not retire", "Missing journal keeps backup");
            check(!ExecutionPolicy.CanExecutePackage, "User-confirmed self-update does not enable unattended package execution");
        }
        finally { Directory.Delete(temp, true); }
        return Task.CompletedTask;
    }
    private static VerifiedUpdatePackage Zip(string folder, string name, params (string Entry, string Text)[] entries)
    {
        var path = Path.Combine(folder, name);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var (entry, text) in entries)
                using (var writer = new StreamWriter(zip.CreateEntry(entry).Open())) writer.Write(text);
        var bytes = File.ReadAllBytes(path);
        return new(path, "0.2.0", bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }
    private static void Reject<T>(Action action, Action<bool, string> check, string name) where T : Exception
    {
        try { action(); } catch (T) { check(true, name); return; }
        throw new InvalidOperationException("FAIL: " + name);
    }
}
