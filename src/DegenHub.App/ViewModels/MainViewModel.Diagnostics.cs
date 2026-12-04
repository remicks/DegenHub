using System.Runtime.InteropServices;
using System.Text.Json;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    // Build from allowlisted fields rather than attempting to redact arbitrary logs after serialization.
    public string BuildDiagnosticReport()
    {
        static string Version(string? text) => PackagePolicy.TryInstalledVersion(text, out var value) ? value!.ToString() : "Unknown";
        var report = new {
            SchemaVersion = 1,
            GeneratedUtc = DateTimeOffset.UtcNow,
            HubVersion = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(MainViewModel).Assembly)?.InformationalVersion.Split('+')[0],
            Runtime = RuntimeInformation.FrameworkDescription,
            WindowsVersion = Environment.OSVersion.Version.ToString(),
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            UnattendedExecutionEnabled = ExecutionPolicy.CanExecutePackage,
            InventoryComplete,
            Apps = Applications.Where(a => BuiltInCatalog.Applications.Contains(a.Definition)).Take(3).Select(a => new {
                Id = a.Definition.Id, Channel = Enum.IsDefined(a.Channel) ? a.Channel.ToString() : "Unknown",
                Registrations = a.Installations.Count,
                Installed = a.Installations.Take(4).Select(i => new { Version = Version(i.Version), i.ExecutablePresent }).ToArray(),
                Latest = Version(a.Release?.Version.ToString()), UpdateOffered = a.HasUpdate, UpdateSkipped = a.IsCurrentReleaseSkipped
            }).ToArray(),
            Operations = OperationHistory.Where(o => BuiltInCatalog.Applications.Any(a => a.Id == o.AppId)).Take(64).Select(o => new {
                o.AppId, Action = Enum.IsDefined(o.Action) ? o.Action.ToString() : "Unknown", Stage = Enum.IsDefined(o.Stage) ? o.Stage.ToString() : "Unknown",
                Previous = Version(o.PreviousVersion), Target = Version(o.TargetVersion), o.RestartRequired, o.ExitCode
            }).ToArray()
        };
        return JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
    }
    public AppearanceProfile ExportAppearanceProfile() => AppearanceProfile.From(CapturePreferences());
    public void PreviewAppearanceProfile(AppearanceProfile profile)
    {
        var preview = profile.ApplyTo(CapturePreferences());
        Apply(preview);
        SaveStatus = "Imported appearance is a preview. Save settings to keep it, or Discard preview to restore saved choices.";
    }
}
