using System.Diagnostics;
using System.Globalization;
using DegenHub.Infrastructure;
namespace DegenHub.App;

/// <summary>Handles the arguments an updated DegenHub receives from the copy that installed it, and interrupted installs.</summary>
public static class SelfUpdateRestart
{
    public const string AfterUpdate = "--after-update";
    public const string PreviousVersion = "--previous-version";
    /// <summary>The version the app was updated from, shown once after the restart.</summary>
    public static string? UpdatedFrom { get; private set; }
    /// <summary>Set when startup found an unfinished install and put the previous files back.</summary>
    public static string? RecoveryMessage { get; private set; }
    /// <summary>Removes restart arguments, waits for the previous process to exit and clears swap leftovers.</summary>
    public static string[] Consume(string[] args)
    {
        if (args.Length != 4 || args[0] != AfterUpdate || args[2] != PreviousVersion) return args;
        if (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var processId) ||
            !DegenHub.Core.AppVersion.TryParse(args[3], out _))
            throw new InvalidDataException("Invalid update restart request.");
        try
        {
            using var previous = Process.GetProcessById(processId);
            previous.WaitForExit(TimeSpan.FromSeconds(15));
        }
        catch (ArgumentException) { } // Already exited.
        catch (InvalidOperationException) { }
        // Unidentified rollback/trash files are intentionally preserved.
        UpdatedFrom = args[3];
        return [];
    }
    /// <summary>
    /// Runs before any UI loads. If a previous install stopped part-way (crash, power loss), the folder may hold a mix
    /// of old and new files, so the journaled originals are put back first. An install that is still running in another
    /// process (an in-app update or DegenHub-Setup) holds the install lock, and is left alone.
    /// </summary>
    public static bool RecoverInterruptedInstall()
    {
        try
        {
            if (SelfUpdateInstaller.RecoverInterruptedInstall(AppContext.BaseDirectory) is { } restored)
                RecoveryMessage = "An unfinished DegenHub update was found and version " + restored + " was restored.";
            return !SelfUpdateInstaller.HasInterruptedInstall(AppContext.BaseDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        { RecoveryMessage = "An unfinished DegenHub update could not be fully rolled back: " + ex.Message; return false; }
    }
}
