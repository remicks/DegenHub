using System.Text.Json;
using DegenHub.Core;
namespace DegenHub.Infrastructure;

public static class AppearanceProfileFormat
{
    public const int MaximumBytes = 16384;
    public static byte[] Export(AppearanceProfile profile)
    {
        var canonical = AppearanceProfile.From(profile.ApplyTo(new Preferences()));
        return JsonSerializer.SerializeToUtf8Bytes(canonical, new JsonSerializerOptions { WriteIndented = true });
    }
    public static AppearanceProfile Import(ReadOnlySpan<byte> bytes)
    {
        var profile = StrictJson.Read<AppearanceProfile>(bytes, MaximumBytes);
        return AppearanceProfile.From(profile.ApplyTo(new Preferences()));
    }
}
