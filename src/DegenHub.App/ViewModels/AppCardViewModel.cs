using CommunityToolkit.Mvvm.ComponentModel;
using DegenHub.Core;

namespace DegenHub.App.ViewModels;

public partial class AppCardViewModel(AppDefinition definition, Action changed) : ObservableObject
{
    public AppDefinition Definition { get; } = definition;
    public string Name => Definition.Name;
    public string Description => Definition.Description;
    public string Repository => Definition.Repository;
    [ObservableProperty] private ReleaseChannel channel = ReleaseChannel.Stable;
    [ObservableProperty] private ReleaseInfo? release;
    [ObservableProperty] private string releaseStatus = "Not checked";
    [ObservableProperty] private IReadOnlyList<DetectedInstallation> installations = [];
    [ObservableProperty] private string? skippedVersion;
    [ObservableProperty] private string inventoryWarning = "";
    [ObservableProperty] private string repairReadiness = "Not checked. Repair requires the exact installed version's official installer.";
    public bool CanManage => InventoryWarning.Length == 0 && Installations.Count <= 1;
    public bool CanMaintain => IsDetected && CanManage;
    public string HealthSummary => InventoryWarning.Length > 0 ? InventoryWarning : Installations.Count > 1
        ? "Multiple matching registrations were found. Management is blocked until the ambiguity is resolved."
        : !IsDetected ? "No supported registration detected. Portable copies are not automatically adopted."
        : !PackagePolicy.TryInstalledVersion(Installations[0].Version, out _) ? "Installed version is unknown. Update and repair cannot safely select a target."
        : !Installations[0].ExecutablePresent ? "The registration exists but the expected executable is missing. Check exact-version repair readiness."
        : "The registered executable is present. This does not authenticate its publisher or verify every installed file.";
    public bool IsDetected => Installations.Count > 0;
    public string InstalledText => IsDetected ? string.Join(", ", Installations.Select(i => i.Version).Distinct()) : "Not detected";
    public string LatestText => Release?.Version.ToString() ?? "Not checked / unavailable";
    public string StatusText => InventoryWarning.Length > 0 ? "Inventory incomplete - management blocked" : IsDetected ? Installations.Count > 1 ? "Multiple registrations - review required" : Installations.Any(i => !i.ExecutablePresent) ? "Program files missing - check repair readiness" : "Detected - identity unverified" : "Not installed";
    public string SizeText => Release?.DownloadBytes is long bytes ? $"{bytes / 1048576d:N1} MB installer" : "Size unavailable";
    public string ChannelText => Channel == ReleaseChannel.Stable ? "Stable" : "Beta + stable";
    public bool HasNewerRelease => Release is not null && Installations.Any(i =>
        PackagePolicy.TryInstalledVersion(i.Version, out var installed) && Release.Version.CompareTo(installed) > 0);
    public bool HasSkippedRelease => SkippedVersion is not null;
    public bool IsCurrentReleaseSkipped => Release is not null && Release.Version.ToString() == SkippedVersion;
    public bool CanSkipRelease => HasNewerRelease && !IsCurrentReleaseSkipped;
    public bool HasUpdate => HasNewerRelease && !IsCurrentReleaseSkipped;
    public string SkippedText => SkippedVersion is null ? "No update version is skipped." : "Skipped update version: " + SkippedVersion;
    public AppAction PrimaryAction => IsDetected ? (HasUpdate ? AppAction.Update : Installations.Any(i => !i.ExecutablePresent) ? AppAction.Repair : AppAction.Launch) : AppAction.Install;
    public string ActionText => PrimaryAction.ToString();
    /// <summary>The small Launch button is hidden when the main button already says Launch.</summary>
    public bool ShowLaunchShortcut => CanMaintain && PrimaryAction != AppAction.Launch;
    public string ActionAccessibleName => PrimaryAction + " " + Name;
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
    partial void OnSkippedVersionChanged(string? value) { Notify(); changed(); }
    partial void OnInventoryWarningChanged(string value) { Notify(); changed(); }
    private void Notify()
    {
        foreach (var property in new[] { nameof(IsDetected), nameof(InstalledText), nameof(LatestText),
            nameof(StatusText), nameof(SizeText), nameof(HasUpdate), nameof(ActionText), nameof(PrimaryAction), nameof(DetectionDetails), nameof(HasNewerRelease),
            nameof(HasSkippedRelease), nameof(IsCurrentReleaseSkipped), nameof(CanSkipRelease), nameof(SkippedText), nameof(HealthSummary), nameof(CanManage), nameof(CanMaintain), nameof(ShowLaunchShortcut), nameof(ActionAccessibleName) })
            OnPropertyChanged(property);
    }
}
