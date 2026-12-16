namespace DegenHub.Core;

public sealed record UpdateBatchStep(ManagementPlan Plan, ReleaseChannel Channel);
public sealed record UpdateBatchOutcome(string AppId, string Name, string State, string Message)
{
    public string Details => Name + " - " + State + ": " + Message;
}
public interface IUpdateBatchConsent
{
    Task<bool> ConfirmUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps);
}
public interface IQuietUpdateBatchConsent
{
    Task<bool> ConfirmQuietUpdateBatchAsync(IReadOnlyList<UpdateBatchStep> steps, IReadOnlyList<UpdateBatchOutcome> skipped);
}
