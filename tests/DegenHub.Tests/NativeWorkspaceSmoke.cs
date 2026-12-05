using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using DegenHub.App;
using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

/// <summary>Opt-in real Win32 window smoke. Invisible fixture windows never use the user's preferences or apps.</summary>
internal static class NativeWorkspaceSmoke
{
    public static int Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-NativeWorkspace-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new WorkspaceStore(root);
            store.SaveAsync(new() { Page = "Installed", Filter = "Detected", Window = new(100000, -100000, 1024, 700) }, default).GetAwaiter().GetResult();
            AppBuilder.Configure<DegenHub.App.App>().UsePlatformDetect().WithInterFont().SetupWithoutStarting();
            MainViewModel Model() => WorkspaceUiChecks.Model(new WorkspaceUiChecks.PreferencesFixture());
            var firstModel = Model();
            MainWindow Make(MainViewModel model) => new(model, workspace: store) { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
            var first = Make(firstModel); MainWindow? second = null; MainViewModel? secondModel = null;
            int phase = 0; Exception? error = null; bool ticking = false;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += async (_, _) =>
            {
                if (ticking) return; ticking = true;
                try
                {
                    if (phase == 0 && firstModel.Page == "Installed")
                    {
                        if (first.TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero) throw new Exception("No native window handle.");
                        var screen = first.Screens.ScreenFromWindow(first) ?? throw new Exception("No display work area.");
                        if (!screen.WorkingArea.Contains(first.Position)) throw new Exception("Restored position is off screen.");
                        firstModel.Page = "Updates"; firstModel.Filter = "Updates"; firstModel.Sort = "Updates first"; firstModel.Search = "PRIVATE-NATIVE-FIXTURE";
                        first.Width = Math.Min(first.Width, 1000); first.Height = Math.Min(first.Height, 680);
                        first.RequestExit(); phase = 1;
                    }
                    else if (phase == 1 && !first.IsVisible)
                    {
                        var state = await store.LoadAsync(deadline.Token);
                        if (state?.Page != "Updates" || state.Window is null || File.ReadAllText(Path.Combine(root, "workspace.json")).Contains("PRIVATE-NATIVE-FIXTURE")) throw new Exception("Native close did not persist isolated view state safely.");
                        secondModel = Model(); second = Make(secondModel); second.Show(); phase = 2;
                    }
                    else if (phase == 2 && secondModel?.Page == "Updates")
                    {
                        if (secondModel.Search.Length != 0 || secondModel.Filter != "Updates" || secondModel.Sort != "Updates first") throw new Exception("Native reopen did not restore the intended view.");
                        second!.RequestExit(); phase = 3;
                    }
                    else if (phase == 3 && !second!.IsVisible) { timer.Stop(); deadline.Cancel(); }
                }
                catch (Exception ex) { error = ex; timer.Stop(); deadline.Cancel(); }
                finally { ticking = false; }
            };
            first.Show(); timer.Start();
            try { Dispatcher.UIThread.MainLoop(deadline.Token); } catch (OperationCanceledException) { }
            timer.Stop();
            if (error is not null) throw error;
            if (phase != 3 || second?.IsVisible != false) throw new TimeoutException("Native workspace smoke did not complete.");
            Console.WriteLine("PASS: native Win32 workspace smoke: removed-monitor recovery, normal close/reopen, view persistence and search exclusion. Invisible fixture windows; no real user settings or installations changed.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("Native workspace smoke failed: " + ex.GetType().Name + ": " + ex.Message); return 1; }
        finally
        {
            foreach (var path in Directory.EnumerateFiles(root)) { try { File.Delete(path); } catch (IOException) { } }
            try { Directory.Delete(root); } catch (IOException) { }
        }
    }
}
