using System.Diagnostics;
using System.Globalization;
using DegenHub.Infrastructure;
namespace DegenHub.App;

/// <summary>Handles the arguments an updated DegenHub receives from the copy that installed it.</summary>
public static class SelfUpdateRestart
{
    public const string AfterUpdate = "--after-update";
    public const string PreviousVersion = "--previous-version";
    /// <summary>The version the app was updated from, shown once after the restart.</summary>
    public static string? UpdatedFrom { get; private set; }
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
        SelfUpdateInstaller.CleanTrash(AppContext.BaseDirectory);
        UpdatedFrom = args[3];
        return [];
    }
}
