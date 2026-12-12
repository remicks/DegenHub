using DegenHub.Core;

namespace DegenHub.Infrastructure;

/// <summary>
/// Sets an unreadable saved file aside when the user asks, so the blocked feature can start fresh. Each store checks
/// that the file really is unreadable first, so this never resets a file that still works.
/// </summary>
public sealed class StateFileRecovery(PreferencesStore preferences, OperationHistoryStore history, params UpdateCheckpointStore[] checkpoints) : IStateFileRecovery
{
    public async Task<string?> SetAsideAsync(StateFile file, CancellationToken token)
    {
        switch (file)
        {
            case StateFile.Settings: return await preferences.SetAsideAsync(token).ConfigureAwait(false);
            case StateFile.OperationHistory: return await history.SetAsideAsync(token).ConfigureAwait(false);
            case StateFile.UpdateCheckpoint:
                var names = new List<string>();
                foreach (var checkpoint in checkpoints)
                    if (await checkpoint.SetAsideAsync(token).ConfigureAwait(false) is { } name) names.Add(name);
                return names.Count == 0 ? null : string.Join(", ", names);
            default: throw new ArgumentOutOfRangeException(nameof(file));
        }
    }
}
