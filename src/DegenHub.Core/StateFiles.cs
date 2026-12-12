namespace DegenHub.Core;

/// <summary>The saved files that can stop a feature when they cannot be read.</summary>
public enum StateFile { Settings, OperationHistory, UpdateCheckpoint }

/// <summary>
/// Marks the <see cref="InvalidDataException"/> thrown when a saved file exists but cannot be read, and says which file.
/// The feature stays blocked and the file is left in place until the user chooses to set it aside with
/// <see cref="IStateFileRecovery"/>. Callers that only catch InvalidDataException keep working unchanged.
/// </summary>
public static class UnreadableState
{
    private const string Key = "DegenHub.UnreadableStateFile";
    public static InvalidDataException Create(StateFile file, string message, Exception? inner = null)
    {
        var error = new InvalidDataException(message, inner);
        error.Data[Key] = file;
        return error;
    }
    /// <summary>The unreadable file an error reports, or null for any other error.</summary>
    public static StateFile? Of(Exception error) => error.Data[Key] is StateFile file ? file : null;
}

/// <summary>The user's way out of an unreadable file. Nothing calls this without the user asking.</summary>
public interface IStateFileRecovery
{
    /// <summary>
    /// Renames the file to <c>name.corrupt-yyyyMMddHHmmss</c> next to it, so the feature starts fresh and the original
    /// stays available. Returns the new file name, or null when the file is missing or can be read after all.
    /// </summary>
    Task<string?> SetAsideAsync(StateFile file, CancellationToken token);
}
