using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    private bool acknowledgingUpdates;
    private AppCardViewModel[] PendingUpdateNotices => Applications.Where(a => a.HasUpdate &&
        a.Release!.Version.ToString() != saved.AcknowledgedUpdates.GetValueOrDefault(a.Definition.Id)).ToArray();
    public bool HasUpdateNotices => PendingUpdateNotices.Length > 0;
    public string UpdateNoticeText => "New updates: " + string.Join("; ", PendingUpdateNotices.Select(a => a.Name + " " + a.LatestText));
    private void RefreshUpdateNotices()
    {
        OnPropertyChanged(nameof(HasUpdateNotices)); OnPropertyChanged(nameof(UpdateNoticeText));
    }
    public void ReviewUpdates()
    {
        Search = ""; Filter = "All"; Page = "Updates";
    }
    public async Task DismissUpdateNoticesAsync()
    {
        if (acknowledgingUpdates || OperationBusy) return;
        // Capture only versions visible when Dismiss was selected; later arrivals remain unread.
        var versions = PendingUpdateNotices.ToDictionary(a => a.Definition.Id, a => a.Release!.Version.ToString());
        if (versions.Count == 0) return;
        acknowledgingUpdates = true; bool entered = false;
        try
        {
            await preferenceWriteGate.WaitAsync(); entered = true;
            var acknowledged = new Dictionary<string, string>(saved.AcknowledgedUpdates, StringComparer.Ordinal);
            foreach (var version in versions) acknowledged[version.Key] = version.Value;
            var next = (saved with { AcknowledgedUpdates = acknowledged }).Validate();
            RebasePreferences(await store.UpdateAsync(saved, next, CancellationToken.None));
            RefreshUpdateNotices();
            Status = "Update notice dismissed. The updates remain available on the Updates page.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { Status = "Could not save the dismissed notice. It remains available to review."; }
        finally { if (entered) preferenceWriteGate.Release(); acknowledgingUpdates = false; }
    }
}
