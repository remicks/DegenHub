using System.Reflection;
using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;
using DegenHub.Windows;
namespace DegenHub.Tests;

internal static class AuditRegressionChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var directory = Path.Combine(Path.GetTempPath(), "DegenHub-Regression-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var firstStore = new PreferencesStore(directory); var secondStore = new PreferencesStore(directory);
            var first = new MainViewModel(new Inventory(true), new Releases(), firstStore);
            var second = new MainViewModel(new Inventory(true), new Releases(), secondStore);
            await first.InitializeAsync(default); await second.InitializeAsync(default);
            first.Theme = "Forest Mist"; await first.SaveCommand.ExecuteAsync(null);
            second.BodyFont = "Poppins"; await second.CheckCommand.ExecuteAsync(null);
            await second.SetSkippedReleaseAsync(second.Applications[0], false);
            var current = (await firstStore.LoadAsync(default)).Value;
            check(current.Theme == "Forest Mist" && current.SkippedReleases.ContainsKey("rmpcs"), "A stale window saves a skip without overwriting another window's theme");
            check(second.Theme == "Forest Mist" && second.BodyFont == "Poppins" && second.IsDirty && current.BodyFont != "Poppins", "Rebasing adopts external settings while preserving unsaved local preview");
            await second.SaveCommand.ExecuteAsync(null);
            current = (await firstStore.LoadAsync(default)).Value;
            check(current.Theme == "Forest Mist" && current.BodyFont == "Poppins" && !second.IsDirty, "Saving a rebased preview preserves both windows' explicit edits");
            second.Accent = "#BAD";
            await second.SetSkippedReleaseAsync(second.Applications[0], true);
            check(second.Accent == "#BAD" && second.IsDirty && !(await firstStore.LoadAsync(default)).Value.SkippedReleases.ContainsKey("rmpcs"), "A separately saved skip change preserves incomplete color preview without persisting it");
            second.DiscardCommand.Execute(null); await second.CheckCommand.ExecuteAsync(null);
            await second.SetSkippedReleaseAsync(second.Applications[0], false);
            current = (await firstStore.LoadAsync(default)).Value;
            var baseline = current;
            await Task.WhenAll(firstStore.UpdateAsync(baseline, baseline with { Channels = new() { ["lootdrop"] = ReleaseChannel.Beta } }, default),
                secondStore.UpdateAsync(baseline, baseline with { AcknowledgedUpdates = new() { ["rmpcs"] = "1.0.0" } }, default));
            current = (await firstStore.LoadAsync(default)).Value;
            check(current.Channels.GetValueOrDefault("lootdrop") == ReleaseChannel.Beta && current.AcknowledgedUpdates.ContainsKey("rmpcs") && current.SkippedReleases.ContainsKey("rmpcs"), "Independent store instances merge concurrent dictionary edits without losing unrelated preferences");
            var merged = PreferenceChanges.Merge(current, current with { SkippedReleases = new() }, current with { AcknowledgedUpdates = new() { ["lootdrop"] = "2.0.0" } });
            check(merged.SkippedReleases.Count == 0 && merged.AcknowledgedUpdates.ContainsKey("lootdrop"), "An explicit skip deletion preserves another window's notification records");
            using (var held = new FileStream(Path.Combine(directory, "settings.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100)))
            {
                try { await firstStore.UpdateAsync(current, current with { TextSize = 18 }, cancellation.Token); check(false, "Locked preference save"); }
                catch (OperationCanceledException) { check(true, "Waiting for another preference writer is cancellable"); }
            }
            var target = Path.Combine(directory, "settings.json"); await File.WriteAllTextAsync(target, "{broken");
            try { await firstStore.UpdateAsync(current, current with { TextSize = 18 }, default); check(false, "Corrupt preferences mutation"); }
            catch (InvalidDataException) { check(await File.ReadAllTextAsync(target) == "{broken", "A mutation preserves malformed on-disk preferences instead of overwriting them"); }
        }
        finally { foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file); Directory.Delete(directory); }

        var add = typeof(WindowsInventory).GetMethod("Add", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var path in new[] { @"\\invalid.invalid\fixture", "//invalid.invalid/fixture", "relative", "" })
        {
            var records = new List<DetectedInstallation>();
            try { add.Invoke(null, [BuiltInCatalog.Applications[1], path, "Fixture", "Fixture", records, "1.0.0", null, null, false]); check(false, "Rejected registration"); }
            catch (TargetInvocationException error) when (error.InnerException is InvalidDataException)
            { check(records.Count == 0, "Unsupported registration paths raise a blocking inventory error rather than disappearing"); }
        }
        var releases = new Releases(); var model = new MainViewModel(new Inventory(false), releases, new MemoryStore());
        await model.InitializeAsync(default);
        int appearanceChanges = 0; model.AppearanceChanged += () => appearanceChanges++;
        model.TrayEnabled = true; model.AutomaticAppUpdateChecks = true; model.AppCheckIntervalHours = 12; model.AutomaticSelfUpdateChecks = true;
        check(appearanceChanges == 0 && model.IsDirty, "Nonvisual preference edits mark dirty without rebuilding appearance");
        model.Theme = "Forest Mist"; check(appearanceChanges > 0, "Visual theme previews still notify appearance changes");
        var availability = await model.CheckSetupAvailabilityAsync([new("lootdrop", ReleaseChannel.Stable), new("rustyllama", ReleaseChannel.Stable)], default);
        check(!availability[0].Available && availability[0].Message.Contains("Choose Beta explicitly") && availability[1].Available, "Setup preflight identifies a beta-only app while preserving the available app's result");
        check(model.Applications.All(a => a.Channel == ReleaseChannel.Stable), "Availability checks never change selected channels or save preferences");
        availability = await model.CheckSetupAvailabilityAsync([new("lootdrop", ReleaseChannel.Beta)], default);
        check(availability.Single().Available, "An explicitly selected Beta channel can proceed to plan review");
        releases.Fail = true;
        availability = await model.CheckSetupAvailabilityAsync([new("lootdrop", ReleaseChannel.Stable)], default);
        check(!availability.Single().Available && availability.Single().Message.Contains("could not be verified"), "Offline channel checks remain distinct from confirmed missing releases");
        releases.Fail = false; releases.Invalid = true;
        availability = await model.CheckSetupAvailabilityAsync([new("lootdrop", ReleaseChannel.Beta)], default);
        check(!availability.Single().Available, "Preflight rejects invalid package metadata without weakening package policy");
    }
    private sealed class Inventory(bool installed) : IInstallationInventory
    { public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult(installed ? [new("rmpcs", "0.1.0", @"C:\fixture\RMPCS.exe", "Fixture", "Fixture")] : [], [])); }
    private sealed class MemoryStore : IPreferencesStore
    {
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((new Preferences(), (string?)null));
        public Task SaveAsync(Preferences value, CancellationToken token) => Task.CompletedTask;
    }
    private sealed class Releases : IReleaseDiscovery
    {
        public bool Fail, Invalid;
        public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token)
        {
            if (Fail) throw new HttpRequestException("Fixture offline");
            if (app.Id == "lootdrop" && channel == ReleaseChannel.Stable) return Task.FromResult(new ReleaseResult(null, "No stable release"));
            AppVersion.TryParse("1.0.0", out var version); var name = PackagePolicy.InstallerName(app, version!);
            return Task.FromResult(new ReleaseResult(new("v1.0.0", version!, channel == ReleaseChannel.Beta, DateTimeOffset.UnixEpoch, 1, "Fixture",
                new(name, Invalid ? "https://invalid.invalid/file" : $"https://github.com/{app.Repository}/releases/download/v1.0.0/{name}", 1, new string('a', 64))), "Fixture"));
        }
    }
}
