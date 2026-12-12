using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DegenHub.Setup;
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
            var busy = Path.Combine(temp, "busy"); Directory.CreateDirectory(busy); File.WriteAllText(Path.Combine(busy, "other.txt"), "x");
            check(!HubInstallation.IsEmptyOrExistingInstall(busy) && HubInstallation.IsEmptyOrExistingInstall(Path.Combine(temp, "new")), "Setup installs only into an empty folder or an existing DegenHub folder");

            // Fresh install, register, shortcuts, then uninstall keeps files DegenHub did not put there.
            var install = Fixture(temp, "fresh");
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
            HubInstallation.InstallFiles(Package(temp, "v2.zip", "2"), folder, temp, "2.0.0");
            check(File.ReadAllText(Path.Combine(folder, "DegenHub.App.exe")) == "exe 2" && Directory.Exists(Path.Combine(folder, "_previous-version")), "Setup over an existing install swaps files and keeps a rollback copy");
            install.RefreshVersion(folder, "2.0.0");
            using (var key = Registry.CurrentUser.OpenSubKey(install.UninstallKey)) check(key?.GetValue("DisplayVersion") as string == "2.0.0", "In-app updates keep the Installed apps version current");
            install.RefreshVersion(Path.Combine(temp, "elsewhere"), "9.9.9");
            using (var key = Registry.CurrentUser.OpenSubKey(install.UninstallKey)) check(key?.GetValue("DisplayVersion") as string == "2.0.0", "A copy in another folder never changes the registered version");

            File.WriteAllText(Path.Combine(folder, "my-notes.txt"), "user file");
            install.Uninstall(folder, Path.Combine(temp, "trash1"));
            check(File.Exists(Path.Combine(folder, "my-notes.txt")) && !File.Exists(Path.Combine(folder, "DegenHub.App.exe")) && !Directory.Exists(Path.Combine(folder, "_previous-version")) &&
                !Directory.Exists(Path.Combine(folder, "licenses")), "Uninstall removes program files and update backups but keeps files it did not install");
            check(install.ExistingFolder() is null && !File.Exists(install.StartMenuShortcut) && !File.Exists(install.DesktopShortcut), "Uninstall removes the Installed apps entry and shortcuts");

            // An install made by the old Inno Setup installer moves over to the new one.
            var legacy = Fixture(temp, "legacy");
            var old = Path.Combine(temp, "legacy", "DegenHub");
            Directory.CreateDirectory(Path.Combine(old, "licenses"));
            foreach (var name in new[] { "DegenHub.App.exe", "DegenHub.App.dll", "Old.dll", "unins000.exe", "unins000.dat", "licenses/Outfit-OFL.txt" }) File.WriteAllText(Path.Combine(old, name), "old");
            using (var key = Registry.CurrentUser.CreateSubKey(legacy.LegacyUninstallKey)) { key.SetValue("InstallLocation", old + "\\"); key.SetValue("DisplayVersion", "0.2.17"); }
            check(legacy.ExistingFolder() == old && legacy.HasLegacyRegistration(), "Setup finds an install made by the old Inno Setup installer");
            File.WriteAllText(Path.Combine(old, "my-notes.txt"), "user file"); File.WriteAllText(Path.Combine(old, "unins-notes.txt"), "user file");
            legacy.Uninstall(old, Path.Combine(temp, "trash2"));
            check(!File.Exists(Path.Combine(old, "Old.dll")) && !File.Exists(Path.Combine(old, "unins000.exe")) && File.Exists(Path.Combine(old, "my-notes.txt")) &&
                File.Exists(Path.Combine(old, "unins-notes.txt")) && !legacy.HasLegacyRegistration(),
                "Uninstalling an old Inno install removes its program files and entry but keeps unknown files");
            foreach (var name in new[] { "DegenHub.App.exe", "Old.dll", "unins000.exe", "unins000.dat" }) File.WriteAllText(Path.Combine(old, name), "old");
            using (var key = Registry.CurrentUser.CreateSubKey(legacy.LegacyUninstallKey)) key.SetValue("InstallLocation", old);
            HubInstallation.InstallFiles(Package(temp, "v3.zip", "3"), old, temp, "3.0.0");
            legacy.Register(old, "3.0.0"); legacy.RemoveLegacyRegistration(old);
            check(!legacy.HasLegacyRegistration() && !File.Exists(Path.Combine(old, "unins000.exe")) && !File.Exists(Path.Combine(old, "unins000.dat")) && legacy.ExistingFolder() == old,
                "Setup over an old Inno install leaves one Installed apps entry and removes Inno's uninstaller");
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
            var window = new SetupWindow(install, Path.Combine(temp, "ui", "DegenHub"), () => File.OpenRead(zip), launchAllowed: false);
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
            Wait(window.NextAsync()); Snap("2-Options");
            window.SetFolder("C:\\"); Wait(window.NextAsync()); Settle();
            check(window.CurrentStep == SetupWindow.Step.Options && window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text?.StartsWith("Choose a dedicated", StringComparison.Ordinal) == true),
                "Setup explains an unsafe install folder on the page instead of continuing");
            window.SetFolder(Path.Combine(temp, "ui", "DegenHub"));
            Wait(window.NextAsync());
            window.SetApp("lootdrop", true); Snap("3-Apps");
            check(window.CurrentStep == SetupWindow.Step.Apps && window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Install"), "Your apps page offers the family apps before installing");
            Wait(window.NextAsync()); Snap("4-Done");
            check(window.CurrentStep == SetupWindow.Step.Done && window.HeadingText == "All set" && File.Exists(Path.Combine(window.InstalledFolder, "DegenHub.App.exe")) &&
                install.ExistingFolder() == window.InstalledFolder && File.Exists(install.StartMenuShortcut), "Setup installs, registers and adds a Start menu shortcut, then shows All set");
            check(window.DoneText.Contains("review of the apps you picked", StringComparison.Ordinal) && window.LogText.Contains("is ready", StringComparison.Ordinal), "Setup tells the user DegenHub opens a review of the picked apps");
            window.Close(); Settle();
            var update = new SetupWindow(install, Path.Combine(temp, "unused"), () => File.OpenRead(zip), launchAllowed: false);
            update.Show(); Settle();
            check(update.HeadingText.StartsWith("Update DegenHub", StringComparison.Ordinal), "Setup recognises an existing install and offers to update it");
            update.Close(); Settle();
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(TestRoot, false);
            try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    private static void Reject(Action action, Action<bool, string> check, string message)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { check(true, message); return; }
        check(false, message);
    }
}
