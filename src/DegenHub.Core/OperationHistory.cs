namespace DegenHub.Core;

public enum OperationStage { Preparing, Downloading, AwaitingConsent, StartingNative, Verifying, Completed, Cancelled, Failed, NeedsReview, Reviewed, QuietReviewAccepted, VerifiedLaunchAccepted }
public sealed record OperationEntry(Guid Id, string AppId, AppAction Action, string? PreviousVersion, string? TargetVersion,
    DateTimeOffset StartedUtc, DateTimeOffset UpdatedUtc, OperationStage Stage, string? NativeFileName = null, int? ExitCode = null, bool RestartRequired = false)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool IsFinal => Stage is OperationStage.Completed or OperationStage.Cancelled or OperationStage.Failed or OperationStage.Reviewed;
    [System.Text.Json.Serialization.JsonIgnore] public string AppName => BuiltInCatalog.Applications.Single(a => a.Id == AppId).Name;
    [System.Text.Json.Serialization.JsonIgnore] public string Heading => Action + " " + AppName;
    [System.Text.Json.Serialization.JsonIgnore] public string Details => $"{StartedUtc.ToLocalTime():g} • {PreviousVersion ?? (Action == AppAction.Install ? "Not installed" : "Unknown")} → {TargetVersion ?? (Action == AppAction.Uninstall ? "Removed" : "Unknown")}\n" +
        (Stage == OperationStage.Reviewed ? "Reviewed — previous outcome remains unconfirmed" : IsFinal ? Stage.ToString() : "Unfinished operation — review required") +
        (ExitCode is int code ? $" • Native exit {code}" : "") + (RestartRequired ? " • Restart required" : "");
    public OperationEntry Validate()
    {
        var app = BuiltInCatalog.Applications.SingleOrDefault(a => a.Id == AppId);
        static bool ValidVersion(string? value) => value is null || AppVersion.TryParse(value, out var parsed) && parsed!.ToString() == value;
        if (Id == Guid.Empty || app is null || !Enum.IsDefined(Action) || !Enum.IsDefined(Stage) ||
            StartedUtc == default || UpdatedUtc < StartedUtc || !ValidVersion(PreviousVersion) || !ValidVersion(TargetVersion) ||
            Action is AppAction.Install or AppAction.Update or AppAction.Repair && TargetVersion is null)
            throw new InvalidDataException("Operation history is invalid.");
        if (Stage == OperationStage.QuietReviewAccepted && Action != AppAction.Update ||
            Stage == OperationStage.VerifiedLaunchAccepted && (Action != AppAction.Launch || AppId != "rmpcs"))
            throw new InvalidDataException("Operation approval does not match its action.");
        if (NativeFileName is not null)
        {
            string? expected = Action is AppAction.Install or AppAction.Update or AppAction.Repair
                ? PackagePolicy.InstallerName(app, AppVersion.TryParse(TargetVersion, out var v) ? v! : throw new InvalidDataException("Invalid target."))
                : Action == AppAction.Uninstall && app.Installer == InstallerFamily.MsiBootstrapper ? "msiexec.exe"
                : Action == AppAction.Uninstall && app.Installer == InstallerFamily.InnoSetup ? null : app.Executable;
            bool inno = Action == AppAction.Uninstall && app.AcceptsInnoUninstaller &&
                System.Text.RegularExpressions.Regex.IsMatch(NativeFileName, @"\Aunins[0-9]{3}\.exe\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!inno && NativeFileName != expected) throw new InvalidDataException("Unexpected operation executable name.");
        }
        if (Stage is OperationStage.StartingNative or OperationStage.Verifying or OperationStage.Completed && NativeFileName is null)
            throw new InvalidDataException("Operation process information is missing.");
        return this;
    }
    public bool CanAdvanceTo(OperationStage next) => !IsFinal && (next == OperationStage.Reviewed || Stage switch {
        OperationStage.Preparing => next is OperationStage.Downloading or OperationStage.AwaitingConsent or OperationStage.Failed or OperationStage.Cancelled ||
            next == OperationStage.VerifiedLaunchAccepted && Action == AppAction.Launch && AppId == "rmpcs",
        OperationStage.Downloading => next is OperationStage.AwaitingConsent or OperationStage.QuietReviewAccepted or OperationStage.Failed or OperationStage.Cancelled,
        OperationStage.QuietReviewAccepted or OperationStage.VerifiedLaunchAccepted => next is OperationStage.StartingNative or OperationStage.Failed or OperationStage.Cancelled,
        OperationStage.AwaitingConsent => next is OperationStage.StartingNative or OperationStage.Failed or OperationStage.Cancelled,
        OperationStage.StartingNative => next is OperationStage.Verifying or OperationStage.Completed or OperationStage.Cancelled or OperationStage.NeedsReview,
        OperationStage.Verifying => next is OperationStage.Completed or OperationStage.NeedsReview,
        _ => false
    });
}
public interface IOperationHistoryStore
{
    IDisposable AcquireOperationLease();
    Task<IReadOnlyList<OperationEntry>> ReadAsync(CancellationToken token);
    Task SaveAsync(OperationEntry entry, CancellationToken token);
}
public interface IManagementActivity
{
    Task<IReadOnlyList<OperationEntry>> ReadActivityAsync(CancellationToken token);
    Task ReviewInterruptedAsync(Guid id, CancellationToken token);
}
