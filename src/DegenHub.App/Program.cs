using Avalonia;
using DegenHub.Windows;
namespace DegenHub.App;
internal static class Program
{
    internal static HubInstance? Instance { get; private set; }
    internal static bool StartInTray { get; private set; }
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--beta-smoke-test")
        {
            try
            {
                using var bitmap = new SkiaSharp.SKBitmap(1, 1);
                return bitmap.Width == 1 && DegenHub.Core.BuiltInCatalog.Applications.Count == 3 && !DegenHub.Core.ExecutionPolicy.CanExecutePackage ? 0 : 1;
            }
            catch { return 1; }
        }
        if (!SelfUpdateRestart.RecoverInterruptedInstall()) { StartupMessage.Show("DegenHub recovery is uncertain. No new update or uninstall was started. Keep the rollback files and use the original installer after review."); return 4; }
        if (args.Length is 1 or 2 && args[0] == "--uninstall" && (args.Length == 1 || args[1] == "--quiet")) return HubUninstall.Run(quiet: args.Length == 2);
        bool signIn = WindowsStartup.IsSignInLaunch(args);
        bool manualTray = WindowsStartup.IsManualTrayLaunch(args);
        StartInTray = manualTray;
        try { args = signIn || manualTray ? [] : SelfUpdateRestart.Consume(args); DegenHub.Core.SetupAppRequest.ParseArguments(args); }
        catch (InvalidDataException) { return 2; }
        try
        {
            using var instance = HubInstance.TryCreate(HubInstance.InstanceName);
            if (instance is null)
            {
                if (!signIn && !manualTray) HubInstance.ForwardAsync(HubInstance.InstanceName, args, CancellationToken.None).GetAwaiter().GetResult();
                return 0;
            }
            Instance = instance;
            try { BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); return 0; }
            finally { Instance = null; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or System.Security.SecurityException)
        {
            StartupMessage.Show("DegenHub could not contact or start its window. If another copy is running, reopen it from the tray or close it and try again. Use the same Windows account and permission level. A startup handoff never launches an installer directly.");
            return 3;
        }
    }
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
