using CommunityToolkit.Mvvm.ComponentModel;
using DegenHub.Core;

namespace DegenHub.App.ViewModels;

public partial class AppCardViewModel(AppDefinition definition, Action changed) : ObservableObject
{
    public AppDefinition Definition { get; } = definition;
    public string Name => Definition.Name;
    public string Description => Definition.Description;
    public string Repository => Definition.Repository;
    public string IconUri => "avares://DegenHub.App/Assets/" + Definition.IconFile;
    [ObservableProperty] private ReleaseChannel channel = ReleaseChannel.Stable;
    [ObservableProperty] private ReleaseInfo? release;
    [ObservableProperty] private string releaseStatus = "Not checked";
    [ObservableProperty] private IReadOnlyList<DetectedInstallation> installations = [];
    [ObservableProperty] private bool selected;
    [ObservableProperty] private string? skippedVersion;
    public bool IsDetected => Installations.Count > 0;
    public string InstalledText => IsDetected ? string.Join(", ", Installations.Select(i => i.Version).Distinct()) : "Not detected";
    public string LatestText => Release?.Version.ToString() ?? "Not checked / unavailable";
    public string StatusText => IsDetected ? Installations.Any(i => !i.ExecutablePresent) ? "Program files missing — repair available" : "Detected — identity unverified" : "Not installed";
    public string SizeText => Release?.DownloadBytes is long bytes ? $"{bytes / 1048576d:N1} MB installer" : "Size unavailable";
    public string ChannelText => Channel == ReleaseChannel.Stable ? "Stable" : "Beta + stable";
    public bool HasNewerRelease => Release is not null && Installations.Any(i =>
        PackagePolicy.TryInstalledVersion(i.Version, out var installed) && Release.Version.CompareTo(installed) > 0);
    public bool HasSkippedRelease => SkippedVersion is not null;
    public bool IsCurrentReleaseSkipped => Release is not null && Release.Version.ToString() == SkippedVersion;
    public bool CanSkipRelease => HasNewerRelease && !IsCurrentReleaseSkipped;
    public bool HasUpdate => HasNewerRelease && !IsCurrentReleaseSkipped;
    public string SkippedText => SkippedVersion is null ? "No update version is skipped." : "Skipped update version: " + SkippedVersion;
    public string ActionText => IsDetected ? (HasUpdate ? "Update" : Installations.Any(i => !i.ExecutablePresent) ? "Repair" : "Launch") : "Install";
    public string DetectionDetails => IsDetected
        ? string.Join("\n\n", Installations.Select(i => $"{i.Scope}\n{i.Path}\n{i.Evidence}"))
        : "No matching installation found in the supported registry/MSI locations. Portable and custom-location discovery will follow.";
    partial void OnChannelChanged(ReleaseChannel value)
    {
        Release = null; ReleaseStatus = "Channel changed. Check for updates to refresh.";
        OnPropertyChanged(nameof(ChannelText)); changed();
    }
    partial void OnReleaseChanged(ReleaseInfo? value) { Notify(); changed(); }
    partial void OnInstallationsChanged(IReadOnlyList<DetectedInstallation> value) { Notify(); changed(); }
    partial void OnSelectedChanged(bool value) => changed();
    partial void OnSkippedVersionChanged(string? value) { Notify(); changed(); }
    private void Notify()
    {
        foreach (var property in new[] { nameof(IsDetected), nameof(InstalledText), nameof(LatestText),
            nameof(StatusText), nameof(SizeText), nameof(HasUpdate), nameof(ActionText), nameof(DetectionDetails), nameof(HasNewerRelease),
            nameof(HasSkippedRelease), nameof(IsCurrentReleaseSkipped), nameof(CanSkipRelease), nameof(SkippedText) })
            OnPropertyChanged(property);
    }
}
