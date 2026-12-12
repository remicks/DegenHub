using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using DegenHub.Windows;
namespace DegenHub.Setup;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--smoke-test") return SmokeTest(args[1]);
        // One setup at a time: two copies installing into the same folder would race.
        using var single = new Mutex(true, @"Local\DegenHub-Setup", out var first);
        if (!first) { StartupMessage.Show("DegenHub setup is already open."); return 1; }
        AppBuilder.Configure<SetupApp>().UsePlatformDetect().WithInterFont().LogToTrace().StartWithClassicDesktopLifetime(args);
        return 0;
    }
    /// <summary>Release packaging check: the host starts, Skia loads, and the embedded package is byte-identical to the released ZIP.</summary>
    private static int SmokeTest(string zip)
    {
        try
        {
            using var bitmap = new SkiaSharp.SKBitmap(1, 1);
            using var embedded = SetupWindow.EmbeddedPayload();
            if (embedded is null || bitmap.Width != 1) return 1;
            using var copy = new MemoryStream(); embedded.CopyTo(copy);
            if (!System.Security.Cryptography.SHA256.HashData(copy.ToArray()).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(zip)))) return 1;
            copy.Position = 0;
            using var archive = new System.IO.Compression.ZipArchive(copy);
            return archive.GetEntry(HubInstallation.ExecutableName) is null ? 1 : 0;
        }
        catch { return 1; }
    }
}

public sealed class SetupApp : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://DegenHub.Setup/")) { Source = new Uri("avares://DegenHub.Setup/FamilyStyles.axaml") });
        SetupWindow.ApplyLook(this);
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new SetupWindow(new HubInstallation(), HubInstallation.DefaultFolder, SetupWindow.EmbeddedPayload, launchAllowed: true);
        base.OnFrameworkInitializationCompleted();
    }
}
