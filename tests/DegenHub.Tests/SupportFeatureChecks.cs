using System.Text;
using System.Text.Json;
using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

internal static class SupportFeatureChecks
{
    private const string Private = "PRIVATE-USERNAME-TOKEN-PATH";
    public static async Task RunAsync(Action<bool, string> check)
    {
        var baseline = (new Preferences { TrayEnabled = true, CloseToTray = true, AutomaticAppUpdateChecks = true,
            Channels = new() { ["lootdrop"] = ReleaseChannel.Beta }, SkippedReleases = new() { ["rmpcs"] = "1.0.0" } }).Validate();
        var profile = AppearanceProfile.From((baseline with { Theme = "Forest Mist", BodyFont = "Poppins", TextSize = 20, SidebarSide = "Right" }).Validate());
        var bytes = AppearanceProfileFormat.Export(profile);
        var imported = AppearanceProfileFormat.Import(bytes);
        var applied = imported.ApplyTo(baseline);
        check(applied.Theme == "Forest Mist" && applied.BodyFont == "Poppins" && applied.TextSize == 20 && applied.SidebarSide == "Right", "Appearance profiles round-trip palette, fonts, text and navigation choices");
        check(applied.CloseToTray && applied.AutomaticAppUpdateChecks && applied.Channels["lootdrop"] == ReleaseChannel.Beta && applied.SkippedReleases["rmpcs"] == "1.0.0", "Profile application preserves app channels, skips, scheduling and tray behavior");
        var json = Encoding.UTF8.GetString(bytes);
        check(!json.Contains("Channels") && !json.Contains("SkippedReleases") && !json.Contains("TrayEnabled") && !json.Contains("Automatic"), "Exported profiles contain only appearance fields");
        check(AppearanceProfileFormat.Import(Encoding.UTF8.GetBytes("{\"Theme\":\"Dark\",\"ThemeMode\":\"Light\",\"Accent\":\"#aabbcc\"}")).ThemeMode == "Dark",
            "Profile review uses normalized appearance values that match the actual preview");
        foreach (var invalid in new[] { "{\"SchemaVersion\":2}", "{\"Theme\":\"unknown\"}", "{\"BodyFont\":\"https://invalid.invalid/font.ttf\"}",
            "{\"Accent\":\"#XYZ123\"}", "{\"TextSize\":100}", "{\"Channels\":{}}", "{\"Theme\":\"Forest Mist\",\"Theme\":\"Light\"}", "null", "[]", "{\"Theme\":null}" })
        {
            try { AppearanceProfileFormat.Import(Encoding.UTF8.GetBytes(invalid)); check(false, "Invalid imported profile"); }
            catch (InvalidDataException) { check(true, "Profiles reject unsupported schemas, unknown fields, duplicate fields and invalid appearance values"); }
        }
        try { AppearanceProfileFormat.Import(new byte[AppearanceProfileFormat.MaximumBytes + 1]); check(false, "Oversized profile"); }
        catch (InvalidDataException) { check(true, "Profile parser enforces a bounded input size"); }

        var store = new Store(baseline); var manager = new Manager(); var inventory = new Inventory();
        var model = new MainViewModel(inventory, new Releases(), store, management: manager); await model.InitializeAsync(default);
        model.PreviewAppearanceProfile(imported);
        check(model.IsDirty && model.Theme == "Forest Mist" && store.Writes == 0 && model.SavedCloseToTray, "Import changes preview without saving or changing runtime tray authorization");
        model.DiscardCommand.Execute(null);
        check(model.Theme == baseline.Theme && !model.IsDirty && model.Applications[1].Channel == ReleaseChannel.Beta, "Discard restores saved appearance without disturbing existing channel choices");
        var app = model.Applications[0];
        await model.CheckRepairReadinessAsync(app);
        check(app.RepairReadiness.StartsWith("Exact-version installer available") && manager.Executions == 0 && !model.OperationBusy, "Repair readiness checks the exact version without downloading, running or recording an operation");
        manager.WrongVersion = true; await model.CheckRepairReadinessAsync(app);
        check(app.RepairReadiness.Contains("exact installed version") && manager.Executions == 0, "Repair readiness refuses a substitute newer installer");
        manager.WrongVersion = false; manager.Wait = true; var pending = model.CheckRepairReadinessAsync(app);
        model.CancelCommand.Execute(null); await pending;
        check(app.RepairReadiness.Contains("cancelled") && !model.OperationBusy && manager.Executions == 0, "A read-only repair check can be cancelled and releases operation state");
        inventory.Warn = true; await model.ScanCommand.ExecuteAsync(null);
        check(!model.InventoryComplete && model.Applications.All(a => !a.CanManage && a.HealthSummary.Contains("incomplete")), "Incomplete inventory is visible and disables primary management across app cards");
        inventory.Warn = false; await model.ScanCommand.ExecuteAsync(null);
        check(model.InventoryComplete && model.Applications.All(a => a.CanManage), "A successful fresh scan clears incomplete-inventory state");
        app.Installations = [new("rmpcs", "1.0.0", Private, Private, Private), new("rmpcs", "1.0.0", Private, Private, Private)];
        check(!app.CanManage && app.HealthSummary.Contains("Multiple"), "Ambiguous registrations are explained before management");
        app.Installations = [new("rmpcs", Private, Private, Private, Private, Uninstaller: Private, ExecutablePresent: false)];
        var now = DateTimeOffset.UtcNow;
        model.OperationHistory.Add(new(Guid.NewGuid(), "rmpcs", AppAction.Repair, Private, "1.0.0", now, now, OperationStage.Failed, Private, 123));
        model.Status = model.OperationStatus = Private;
        var report = model.BuildDiagnosticReport(); using var document = JsonDocument.Parse(report);
        check(!report.Contains(Private) && !report.Contains("Uninstaller") && !report.Contains("NativeFileName") && !report.Contains("Evidence"), "Diagnostic allowlist excludes paths, usernames, arbitrary versions, raw errors and native file names");
        check(document.RootElement.GetProperty("Apps").GetArrayLength() == 3 && document.RootElement.GetProperty("Operations")[0].GetProperty("ExitCode").GetInt32() == 123,
            "Diagnostic export retains useful app and operation outcome information");
        check(Encoding.UTF8.GetByteCount(report) < 65536 && !document.RootElement.GetProperty("UnattendedExecutionEnabled").GetBoolean(), "Diagnostic export remains bounded and accurately reports unsigned-beta execution policy");
    }
    private sealed class Store(Preferences baseline) : IPreferencesStore
    {
        public int Writes;
        public Task<(Preferences Value, string? Warning)> LoadAsync(CancellationToken token) => Task.FromResult((baseline, (string?)null));
        public Task SaveAsync(Preferences value, CancellationToken token) { Writes++; return Task.CompletedTask; }
    }
    private sealed class Inventory : IInstallationInventory
    {
        public bool Warn;
        public Task<InventoryResult> ScanAsync(CancellationToken token) => Task.FromResult(new InventoryResult(
            [new("rmpcs", "1.0.0", @"C:\fixture\RMPCS.exe", "Fixture", "Fixture")], Warn ? ["Fixture rejected registration"] : []));
    }
    private sealed class Releases : IReleaseDiscovery
    { public Task<ReleaseResult> FindAsync(AppDefinition app, ReleaseChannel channel, CancellationToken token) => Task.FromResult(new ReleaseResult(null, "Fixture")); }
    private sealed class Manager : IAppManagement
    {
        public int Executions; public bool WrongVersion, Wait;
        public async Task<ManagementPlan> PrepareAsync(AppDefinition app, AppAction action, ReleaseChannel channel, IProgress<ManagementProgress> progress, CancellationToken token)
        {
            if (Wait) await Task.Delay(Timeout.Infinite, token);
            var number = WrongVersion ? "2.0.0" : "1.0.0"; AppVersion.TryParse(number, out var version); var name = PackagePolicy.InstallerName(app, version!);
            return new(app, action, new(app.Id, "1.0.0", @"C:\fixture\RMPCS.exe", "Fixture", "Fixture"),
                new("v" + number, version!, false, DateTimeOffset.UnixEpoch, 1, "Fixture", new(name, $"https://github.com/{app.Repository}/releases/download/v{number}/{name}", 1, new string('a', 64))), "Fixture");
        }
        public Task<ManagementResult> ExecuteAsync(ManagementPlan plan, IManagementConsent consent, IProgress<ManagementProgress> progress, CancellationToken token)
        { Executions++; throw new InvalidOperationException("Readiness checks must never execute."); }
    }
}
