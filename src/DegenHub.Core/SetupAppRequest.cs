namespace DegenHub.Core;

public sealed record SetupAppChoice(string AppId, ReleaseChannel Channel);
public static class SetupAppRequest
{
    public static IReadOnlyList<string> ParseArguments(IReadOnlyList<string> args)
    {
        if (args.Count == 0) return Array.Empty<string>();
        if (args.Count != 2 || args[0] != "--setup-apps" || args[1] is not { Length: > 0 and <= 64 })
            throw new InvalidDataException("Invalid app setup request.");
        var ids = args[1].Split(','); ValidateChoices(ids.Select(id => new SetupAppChoice(id, ReleaseChannel.Stable)).ToArray());
        return Array.AsReadOnly(ids);
    }
    public static IReadOnlyList<SetupAppChoice> ValidateChoices(IReadOnlyList<SetupAppChoice> choices)
    {
        if (choices.Count is < 1 or > 3 || choices.Any(c => c is null || !BuiltInCatalog.Applications.Any(a => a.Id == c.AppId) || !Enum.IsDefined(c.Channel)) ||
            choices.Select(c => c.AppId).Distinct(StringComparer.Ordinal).Count() != choices.Count)
            throw new InvalidDataException("Only distinct curated apps and supported channels may be selected.");
        return Array.AsReadOnly(choices.ToArray());
    }
}
