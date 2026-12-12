namespace DegenHub.Core;

/// <summary>The saved files that can stop a feature when they cannot be read.</summary>
public enum StateFile { Settings, OperationHistory, UpdateCheckpoint }

/// <summary>
/// A saved file exists but cannot be read. The feature stays blocked and the file is left in place until the user
/// chooses to set it aside with <see cref="IStateFileRecovery"/>.
/// </summary>
public sealed class UnreadableStateException(StateFile file, string message, Exception? inner = null) : InvalidDataException(message, inner)
{
    public StateFile File { get; } = file;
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
