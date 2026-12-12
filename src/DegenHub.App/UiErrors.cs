using System.Globalization;
using Avalonia.Threading;
namespace DegenHub.App;

/// <summary>
/// Last-resort error handling. An error that no handler expected is written to errors.log in DegenHub's local data
/// folder and shown on the status line, and DegenHub keeps running, instead of the process ending without a word.
/// Event handlers start their async work through <see cref="Fire"/>, so their errors never escape an async void.
/// </summary>
public static class UiErrors
{
    public const string LogName = "errors.log";
    private const long MaximumLogBytes = 256 * 1024;
    private static readonly object Gate = new();
    private static string? folder;
    private static bool installed;
    /// <summary>Shows a short message to the user. Set once the window's view model exists.</summary>
    public static Action<string>? ShowStatus { get; set; }

    public static void Install(string logFolder)
    {
        folder = logFolder;
        if (installed) return; installed = true;
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            Log(e.Exception, "interface");
            if (IsFatal(e.Exception)) return;
            e.Handled = true; Report();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Log(ex, "process"); };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log(e.Exception, "background task"); e.SetObserved(); };
    }

    /// <summary>Runs an event handler's async work. Cancellation is quiet; any other error is logged and reported.</summary>
    public static async void Fire(Func<Task> work)
    {
        try { await work(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (!IsFatal(ex)) { Log(ex, "event"); Report(); }
    }

    public static bool IsFatal(Exception ex) => ex is OutOfMemoryException or AccessViolationException or System.Runtime.InteropServices.SEHException;

    private static void Report()
    {
        if (ShowStatus is not { } show) return;
        try { Dispatcher.UIThread.Post(() => show("Something went wrong and DegenHub kept running. The details were saved to " + LogName + " in DegenHub's local data folder.")); }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
    }

    /// <summary>Appends one entry; keeps one older file when the log grows past 256 KB. Never throws.</summary>
    public static void Log(Exception error, string source)
    {
        if (folder is null) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, LogName);
                if (File.Exists(path) && new FileInfo(path).Length > MaximumLogBytes) File.Move(path, Path.Combine(folder, "errors.old.log"), true);
                File.AppendAllText(path, DateTimeOffset.UtcNow.ToString("u", CultureInfo.InvariantCulture) + " [" + source + "] " + error + Environment.NewLine + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException) { }
    }
}
