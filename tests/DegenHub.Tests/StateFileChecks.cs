using DegenHub.App.ViewModels;
using DegenHub.Core;
using DegenHub.Infrastructure;
namespace DegenHub.Tests;

/// <summary>Unreadable saved files stay in place until the user sets them aside; a readable file is never reset.</summary>
internal static class StateFileChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "DegenHub-statefiles-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var preferences = new PreferencesStore(root);
            var history = new OperationHistoryStore(root);
            var stable = UpdateCheckpointStore.ForStable(root); var beta = UpdateCheckpointStore.ForBeta(root);
            var recovery = new StateFileRecovery(preferences, history, stable, beta);
            check(await recovery.SetAsideAsync(StateFile.Settings, default) is null && await recovery.SetAsideAsync(StateFile.OperationHistory, default) is null &&
                await recovery.SetAsideAsync(StateFile.UpdateCheckpoint, default) is null, "Setting aside missing files changes nothing");

            // Settings
            var settings = Path.Combine(root, "settings.json");
            await preferences.SaveAsync(new Preferences { Accent = "#123ABC" }, default);
            var good = await File.ReadAllTextAsync(settings);
            check(await recovery.SetAsideAsync(StateFile.Settings, default) is null && await File.ReadAllTextAsync(settings) == good, "Readable settings are never set aside");
            await File.WriteAllTextAsync(settings, "{broken");
            try { await preferences.UpdateAsync(new Preferences(), new Preferences { Accent = "#000000" }, default); check(false, "Save over corrupt settings"); }
            catch (InvalidDataException ex) { check(UnreadableState.Of(ex) == StateFile.Settings && await File.ReadAllTextAsync(settings) == "{broken", "Saving over unreadable settings fails closed and names the file"); }
            var kept = await recovery.SetAsideAsync(StateFile.Settings, default);
            check(kept is not null && kept.StartsWith("settings.json.corrupt-", StringComparison.Ordinal) && !File.Exists(settings) &&
                await File.ReadAllTextAsync(Path.Combine(root, kept)) == "{broken", "Unreadable settings are renamed and kept, not deleted");
            var reloaded = await preferences.LoadAsync(default);
            await preferences.UpdateAsync(reloaded.Value, reloaded.Value with { Accent = "#ABCDEF" }, default);
            check(reloaded.Warning is null && (await preferences.LoadAsync(default)).Value.Accent == "#ABCDEF", "Preferences save again after the bad file is set aside");

            // Operation history
            var operations = Path.Combine(root, "operations.json");
            await File.WriteAllTextAsync(operations, "{\"SchemaVersion\":9,\"Entries\":[]}");
            try { await history.ReadAsync(default); check(false, "Corrupt history read"); }
            catch (InvalidDataException ex) { check(UnreadableState.Of(ex) == StateFile.OperationHistory, "Unreadable history is reported as such and still blocks"); }
            using (history.AcquireOperationLease())
            {
                try { await recovery.SetAsideAsync(StateFile.OperationHistory, default); check(false, "Set aside during an operation"); }
                catch (IOException) { check(File.Exists(operations), "History is not set aside while an operation is running"); }
            }
            kept = await recovery.SetAsideAsync(StateFile.OperationHistory, default);
            check(kept is not null && kept.StartsWith("operations.json.corrupt-", StringComparison.Ordinal) && (await history.ReadAsync(default)).Count == 0, "Unreadable history is set aside and a new history starts");
            var now = DateTimeOffset.UtcNow;
            await history.SaveAsync(new OperationEntry(Guid.NewGuid(), "rustyllama", AppAction.Install, null, "1.0.0", now, now, OperationStage.Preparing), default);
            check(await recovery.SetAsideAsync(StateFile.OperationHistory, default) is null && (await history.ReadAsync(default)).Count == 1, "Readable history is never set aside");

            // Update checkpoints: Beta reads the legacy file until it has its own.
            var legacy = Path.Combine(root, UpdateCheckpointStore.LegacyFile);
            await File.WriteAllTextAsync(legacy, "{broken");
            try { await beta.LoadAsync(default); check(false, "Corrupt checkpoint load"); }
            catch (InvalidDataException ex) { check(UnreadableState.Of(ex) == StateFile.UpdateCheckpoint, "Unreadable checkpoint is reported and not reset automatically"); }
            await stable.SaveAsync(new UpdateCheckpoint(7, new string('a', 64), now), default);
            kept = await recovery.SetAsideAsync(StateFile.UpdateCheckpoint, default);
            check(kept is not null && kept.StartsWith(UpdateCheckpointStore.LegacyFile + ".corrupt-", StringComparison.Ordinal) && !File.Exists(legacy) &&
                await beta.LoadAsync(default) is null && (await stable.LoadAsync(default))?.Sequence == 7, "Only the unreadable checkpoint is set aside; a valid one keeps its rollback protection");

            // The view model shows the way out only while a file is unreadable.
            var fake = new Recovery();
            var model = new MainViewModel(null!, null!, preferences) { StateFiles = fake };
            await File.WriteAllTextAsync(settings, "{broken");
            await model.SaveCommand.ExecuteAsync(null);
            check(model.SettingsUnreadable && model.SaveStatus.Contains("can't be read", StringComparison.Ordinal), "A failed save names the unreadable settings file instead of blaming the accent or folder");
            await model.SetAsideStateFileAsync(StateFile.Settings);
            check(!model.SettingsUnreadable && fake.Asked == StateFile.Settings && model.SaveStatus.Contains("settings.json.corrupt-x", StringComparison.Ordinal), "Setting settings aside reports the kept file name");
            model.CheckpointUnreadable = true; await model.SetAsideStateFileAsync(StateFile.UpdateCheckpoint);
            check(!model.CheckpointUnreadable && model.SelfUpdateStatus.Contains("kept as", StringComparison.Ordinal), "Resetting the checkpoint reports what was kept");
            model.StateFiles = null; await model.SetAsideStateFileAsync(StateFile.Settings);
            check(model.SaveStatus.Contains("unavailable", StringComparison.Ordinal), "Without recovery wiring nothing is touched");
        }
        finally { Directory.Delete(root, true); }
    }
    private sealed class Recovery : IStateFileRecovery
    {
        public StateFile? Asked;
        public Task<string?> SetAsideAsync(StateFile file, CancellationToken token) { Asked = file; return Task.FromResult<string?>(file == StateFile.Settings ? "settings.json.corrupt-x" : "update-checkpoint.json.corrupt-x"); }
    }
}
