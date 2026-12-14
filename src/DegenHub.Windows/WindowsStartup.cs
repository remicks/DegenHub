using Microsoft.Win32;

namespace DegenHub.Windows;

public interface IWindowsStartup
{
    bool Read();
    void Save(bool enabled);
}

/// <summary>The current user's Run entry is changed only on explicit Apply or uninstall of its owning copy.</summary>
public sealed class WindowsStartup(string executable) : IWindowsStartup
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string EntryName = "DegenHub";
    public const string SignInArgument = "--windows-startup";
    public const string ManualTrayArgument = "--tray";
    public static bool IsManualTrayLaunch(IReadOnlyList<string> args) => args.Count == 1 && args[0] == ManualTrayArgument;
    public static bool IsSignInLaunch(IReadOnlyList<string> args) => args.Count == 1 && args[0] == SignInArgument;

    public static string Command(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Any(char.IsControl) || path.Contains('"') ||
            !string.Equals(Path.GetFileName(path), HubInstallation.ExecutableName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Startup requires a local DegenHub executable.");
        return $"\"{Path.GetFullPath(path)}\" {SignInArgument}";
    }

    public bool Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        var value = key?.GetValue(EntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null) return false;
        if (Matches(value)) return true;
        throw new InvalidOperationException("Another DegenHub copy owns the Windows startup entry. Change it in that copy or Windows Startup Apps.");
    }

    public void Save(bool enabled)
    {
        if (!enabled)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true);
            RemoveOwned(existing);
            return;
        }
        var command = Command(executable);
        var registered = new HubInstallation().ExistingFolder();
        if (registered is null || !string.Equals(Path.Combine(registered, HubInstallation.ExecutableName), executable, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run DegenHub Setup before enabling Start with Windows. Portable copies are not registered.");
        RequireUsable(executable, command);
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        var value = key.GetValue(EntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is not null && !Matches(value))
            throw new InvalidOperationException("Another DegenHub copy owns the Windows startup entry.");
        key.SetValue(EntryName, command, RegistryValueKind.String);
    }

    private static void RequireUsable(string executable, string command)
    {
        if (command.Length > 260 || executable.StartsWith(@"\\", StringComparison.Ordinal) ||
            new DriveInfo(Path.GetPathRoot(executable)!).DriveType == DriveType.Network || !File.Exists(executable))
            throw new InvalidOperationException("Choose an installed DegenHub copy in a short local path for Windows startup.");
    }

    public static void RelocateOwnedEntry(string previousExecutable, string newExecutable)
    {
        if (string.Equals(previousExecutable, newExecutable, StringComparison.OrdinalIgnoreCase)) return;
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true);
        if (key is null) return;
        var value = key.GetValue(EntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        var previous = new WindowsStartup(previousExecutable);
        if (!previous.Matches(value)) return;
        var command = Command(newExecutable);
        RequireUsable(newExecutable, command);
        key.SetValue(EntryName, command, RegistryValueKind.String);
    }

    private bool Matches(object? value) =>
        value is string text && string.Equals(text, Command(executable), StringComparison.OrdinalIgnoreCase);

    private void RemoveOwned(RegistryKey? key)
    {
        var value = key?.GetValue(EntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (Matches(value)) key!.DeleteValue(EntryName, throwOnMissingValue: false);
    }
}
