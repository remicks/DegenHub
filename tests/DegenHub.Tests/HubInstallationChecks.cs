using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DegenHub.Setup;
using DegenHub.Core;
using DegenHub.Infrastructure;
using System.Security.Cryptography;
using DegenHub.Windows;
using Microsoft.Win32;

namespace DegenHub.Tests;

/// <summary>
/// DegenHub-Setup and "--uninstall" in a temporary folder with redirected registry keys and shortcut folders.
/// No real DegenHub install, shortcut or Installed apps entry is touched.
/// </summary>
internal static class HubInstallationChecks
{
    private const string TestRoot = @"Software\DegenHub-Tests";
    private static HubInstallation Fixture(string temp, string name) => new()
    {
        UninstallKey = TestRoot + @"\" + name + @"\DegenHub", LegacyUninstallKey = TestRoot + @"\" + name + @"\" + HubInstallation.LegacyInnoKeyName,
        RegistrationLockPath = Path.Combine(temp, name, "registration.lock"),
        StartMenuFolder = Path.Combine(temp, name, "start"), DesktopFolder = Path.Combine(temp, name, "desktop"),
    };
    private static string Package(string temp, string name, string version)
    {
        var path = Path.Combine(temp, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, text) in new[] { ("DegenHub.App.exe", "exe " + version), ("DegenHub.App.dll", "dll " + version), ("DegenHub.Core.dll", "core " + version), ("licenses/Outfit-OFL.txt", "ofl") })
            using (var writer = new StreamWriter(zip.CreateEntry(entry).Open())) writer.Write(text);
        return path;
    }

    public static Task RunAsync(Action<bool, string> check)
    {
        var temp = Path.Combine(Path.GetTempPath(), "DegenHub-SetupTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            check(!HubInstallation.IsSafeTarget(@"C:\") && !HubInstallation.IsSafeTarget(@"\\server\share\DegenHub") && !HubInstallation.IsSafeTarget("relative\\DegenHub") &&
                !HubInstallation.IsSafeTarget(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) &&
                !HubInstallation.IsSafeTarget(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DegenHub")) &&
                HubInstallation.IsSafeTarget(HubInstallation.DefaultFolder), "Setup refuses drive roots, network paths, relative paths, shared folders and the settings folder");
            var familyRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Degenerate Apps");
            check(HubInstallation.DefaultFolder == Path.Combine(familyRoot, "DegenHub") && !HubInstallation.IsSafeTarget(familyRoot),
                "Fresh default is DegenHub's dedicated per-user family child, never the shared parent.");
            var busy = Path.Combine(temp, "busy"); Directory.CreateDirectory(busy); File.WriteAllText(Path.Combine(busy, "other.txt"), "x");
            check(!HubInstallation.IsEmptyOrExistingInstall(busy) && HubInstallation.IsEmptyOrExistingInstall(Path.Combine(temp, "new")), "Setup installs only into an empty folder or an existing DegenHub folder");

            // Fresh install, register, shortcuts, then uninstall keeps files DegenHub did not put there.
            var install = Fixture(temp, "fresh");
            var otherSession = Fixture(temp, "fresh");
            using (var registration = install.LockRegistration())
            {
                Reject(() => otherSession.LockRegistration().Dispose(), check, "A second transaction sharing the registration domain cannot acquire its lock");
                Reject(() => otherSession.Register(Path.Combine(temp, "different-root"), "1.0.0"), check, "A different target cannot race registration while the domain lock is held");
            }
            using (otherSession.LockRegistration()) check(true, "Registration domain lock is released after transaction");

            var folder = Path.Combine(temp, "fresh", "DegenHub");
            HubInstallation.InstallFiles(Package(temp, "v1.zip", "1"), folder, temp, "1.0.0");
            install.Register(folder, "1.0.0"); install.CreateShortcuts(folder, startMenu: true, desktop: true);
            using (var key = Registry.CurrentUser.OpenSubKey(install.UninstallKey))
                check(key?.GetValue("UninstallString") as string == "\"" + Path.Combine(folder, "DegenHub.App.exe") + "\" --uninstall" && key.GetValue("DisplayVersion") as string == "1.0.0" &&
                    install.ExistingFolder() == folder, "Setup registers DegenHub in Installed apps with its own --uninstall command");
            check(File.Exists(install.StartMenuShortcut) && Shortcut.TargetOf(install.DesktopShortcut) == Path.Combine(folder, "DegenHub.App.exe"), "Setup creates Start menu and desktop shortcuts to the app");
            check(HubInstallation.ReadProgramFiles(folder) is { Count: 4 }, "Setup records the program files it installed");
            Reject(() => HubInstallation.InstallFiles(Package(temp, "v1b.zip", "1"), busy, temp, "1.0.0"), check, "Installing into a folder with unrelated files is refused");

            // Update over it: files swap with a backup like an in-app update, and the version follows.
            var updateZip = Package(temp, "v2.zip", "2");
            var staged = SelfUpdateInstaller.Extract(new VerifiedUpdatePackage(updateZip, "2.0.0", new FileInfo(updateZip).Length,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(updateZip))).ToLowerInvariant()), Path.Combine(temp, "staged-update"));
            SelfUpdateInstaller.Apply(staged, folder, "1.0.0", "2.0.0");
            check(File.ReadAllText(Path.Combine(folder, "DegenHub.App.exe")) == "exe 2" && Directory.Exists(Path.Combine(folder, "_previous-version")),
                "The real signed-ZIP apply entry point swaps synthetic files and retains rollback.");
            install.RefreshVersion(folder, "2.0.0");
            using (var key = Registry.CurrentUser.OpenSubKey(install.UninstallKey)) check(key?.GetValue("DisplayVersion") as string == "2.0.0", "In-app updates keep the Installed apps version current");
            install.RefreshVersion(Path.Combine(temp, "elsewhere"), "9.9.9");
            using (var key = Registry.CurrentUser.OpenSubKey(install.UninstallKey)) check(key?.GetValue("DisplayVersion") as string == "2.0.0", "A copy in another folder never changes the registered version");

            var ownExe = Path.Combine(folder, HubInstallation.ExecutableName);
            var peer = Path.Combine(install.StartMenuFolder, HubInstallation.FamilyFolderName, "LootDrop.lnk");
            File.WriteAllText(peer, "other app");
            File.Move(install.StartMenuShortcut, install.LegacyStartMenuShortcut);
            var oldLink = File.ReadAllBytes(install.LegacyStartMenuShortcut);
            install.RefreshVersion(folder, "2.0.0");
            install.RefreshVersion(Path.Combine(temp, "portable-copy"), "2.0.0", updatedFrom: "1.0.0");
            install.RefreshVersion(folder, "2.0.0", updatedFrom: "0.5.0");
            check(File.Exists(install.LegacyStartMenuShortcut) && !File.Exists(install.StartMenuShortcut),
                "Ordinary launch, a portable path and a mismatched journal do not migrate shortcuts.");
            install.RefreshVersion(folder, "2.0.0", updatedFrom: "1.0.0");
            check(!File.Exists(install.LegacyStartMenuShortcut) && File.ReadAllBytes(install.StartMenuShortcut).SequenceEqual(oldLink),
                "An installed update relocates only its exact verified legacy link with its bytes intact.");
            var foreignExe = Path.Combine(install.DesktopFolder, "OtherApp.exe");
            File.WriteAllText(foreignExe, "fixture for another app");
            Shortcut.Create(install.LegacyStartMenuShortcut, foreignExe, install.DesktopFolder, "Other link");
            var foreignLegacy = File.ReadAllBytes(install.LegacyStartMenuShortcut);
            install.CreateShortcuts(folder, startMenu: true, desktop: true);
            check(File.ReadAllBytes(install.LegacyStartMenuShortcut).SequenceEqual(foreignLegacy) && Shortcut.TargetOf(install.StartMenuShortcut) == ownExe,
                "A same-named link to anything except this exact executable is preserved.");
            File.Delete(install.StartMenuShortcut);
            Shortcut.Create(install.StartMenuShortcut, foreignExe, install.DesktopFolder, "Other grouped link");
            var foreignGrouped = File.ReadAllBytes(install.StartMenuShortcut);
            Reject(() => install.CreateShortcuts(folder, startMenu: true, desktop: true), check, "A conflicting grouped link blocks replacement.");
            check(File.ReadAllBytes(install.StartMenuShortcut).SequenceEqual(foreignGrouped) &&
                File.ReadAllBytes(install.LegacyStartMenuShortcut).SequenceEqual(foreignLegacy) && File.ReadAllText(peer) == "other app",
                "Conflict leaves the grouped link, foreign legacy link, and all peer shortcuts unchanged.");
            File.Delete(install.StartMenuShortcut);
            install.RefreshVersion(folder, "2.0.0", updatedFrom: "1.0.0");
            check(!File.Exists(install.StartMenuShortcut), "An updater does not create a shortcut when no existing owned link is present.");
            install.CreateShortcuts(folder, startMenu: true, desktop: true);
            File.WriteAllText(Path.Combine(folder, "my-notes.txt"), "user file");
            var manifestPath = Path.Combine(folder, HubInstallation.ManifestName);
            var originalManifest = File.ReadAllBytes(manifestPath);
            File.Delete(manifestPath);
            Reject(() => install.Uninstall(folder, Path.Combine(temp, "missing-manifest-trash")), check, "Missing ownership manifest blocks uninstall");
            check(File.Exists(ownExe) && File.Exists(Path.Combine(folder, "my-notes.txt")) && install.ExistingFolder() == folder, "Missing manifest leaves original registration and files");
            File.WriteAllText(manifestPath, "null");
            Reject(() => install.Uninstall(folder, Path.Combine(temp, "corrupt-manifest-trash")), check, "Corrupt ownership manifest blocks uninstall");
            check(File.ReadAllText(manifestPath) == "null" && File.Exists(ownExe), "Corrupt manifest and executable remain unchanged");
            File.WriteAllBytes(manifestPath, originalManifest);
            var secondCopy = Path.Combine(temp, "fresh", "portable-copy");
            HubInstallation.InstallFiles(Package(temp, "portable-copy.zip", "1"), secondCopy, temp, "1.0.0");
            Reject(() => install.Uninstall(secondCopy, Path.Combine(temp, "foreign-registry-trash")), check, "A second copy cannot remove another copy's registration");
            check(File.Exists(Path.Combine(secondCopy, HubInstallation.ExecutableName)) && install.ExistingFolder() == folder,
                "Foreign registered installation and second copy are preserved");
            using (var held = SelfUpdateInstaller.LockInstall(folder))
                Reject(() => install.Uninstall(folder, Path.Combine(temp, "busy-trash")), check, "Active transaction blocks uninstall");
            File.Delete(install.DesktopShortcut);
            Shortcut.Create(install.DesktopShortcut, foreignExe, install.DesktopFolder, "Other desktop link");
            var foreignDesktop = File.ReadAllBytes(install.DesktopShortcut);
            Reject(() => install.CreateShortcuts(folder, true, true), check, "Foreign desktop link cannot be overwritten");
            check(File.ReadAllBytes(install.DesktopShortcut).SequenceEqual(foreignDesktop), "Foreign desktop shortcut preserved");
            File.Delete(install.DesktopShortcut);
            install.CreateShortcuts(folder, true, true);
            var linkedOutside = Path.Combine(temp, "uninstall-outside");
            Directory.CreateDirectory(linkedOutside);
            var outsideWitness = Path.Combine(linkedOutside, "witness.dll");
            File.WriteAllText(outsideWitness, "keep");
            var linkedInside = Path.Combine(folder, "linked");
            bool linked = false;
            try { HubSafetyFileChecks.CreateFixtureLink(linkedInside, linkedOutside); linked = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            { Console.WriteLine("SKIP: OS refused synthetic uninstall-link creation; native junction gate required."); }
            if (linked)
            {
                try
                {
                    HubInstallation.RecordProgramFiles(folder, ["linked/witness.dll"]);
                    Reject(() => install.Uninstall(folder, Path.Combine(temp, "linked-trash")), check, "Linked manifest target blocks uninstall before file moves");
                    check(File.ReadAllText(outsideWitness) == "keep" && File.Exists(ownExe), "Linked-file rejection preserves outside witness and executable");
                }
                finally { Directory.Delete(linkedInside); File.WriteAllBytes(manifestPath, originalManifest); }
            }
            install.Uninstall(folder, Path.Combine(temp, "trash1"));
            check(File.Exists(Path.Combine(folder, "my-notes.txt")) && !File.Exists(Path.Combine(folder, "DegenHub.App.exe")) && Directory.Exists(Path.Combine(folder, "_previous-version")) &&
                !Directory.Exists(Path.Combine(folder, "licenses")), "Uninstall quarantines program files and preserves update backups and unrelated files");
            check(install.ExistingFolder() is null && !File.Exists(install.StartMenuShortcut) && !File.Exists(install.DesktopShortcut), "Uninstall removes the Installed apps entry and shortcuts");

            check(File.Exists(install.LegacyStartMenuShortcut) && File.Exists(peer), "Uninstall does not remove foreign same-name or peer shortcuts.");

            // An install made by the old Inno Setup installer moves over to the new one.
            var legacy = Fixture(temp, "legacy");
            var old = Path.Combine(temp, "legacy", "DegenHub");
            Directory.CreateDirectory(Path.Combine(old, "licenses"));
            foreach (var name in new[] { "DegenHub.App.exe", "DegenHub.App.dll", "Old.dll", "unins000.exe", "unins000.dat", "licenses/Outfit-OFL.txt" }) File.WriteAllText(Path.Combine(old, name), "old");
            using (var key = Registry.CurrentUser.CreateSubKey(legacy.LegacyUninstallKey)) { key.SetValue("InstallLocation", old + "\\"); key.SetValue("DisplayVersion", "0.2.17"); }
            check(legacy.ExistingFolder() == old && legacy.HasLegacyRegistration(), "Setup finds an install made by the old Inno Setup installer");
            File.WriteAllText(Path.Combine(old, "my-notes.txt"), "user file"); File.WriteAllText(Path.Combine(old, "unins-notes.txt"), "user file");
            Reject(() => legacy.Uninstall(old, Path.Combine(temp, "trash2")), check, "Legacy missing manifest and registration refuse uninstall");
            check(File.Exists(Path.Combine(old, "Old.dll")) && File.Exists(Path.Combine(old, "unins000.exe")) && legacy.HasLegacyRegistration(),
                "Legacy files and registration are preserved when ownership is unknown");
            foreach (var name in new[] { "DegenHub.App.exe", "Old.dll", "unins000.exe", "unins000.dat" }) File.WriteAllText(Path.Combine(old, name), "old");
            using (var key = Registry.CurrentUser.CreateSubKey(legacy.LegacyUninstallKey)) key.SetValue("InstallLocation", old);
            Reject(() => HubInstallation.InstallFiles(Package(temp, "v3.zip", "3"), old, temp, "3.0.0"), check,
                "Setup does not adopt existing legacy files without verified ownership");
            check(legacy.HasLegacyRegistration() && File.ReadAllText(Path.Combine(old, "DegenHub.App.exe")) == "old",
                "Legacy installation and original recovery route remain unchanged");
            using (var key = Registry.CurrentUser.CreateSubKey(legacy.LegacyUninstallKey)) key.SetValue("InstallLocation", Path.Combine(temp, "other-place"));
            legacy.RemoveLegacyRegistration(old);
            check(legacy.HasLegacyRegistration(), "A separate old install in another folder keeps its own entry");
            Reject(() => legacy.Uninstall(Path.Combine(temp, "not-installed"), Path.Combine(temp, "trash3")), check, "Uninstall refuses a folder without DegenHub in it");
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(TestRoot, false);
            try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return Task.CompletedTask;
    }

    /// <summary>Walks the setup window headlessly, installs a fixture package, and saves a screenshot of each page.</summary>
    public static void RunUi(Action<bool, string> check, bool screenshots)
    {
        var temp = Path.Combine(Path.GetTempPath(), "DegenHub-SetupUi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            SetupWindow.ApplyLook(Avalonia.Application.Current!);
            var install = Fixture(temp, "ui");
            var zip = Package(temp, "ui.zip", "1");
            var destination = Path.Combine(temp, "ui", HubInstallation.FamilyFolderName, "DegenHub");
            var releasePayload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var window = new SetupWindow(install, destination, () => new GatedPayload(File.ReadAllBytes(zip), releasePayload.Task), launchAllowed: false);
            window.Show();
            void Settle() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
            void Wait(Task task) { var until = DateTime.UtcNow.AddSeconds(30); while (!task.IsCompleted && DateTime.UtcNow < until) { Settle(); Thread.Sleep(10); } Settle(); task.GetAwaiter().GetResult(); }
            void Snap(string name)
            {
                Settle();
                if (!screenshots) return;
                Directory.CreateDirectory("artifacts/previews");
                using var frame = window.CaptureRenderedFrame();
                frame!.Save("artifacts/previews/Setup-" + name + ".png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
            Snap("1-Welcome");
            check(window.CurrentStep == SetupWindow.Step.Welcome && window.HeadingText.StartsWith("Install DegenHub", StringComparison.Ordinal) &&
                window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Get started" && b.Classes.Contains("primary")), "Setup opens on Welcome with a Get started button");
            check(window.CanResize && window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Get started" && b.IsDefault) &&
                window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Cancel" && b.IsCancel) && window.GetVisualDescendants().OfType<ScrollViewer>().Any(),
                "Setup can be resized, scrolls its pages, and answers Enter and Esc");
            Wait(window.NextAsync());
            const string previewPath = @"C:\Example\Degenerate Apps\DegenHub";
            window.SetFolder(previewPath);
            try { Snap("2-Options"); }
            finally { window.SetFolder(destination); }
            var shortcutSwitches = window.GetVisualDescendants().OfType<ToggleSwitch>().Where(t => t.IsEffectivelyVisible).ToArray();
            check(shortcutSwitches.Length == 2 && shortcutSwitches[0].IsChecked == true && shortcutSwitches[1].IsChecked != true,
                "Setup Options uses two labeled switches and retains shortcut defaults");
            var footer = window.GetVisualDescendants().OfType<Button>().Where(b => b.Content as string is "Back" or "Next").ToArray();
            check(footer.Length == 2 && footer.All(b => b.Bounds.Width == 110 && b.HorizontalContentAlignment == Avalonia.Layout.HorizontalAlignment.Center),
                "Setup Back and Next use the same centered 110-DIP footprint");
            window.SetFolder("C:\\"); Wait(window.NextAsync()); Settle();
            check(window.CurrentStep == SetupWindow.Step.Options && window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text?.StartsWith("Choose a dedicated", StringComparison.Ordinal) == true),
                "Setup explains an unsafe install folder on the page instead of continuing");
            window.SetFolder(destination);
            Wait(window.NextAsync());
            window.SetApp("lootdrop", true); Snap("3-Apps");
            check(window.CurrentStep == SetupWindow.Step.Apps && window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Install"), "Your apps page offers the family apps before installing");
            var installTask = window.NextAsync();
            try
            {
                Snap("4-Installing");
                check(window.CurrentStep == SetupWindow.Step.Installing && !installTask.IsCompleted, "Installing shows the progress page before the fixture is committed");
            }
            finally { releasePayload.TrySetResult(); }
            Wait(installTask);
            if (screenshots)
            {
                var donePreview = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == window.DoneText);
                var actual = donePreview.Text!;
                donePreview.Text = actual.Replace(destination, previewPath, StringComparison.OrdinalIgnoreCase);
                try { Snap("5-Done"); }
                finally { donePreview.Text = actual; }
            }
            check(window.CurrentStep == SetupWindow.Step.Done && window.HeadingText == "All set" && File.Exists(Path.Combine(window.InstalledFolder, "DegenHub.App.exe")) &&
                install.ExistingFolder() == window.InstalledFolder && File.Exists(install.StartMenuShortcut), "Setup installs, registers and adds a Start menu shortcut, then shows All set");
            check(window.DoneText.Contains("review of the apps you picked", StringComparison.Ordinal) && window.LogText.Contains("is ready", StringComparison.Ordinal), "Setup tells the user DegenHub opens a review of the picked apps");
            window.Close(); Settle();
            // Simulate an earlier installed release whose Start link still lives at the Programs root.
            File.Move(install.StartMenuShortcut, install.LegacyStartMenuShortcut);
            var legacyLink = File.ReadAllBytes(install.LegacyStartMenuShortcut);
            var separateSettings = Path.Combine(temp, "settings");
            Directory.CreateDirectory(separateSettings);
            var settings = Path.Combine(separateSettings, "fixture.txt");
            File.WriteAllText(settings, "keep settings");
            var inFolder = Path.Combine(destination, "user-note.txt");
            File.WriteAllText(inFolder, "keep extra");
            var update = new SetupWindow(install, Path.Combine(temp, "unused"), () => File.OpenRead(zip), launchAllowed: false);
            update.Show(); Settle();
            check(update.HeadingText.StartsWith("Update DegenHub", StringComparison.Ordinal), "Setup recognises an existing install and offers to update it");
            Wait(update.NextAsync());
            update.SetFolder(Path.Combine(temp, "unused"));
            Wait(update.NextAsync());
            Wait(update.NextAsync());
            check(update.CurrentStep == SetupWindow.Step.Done && update.InstalledFolder == destination &&
                !Directory.Exists(Path.Combine(temp, "unused")) && install.ExistingFolder() == destination,
                "Registered Setup updates in place even when given a different fresh default.");
            check(File.ReadAllText(settings) == "keep settings" && File.ReadAllText(inFolder) == "keep extra",
                "Existing Setup preserves out-of-install fixture data and unrelated files in the installation.");
            check(!File.Exists(install.LegacyStartMenuShortcut) &&
                File.ReadAllBytes(install.StartMenuShortcut).SequenceEqual(legacyLink), "Setup migrates the owned link atomically from the Programs root.");
            update.Close(); Settle();
            // Simulate process/power loss using the exact schema-1 receipt and fixture registration:
            // executable and manifest were moved, but the current user's TEST registration survived.
            var recoveryFolder = install.ExistingFolder()!;
            var quarantine = HubInstallation.TrashFolderFor(recoveryFolder);
            Directory.CreateDirectory(quarantine);
            var listed = HubInstallation.ReadProgramFiles(recoveryFolder)!.Append(HubInstallation.ManifestName).ToArray();
            var receiptPath = Path.Combine(quarantine, HubInstallation.RemovalReceiptName);
            var receiptBytes = PortableRecoveryChecks.Receipt(recoveryFolder, listed);
            File.WriteAllBytes(receiptPath, receiptBytes);
            var recoveryExe = Path.Combine(recoveryFolder, HubInstallation.ExecutableName);
            File.Move(recoveryExe, Path.Combine(quarantine, HubInstallation.ExecutableName));
            File.Move(Path.Combine(recoveryFolder, HubInstallation.ManifestName), Path.Combine(quarantine, HubInstallation.ManifestName));
            check(install.ExistingFolder() is null && install.FindRegisteredRemovalRecovery() is { MissingExecutable: true, Candidates.Count: 1 } found &&
                found.Candidates[0].QuarantinedFiles == 2, "Actual fixture registration identifies interrupted removal when executable is gone.");
            bool payloadCalled = false;
            var recovery = new SetupWindow(install, Path.Combine(temp, "must-not-use"), () => { payloadCalled = true; return File.OpenRead(zip); }, launchAllowed: false);
            recovery.Show(); Settle();
            check(recovery.HeadingText == "Review interrupted removal" && recovery.GetVisualDescendants().OfType<TextBox>().Any(t =>
                t.IsReadOnly && t.Text?.Contains(quarantine) == true) && recovery.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Close"),
                "Actual Setup displays read-only recovery evidence rather than treating stale registration as a fresh install.");
            Wait(recovery.NextAsync()); Settle();
            using (var key = Registry.CurrentUser.OpenSubKey(install.UninstallKey))
                check(!payloadCalled && key?.GetValue("InstallLocation") as string == recoveryFolder && !File.Exists(recoveryExe) &&
                    File.ReadAllBytes(receiptPath).SequenceEqual(receiptBytes) && File.Exists(Path.Combine(quarantine, HubInstallation.ExecutableName)) &&
                    File.ReadAllText(inFolder) == "keep extra",
                    "Closing recovery-only Setup leaves fixture registry, unrelated data, quarantined bytes and receipt unchanged.");
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(TestRoot, false);
            try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    private sealed class GatedPayload(byte[] bytes, Task gate) : MemoryStream(bytes)
    {
        public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken);
            await base.CopyToAsync(destination, bufferSize, cancellationToken);
        }
    }

    private static void Reject(Action action, Action<bool, string> check, string message)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or InvalidDataException) { check(true, message); return; }
        check(false, message);
    }
}
