using DegenHub.Infrastructure;
using DegenHub.Windows;

namespace DegenHub.Tests;

// Exercises exact production functions, only on a disposable synthetic tree.
internal static class HubSafetyFileChecks
{
    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-P1-" + Guid.NewGuid().ToString("N"));
        var app = Path.Combine(root, "app");
        Directory.CreateDirectory(app);
        try
        {
            var empty = Path.Combine(root, "fresh-empty");
            Directory.CreateDirectory(empty);
            var freshZip = Path.Combine(root, "fresh.zip");
            using (var zip = System.IO.Compression.ZipFile.Open(freshZip, System.IO.Compression.ZipArchiveMode.Create))
                using (var writer = new StreamWriter(zip.CreateEntry(HubInstallation.ExecutableName).Open())) writer.Write("fresh fixture");
            HubInstallation.InstallFiles(freshZip, empty, root, "1.0.7");
            check(File.ReadAllText(Path.Combine(empty, HubInstallation.ExecutableName)) == "fresh fixture" &&
                HubInstallation.ReadProgramFiles(empty)?.Count == 1, "Fresh Setup accepts a pre-existing empty dedicated folder");
            var manifest = Path.Combine(app, HubInstallation.ManifestName);
            check(HubInstallation.ReadProgramFiles(app) is null, "Only absent program ownership manifests return null");
            foreach (var raw in new[] { "null", "{}", "[]", "[null]", "[\"DegenHub.App.exe\",\"degenhub.app.exe\"]",
                     "[\"DegenHub.App.exe\",\"../outside.txt\"]", "[\"DegenHub.App.exe\",\"NUL.txt\"]",
                     "[\"DegenHub.App.exe\",\"file.txt:stream\"]", "[\"DegenHub.App.exe\",\"_previous-version/a.dll\"]" })
            {
                File.WriteAllText(manifest, raw);
                bool refused = false;
                try { _ = HubInstallation.ReadProgramFiles(app); } catch (InvalidDataException) { refused = true; }
                check(refused && File.ReadAllText(manifest) == raw, "Invalid manifest is rejected and preserved");
            }
            File.WriteAllText(manifest, "[\"DegenHub.App.exe\",\"licenses/font.txt\"]");
            check(HubInstallation.ReadProgramFiles(app)?.Count == 2, "Valid relative manifest remains readable");
            using (var lease = SelfUpdateInstaller.LockInstall(app))
            {
                check(Task.Run(() => SelfUpdateInstaller.TryLockInstall(app) is null).GetAwaiter().GetResult(),
                    "A concurrent worker cannot acquire a held install lease");
                bool refused = false;
                try { lease.Verify(Path.Combine(root, "other")); } catch (IOException) { refused = true; }
                check(refused, "Lease cannot authorize a different target");
            }
            // A verified manifest owns existing files, never a colliding new package name.
            var ownerManifest = Path.Combine(app, HubInstallation.ManifestName);
            File.Delete(ownerManifest);
            var portableExe = Path.Combine(app, HubInstallation.ExecutableName);
            File.WriteAllText(portableExe, "portable owner unknown");
            bool missing = false;
            try { SelfUpdateInstaller.EnsureInstallable(app); } catch (InvalidOperationException) { missing = true; }
            check(missing && File.ReadAllText(portableExe) == "portable owner unknown", "Missing portable manifest blocks automatic update before download or mutation");
            var missingPackage = Path.Combine(root, "missing-package");
            Directory.CreateDirectory(missingPackage);
            File.WriteAllText(Path.Combine(missingPackage, HubInstallation.ExecutableName), "new");
            missing = false;
            try { SelfUpdateInstaller.Apply(missingPackage, app, "1.0.6", "1.0.7"); } catch (InvalidDataException) { missing = true; }
            check(missing && File.ReadAllText(portableExe) == "portable owner unknown" &&
                !Directory.Exists(Path.Combine(app, SelfUpdateInstaller.BackupFolderName)), "Direct apply without manifest refuses with no backup retirement");
            var priorBytes = System.Text.Encoding.UTF8.GetBytes("[ \"DegenHub.App.exe\" ]");
            File.WriteAllBytes(ownerManifest, priorBytes);
            var exe = Path.Combine(app, HubInstallation.ExecutableName);
            var foreign = Path.Combine(app, "New.dll");
            File.WriteAllText(exe, "old"); File.WriteAllText(foreign, "unrelated");
            var package = Path.Combine(root, "package");
            Directory.CreateDirectory(package);
            File.WriteAllText(Path.Combine(package, HubInstallation.ExecutableName), "new");
            File.WriteAllText(Path.Combine(package, "New.dll"), "new package file");
            bool limited = false;
            try { SelfUpdateInstaller.Apply(package, app, "1.0.6", "1.0.7"); } catch (IOException) { limited = true; }
            check(limited && File.ReadAllText(foreign) == "unrelated" && File.ReadAllText(exe) == "old" &&
                File.ReadAllBytes(ownerManifest).SequenceEqual(priorBytes) && !Directory.Exists(Path.Combine(app, SelfUpdateInstaller.BackupFolderName)),
                "Unowned package collision fails before application or manifest changes");
            File.Delete(foreign);
            SelfUpdateInstaller.Apply(package, app, "1.0.6", "1.0.7");
            check(SelfUpdateInstaller.ReadOwnershipManifest(app)!.Contains("New.dll") &&
                File.ReadAllBytes(Path.Combine(app, SelfUpdateInstaller.BackupFolderName, HubInstallation.ManifestName)).SequenceEqual(priorBytes),
                "New file ownership and exact previous manifest are journaled together");
            // Completed plans must prove every saved copy and addition state before touching anything.
            var backup = Path.Combine(app, SelfUpdateInstaller.BackupFolderName);
            var rawJournal = Path.Combine(backup, "update-journal.json");
            var beforeJournal = File.ReadAllBytes(rawJournal);
            var savedExe = Path.Combine(backup, HubInstallation.ExecutableName);
            var savedWitness = Path.Combine(root, "missing-backup-witness.exe");
            File.Move(savedExe, savedWitness);
            limited = false;
            try { SelfUpdateInstaller.RestorePrevious(app); } catch (InvalidDataException) { limited = true; }
            check(limited && File.ReadAllText(exe) == "new" && File.ReadAllBytes(rawJournal).SequenceEqual(beforeJournal)
                && File.ReadAllText(savedWitness) == "old", "Completed missing saved copy blocks restore without phase change");
            limited = false;
            try { SelfUpdateInstaller.Apply(package, app, "1.0.7", "1.0.8"); } catch (InvalidDataException) { limited = true; }
            check(limited && File.ReadAllBytes(rawJournal).SequenceEqual(beforeJournal), "Completed missing saved copy blocks backup retirement");
            File.Move(savedWitness, savedExe);
            var completed = SelfUpdateInstaller.ReadJournal(app)!;
            var staged = Path.Combine(backup, ".pending-additions-" + completed.AdditionStagingId!.Value.ToString("N"), "New.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
            File.WriteAllText(staged, "impossible pending addition");
            limited = false;
            try { SelfUpdateInstaller.RestorePrevious(app); } catch (InvalidDataException) { limited = true; }
            check(limited && File.ReadAllBytes(rawJournal).SequenceEqual(beforeJournal)
                && File.ReadAllText(staged) == "impossible pending addition", "Completed addition staging inconsistency blocks restore and keeps evidence");
            File.Delete(staged);

            // Inject a partial rollback failure after a completed update by occupying the old EXE with a directory.
            File.Delete(exe);
            Directory.CreateDirectory(exe);
            limited = false;
            try { SelfUpdateInstaller.RestorePrevious(app); } catch (IOException) { limited = true; }
            check(limited && SelfUpdateInstaller.HasInterruptedInstall(app), "Partial rollback durably marks journal unfinished before mutations");
            limited = false;
            try { SelfUpdateInstaller.Apply(package, app, "1.0.7", "1.0.8"); } catch (IOException) { limited = true; }
            check(limited && SelfUpdateInstaller.HasInterruptedInstall(app), "New update cannot retire a partially rolled-back backup");
            Directory.Delete(exe);
            check(SelfUpdateInstaller.RecoverInterruptedInstall(app) == "1.0.6" &&
                File.ReadAllText(exe) == "old" && !File.Exists(foreign) &&
                File.ReadAllBytes(ownerManifest).SequenceEqual(priorBytes),
                "Recovery completes prior rollback with exact ownership bytes restored");
            File.WriteAllText(foreign, "unrelated after rollback");
            check(!SelfUpdateInstaller.ReadOwnershipManifest(app)!.Contains("New.dll"), "Reappearing new path remains unowned after rollback");

            // Simulated stops at the exact preparation boundaries, with no real process kill.
            var crashApp = Path.Combine(root, "crash-app");
            Directory.CreateDirectory(crashApp);
            var crashExe = Path.Combine(crashApp, HubInstallation.ExecutableName);
            File.WriteAllText(crashExe, "current version intact");
            var crashManifest = Path.Combine(crashApp, HubInstallation.ManifestName);
            File.WriteAllBytes(crashManifest, priorBytes);
            var preparation = Path.Combine(crashApp, ".degenhub-rollback-prep-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(preparation);
            var stagingId = Guid.NewGuid();
            var initial = new SelfUpdateInstaller.Journal
            { FromVersion = "1.0.6", ToVersion = "1.0.7", ManifestTracked = true, AdditionStagingId = stagingId };
            File.WriteAllText(Path.Combine(preparation, "update-journal.json"), System.Text.Json.JsonSerializer.Serialize(initial));
            var retired = Path.Combine(crashApp, SelfUpdateInstaller.TrashFolderName, "old-backup-fixture");
            Directory.CreateDirectory(retired);
            var retained = Path.Combine(retired, "prior-witness.dll");
            File.WriteAllText(retained, "prior verified backup retained");
            check(SelfUpdateInstaller.RecoverInterruptedInstall(crashApp) is null && File.ReadAllText(crashExe) == "current version intact"
                && File.ReadAllText(retained) == "prior verified backup retained" && Directory.Exists(preparation),
                "Stop before canonical journal rename leaves install and previous retired backup intact");
            var canonical = Path.Combine(crashApp, SelfUpdateInstaller.BackupFolderName);
            Directory.Move(preparation, canonical);
            var partialStage = Path.Combine(canonical, ".pending-additions-" + stagingId.ToString("N"));
            Directory.CreateDirectory(partialStage);
            File.WriteAllText(Path.Combine(partialStage, "partial.dll"), "staged only");
            check(SelfUpdateInstaller.HasInterruptedInstall(crashApp), "Stage-only crash has recognizable durable journal identity");
            check(SelfUpdateInstaller.RecoverInterruptedInstall(crashApp) == "1.0.6"
                && SelfUpdateInstaller.ReadJournal(crashApp) is null && File.ReadAllText(crashExe) == "current version intact"
                && File.ReadAllBytes(crashManifest).SequenceEqual(priorBytes) && File.ReadAllText(retained) == "prior verified backup retained"
                && Directory.EnumerateFiles(Path.Combine(crashApp, SelfUpdateInstaller.TrashFolderName), "partial.dll", SearchOption.AllDirectories).Any(),
                "Stage-only crash quarantines incomplete preparation without moving any original files");

            var removal = Path.Combine(root, "removal");
            Directory.CreateDirectory(removal);
            var first = Path.Combine(removal, "app.exe"); var second = Path.Combine(removal, "manifest.json");
            File.WriteAllText(first, "old exe"); File.WriteAllText(second, "old manifest");
            var quarantine = Path.Combine(root, "failed-commit");
            limited = false;
            try { HubInstallation.QuarantineAndCommit(removal, quarantine, [first, second], () => throw new IOException("injected registration commit failure")); }
            catch (IOException) { limited = true; }
            check(limited && File.ReadAllText(first) == "old exe" && File.ReadAllText(second) == "old manifest" &&
                File.Exists(Path.Combine(quarantine, "degenhub-removal-recovery.json")),
                "Actual quarantine transaction compensates all moves on downstream commit failure");
            var occupied = Path.Combine(root, "occupied-commit");
            limited = false;
            try
            {
                HubInstallation.QuarantineAndCommit(removal, occupied, [first, second], () =>
                { File.WriteAllText(first, "new unrelated occupant"); throw new IOException("injected failure"); });
            }
            catch (IOException ex) { limited = ex.Message.Contains(occupied, StringComparison.Ordinal); }
            check(limited && File.ReadAllText(first) == "new unrelated occupant" && File.ReadAllText(second) == "old manifest" &&
                File.ReadAllText(Path.Combine(occupied, "app.exe")) == "old exe",
                "Failed compensation preserves foreign occupant and tells recovery location");

            if (OperatingSystem.IsWindows())
            {
                var hardRoot = Path.Combine(root, "hardlinks");
                var hardApp = Path.Combine(hardRoot, "app");
                var hardPackage = Path.Combine(hardRoot, "staged");
                Directory.CreateDirectory(hardApp); Directory.CreateDirectory(hardPackage);
                var external = Path.Combine(hardRoot, "witness.dll");
                var hardFile = Path.Combine(hardApp, HubInstallation.ExecutableName);
                File.WriteAllText(external, "original shared content");
                if (!CreateHardLink(hardFile, external, IntPtr.Zero)) throw new IOException("Hardlink fixture creation failed.");
                File.WriteAllText(Path.Combine(hardApp, HubInstallation.ManifestName), "[\"DegenHub.App.exe\"]");
                File.WriteAllText(Path.Combine(hardPackage, HubInstallation.ExecutableName), "new independent content");
                SelfUpdateInstaller.Apply(hardPackage, hardApp, "1.0.6", "1.0.7");
                check(File.ReadAllText(external) == "original shared content" && File.ReadAllText(hardFile) == "new independent content",
                    "Native hardlink witness remains unchanged by replacement move");
                SelfUpdateInstaller.RestorePrevious(hardApp);
                check(File.ReadAllText(external) == "original shared content" && File.ReadAllText(hardFile) == "original shared content",
                    "Native hardlink witness remains unchanged after rollback");
            }
            var sibling = Path.Combine(root, "outside");
            Directory.CreateDirectory(sibling);
            var witness = Path.Combine(sibling, "witness.txt");
            File.WriteAllText(witness, "keep");
            var link = Path.Combine(app, "linked");
            try { CreateFixtureLink(link, sibling); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            { Console.WriteLine("SKIP: OS refused synthetic linked-directory creation; run native junction check separately."); return; }
            try
            {
                bool refused = false;
                try { SelfUpdateInstaller.RejectOwnedLinks(Path.Combine(link, "witness.txt")); } catch (IOException) { refused = true; }
                check(refused && File.ReadAllText(witness) == "keep", "Physical path guard rejects linked ancestor and preserves witness");
                var extracted = Path.Combine(root, "staged");
                Directory.CreateDirectory(Path.Combine(extracted, "linked"));
                File.WriteAllText(Path.Combine(extracted, HubInstallation.ExecutableName), "new");
                File.WriteAllText(Path.Combine(extracted, "linked", "witness.txt"), "unsafe");
                File.WriteAllText(Path.Combine(app, HubInstallation.ExecutableName), "old");
                refused = false;
                try { SelfUpdateInstaller.Apply(extracted, app, "1.0.6", "1.0.7"); } catch (IOException) { refused = true; }
                check(refused && File.ReadAllText(witness) == "keep" &&
                      File.ReadAllText(Path.Combine(app, HubInstallation.ExecutableName)) == "old" &&
                      !Directory.Exists(Path.Combine(app, SelfUpdateInstaller.BackupFolderName)),
                    "Linked destination blocks actual apply before any swap or backup retirement");
            }
            finally { Directory.Delete(link); }
        }
        finally { Directory.Delete(root, true); }
    }
    internal static void CreateFixtureLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows()) { Directory.CreateSymbolicLink(link, target); return; }
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, target])
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }) ?? throw new IOException("Junction fixture could not start.");
        process.WaitForExit();
        if (process.ExitCode != 0 || !Directory.Exists(link)) throw new IOException("Junction fixture could not be created.");
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, SetLastError=true, EntryPoint="CreateHardLinkW")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string newName, string existingName, IntPtr reserved);
}
