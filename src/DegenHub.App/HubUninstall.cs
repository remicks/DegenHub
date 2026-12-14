using System.Runtime.InteropServices;
using DegenHub.Windows;
namespace DegenHub.App;

/// <summary>"DegenHub.App.exe --uninstall [--quiet]", the command Windows Installed apps runs for an install made by DegenHub-Setup.</summary>
internal static class HubUninstall
{
    private const uint YesNo = 0x4, Information = 0x40, Warning = 0x30, Error = 0x10, DefaultSecond = 0x100;
    public static int Run(bool quiet)
    {
        var folder = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
        if (System.Text.RegularExpressions.Regex.IsMatch(folder + Path.DirectorySeparatorChar, @"[\\/]bin[\\/](Debug|Release)[\\/]", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        { if (!quiet) Show("This is a development build of DegenHub. There is nothing to uninstall.", Information); return 1; }
        // Another copy holding the single-instance lock means DegenHub is still open.
        using (var instance = HubInstance.TryCreate(HubInstance.InstanceName))
            if (instance is null)
            { if (!quiet) Show("DegenHub is still open. Choose Exit from its tray menu, then uninstall again.", Information); return 1; }
        if (!quiet && Show("Uninstall DegenHub from " + folder + "?\n\nYour Rusty's PC Toolkit, LootDrop and RustyLlama installs stay installed. DegenHub's settings and history in " +
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DegenHub") + " are kept.", YesNo | Warning | DefaultSecond) != 6) return 1;
        try
        {
            new WindowsStartup(Path.Combine(folder, HubInstallation.ExecutableName)).Save(false);
            new HubInstallation().Uninstall(folder, HubInstallation.TrashFolderFor(folder));
            if (!quiet) Show("DegenHub was uninstalled.", Information);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            if (!quiet) Show("DegenHub could not be fully uninstalled: " + ex.Message + "\n\nIts entry stays in Installed apps so you can try again.", Error);
            return 1;
        }
    }
    private static int Show(string message, uint type) => MessageBoxW(IntPtr.Zero, message, "Uninstall DegenHub", type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr owner, string message, string caption, uint type);
}
