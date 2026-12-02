using System.Diagnostics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DegenHub.App;
using DegenHub.App.ViewModels;
namespace DegenHub.Tests;

internal static class NavigationBenchmark
{
    public static void Run(MainWindow window, MainViewModel model)
    {
        // A fixed synthetic headless navigation workload, not a real-desktop idle measurement.
        var sources = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Visit()
        {
            foreach (var page in MainViewModel.Pages)
            {
                model.Page = page; Dispatcher.UIThread.RunJobs(); Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
                foreach (var image in window.GetVisualDescendants().OfType<Image>())
                    if (image.Source is { } source) sources.Add(source);
            }
        }
        model.Search = ""; model.Filter = "All";
        Visit(); sources.Clear();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocations = GC.GetTotalAllocatedBytes(true);
        var clock = Stopwatch.StartNew(); var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        for (int cycle = 0; cycle < 20; cycle++) Visit();
        clock.Stop(); var cpuElapsed = Process.GetCurrentProcess().TotalProcessorTime - cpu;
        var report = new { workload = "20 cycles through nine pages after warm-up; headless fixture host", pages = 180,
            elapsedMilliseconds = clock.Elapsed.TotalMilliseconds, cpuMilliseconds = cpuElapsed.TotalMilliseconds,
            allocatedBytes = GC.GetTotalAllocatedBytes(true) - allocations, distinctImageSources = sources.Count,
            runtime = Environment.Version.ToString(), version = typeof(MainWindow).Assembly.GetName().Version?.ToString() };
        Directory.CreateDirectory("artifacts/performance");
        File.WriteAllText("artifacts/performance/navigation.json", JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("BENCHMARK: " + JsonSerializer.Serialize(report));
    }
}
