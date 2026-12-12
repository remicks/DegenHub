using System.Reflection;
namespace DegenHub.Core;

/// <summary>DegenHub's own version. Every project builds with the same version from Directory.Build.props.</summary>
public static class HubVersion
{
    /// <summary>The release version without build metadata, or null when the assembly carries none.</summary>
    public static string? Current { get; } = typeof(HubVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
}
