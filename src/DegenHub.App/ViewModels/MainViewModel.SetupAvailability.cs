using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public sealed record SetupAvailability(string AppId, bool Available, string Message);

public partial class MainViewModel
{
    public async Task<IReadOnlyList<SetupAvailability>> CheckSetupAvailabilityAsync(IReadOnlyList<SetupAppChoice> choices, CancellationToken token)
    {
        SetupAppRequest.ValidateChoices(choices);
        var result = new List<SetupAvailability>();
        foreach (var choice in choices)
        {
            token.ThrowIfCancellationRequested();
            var app = Applications.Single(a => a.Definition.Id == choice.AppId);
            if (app.IsDetected) { result.Add(new(choice.AppId, true, "Already registered. Setup leaves this app in place; inventory is checked again before installation.")); continue; }
            try
            {
                var release = (await releases.FindAsync(app.Definition, choice.Channel, token)).Release;
                if (release is not null)
                {
                    PackagePolicy.Validate(app.Definition, release);
                    result.Add(new(choice.AppId, true, "Available: " + release.Version + ". A fresh plan and individual confirmation are still required."));
                }
                else if (choice.Channel == ReleaseChannel.Stable && (await releases.FindAsync(app.Definition, ReleaseChannel.Beta, token)).Release is { } beta)
                {
                    PackagePolicy.Validate(app.Definition, beta);
                    result.Add(new(choice.AppId, false, "No Stable installer found. Beta includes " + beta.Version + ". Choose Beta explicitly or deselect this app."));
                }
                else result.Add(new(choice.AppId, false, "No installer found in this channel. Choose another channel or deselect this app."));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or System.Text.Json.JsonException or OperationCanceledException)
            { result.Add(new(choice.AppId, false, "Availability could not be verified. Retry, or deselect this app. No channel was changed.")); }
        }
        return result;
    }
}
