namespace DegenHub.Core;

public sealed record UpdateBatchStep(ManagementPlan Plan, ReleaseChannel Channel);
public sealed record UpdateBatchOutcome(string AppId, string Name, string State, string Message)
{
    public string? FromVersion { get; init; }
    public string? ToVersion { get; init; }
    public bool? RestartRequired { get; init; }
    public string Details => Name + " - " + State + ": " + Message;
}
public static class UpdateBatchReceipt
{
    public static string Format(IEnumerable<UpdateBatchOutcome> outcomes)
    {
        static string Version(string? value) =>
            PackagePolicy.TryInstalledVersion(value, out var version) && version is not null ? version.ToString() : "unknown";
        return "DegenHub local app-plan receipt\n" + string.Join("\n", outcomes.Select(outcome =>
        {
            var name = BuiltInCatalog.Applications.FirstOrDefault(a => a.Id == outcome.AppId)?.Name ?? "Unknown app";
            var state = outcome.State switch
            {
                "Already installed" or "Skipped" or "Not started" or "Completed" or "Stopped" or "Restart required" or "Unconfirmed" => outcome.State,
                _ => "Unknown"
            };
            var stage = state is "Already installed" or "Skipped" or "Not started" ? "Not run" :
                state == "Unconfirmed" ? "Execution unconfirmed" :
                state is "Completed" or "Stopped" or "Restart required" ? "Execution" : "Unknown";
            var restart = outcome.RestartRequired switch { true => "required", false => "not requested", null => "not assessed" };
            return $"{name}: {Version(outcome.FromVersion)} -> {Version(outcome.ToVersion)} | {stage} | {state} | Restart: {restart}";
        }));
    }
}
public interface IUpdateBatchConsent
{
    Task<bool> ConfirmUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps);
}
public interface IQuietUpdateBatchConsent
{
    Task<bool> ConfirmQuietUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps, IReadOnlyList<UpdateBatchOutcome> skipped);
}
