using Avalonia;
namespace DegenHub.App;
internal static class Program
{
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
        try { DegenHub.Core.SetupAppRequest.ParseArguments(args); }
        catch (InvalidDataException) { return 2; }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); return 0;
    }
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
