using System.Text;
using System.Text.Json;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

internal static class WorkspaceChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var screens = new DisplayWorkArea[] { new(0, 0, 1920, 1040, 1), new(-2560, 0, 2560, 1400, 1.5) };
        var moved = WorkspaceState.Fit(new(10000, -10000, 1400, 900, 2, true), screens);
        check(moved.X >= 0 && moved.Y >= 0 && moved.X + moved.Width * moved.Scale <= 1920 && moved.Y + moved.Height * moved.Scale <= 1040 && moved.Maximized,
            "Removed-monitor placement returns fully on screen while retaining maximized intent");
        var left = WorkspaceState.Fit(new(-2200, 50, 1200, 800, 1.5), screens);
        check(left.X < 0 && left.Scale == 1.5 && left.X + left.Width * left.Scale <= 0, "Mixed-DPI placement uses the overlapping monitor including negative coordinates");
        var small = WorkspaceState.Fit(new(2000, 2000, 2000, 1200), [new(0, 0, 960, 640, 2)]);
        check(small.Width < 800 && small.Height < 560 && small.Width * small.Scale <= 960 && small.Height * small.Scale <= 640,
            "Small high-DPI work areas clamp dimensions without enforcing an off-screen minimum");
        foreach (var state in new[] { new WorkspaceState { Page = "arbitrary" }, new() { Filter = "bad" }, new() { Sort = "bad" }, new() { SchemaVersion = 2 },
            new() { Window = new(0, 0, double.NaN, 800) }, new() { Window = new(0, 0, 800, double.PositiveInfinity) }, new() { Window = new(0, 0, 800, 600, 0) } })
        {
            try { state.Validate(); check(false, "Invalid workspace"); }
            catch (InvalidDataException) { check(true, "Workspace accepts only bounded geometry and supported view choices"); }
        }
        var root = Path.Combine(Path.GetTempPath(), "DegenHub-Workspace-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var store = new WorkspaceStore(root); check(await store.LoadAsync(default) is null, "Missing workspace data leaves the default window and view intact");
            var state = new WorkspaceState { Window = new(-1800, 20, 1000, 700, 1.5, true), Page = "Installed", Filter = "Detected", Sort = "Updates first" };
            await store.SaveAsync(state, default); check(await store.LoadAsync(default) == state, "Workspace geometry and view state round-trip separately from preferences");
            var path = Path.Combine(root, "workspace.json"); var text = await File.ReadAllTextAsync(path);
            check(!text.Contains("Search") && !text.Contains("Channels") && !text.Contains("Theme") && !text.Contains("Trust"), "Workspace persistence excludes search text, app settings and execution authority");
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                try { await store.SaveAsync(state with { Page = "Settings" }, cancel.Token); check(false, "Cancelled workspace save"); }
                catch (OperationCanceledException) { check(await File.ReadAllTextAsync(path) == text, "Cancelled workspace persistence preserves the previous state"); }
            }
            foreach (var invalid in new[] { "{broken", "{\"Page\":\"Home\",\"Page\":\"Settings\"}", "{\"Search\":\"private\"}", "{\"Window\":{\"X\":0,\"Y\":0,\"Width\":0,\"Height\":800}}", new string('x', WorkspaceStore.MaximumBytes + 1) })
            {
                await File.WriteAllTextAsync(path, invalid);
                try { await store.LoadAsync(default); check(false, "Invalid saved workspace"); }
                catch (InvalidDataException) { check(await File.ReadAllTextAsync(path) == invalid, "Malformed, oversized or unknown workspace fields are rejected without destroying evidence"); }
            }
            await store.ClearAsync(default); check(!File.Exists(path), "Disabling remembered workspace clears only its state file");
            check(!Directory.EnumerateFiles(root, "*.tmp").Any(), "Workspace writes leave no temporary files after completion or cancellation");
        }
        finally { foreach (var file in Directory.EnumerateFiles(root)) File.Delete(file); Directory.Delete(root); }
        var prefs = new Preferences().Validate();
        var merged = PreferenceChanges.Merge(prefs, prefs with { RememberWorkspace = false }, prefs with { BodyFont = "Poppins" });
        check(!merged.RememberWorkspace && merged.BodyFont == "Poppins", "Remembering preference merges without replacing another window's appearance settings");
        check(!Encoding.UTF8.GetString(AppearanceProfileFormat.Export(AppearanceProfile.From(merged))).Contains("RememberWorkspace"), "Shared appearance profiles cannot change workspace persistence consent");
    }
}
