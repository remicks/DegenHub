using System.Globalization;
using System.Text.RegularExpressions;

namespace DegenHub.Core;

public sealed class AppVersion : IComparable<AppVersion>
{
    private static readonly Regex Pattern = new(
        @"^v?(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public string Prerelease { get; }
    private AppVersion(int major, int minor, int patch, string prerelease) =>
        (Major, Minor, Patch, Prerelease) = (major, minor, patch, prerelease);
    public static bool TryParse(string? value, out AppVersion? version)
    {
        version = null;
        if (value is null || value.Length > 128) return false;
        var match = Pattern.Match(value);
        if (!match.Success ||
            !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor) ||
            !int.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var patch)) return false;
        var pre = match.Groups[4].Value;
        if (pre.Split('.').Any(p => p.Length > 1 && p.All(char.IsAsciiDigit) && p[0] == '0')) return false;
        version = new(major, minor, patch, pre); return true;
    }
    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        foreach (var (a, b) in new[] { (Major, other.Major), (Minor, other.Minor), (Patch, other.Patch) })
            if (a != b) return a.CompareTo(b);
        if (Prerelease.Length == 0 || other.Prerelease.Length == 0)
            return (Prerelease.Length == 0 ? 1 : 0).CompareTo(other.Prerelease.Length == 0 ? 1 : 0);
        var left = Prerelease.Split('.'); var right = other.Prerelease.Split('.');
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            var a = left[i]; var b = right[i];
            bool an = a.All(char.IsAsciiDigit), bn = b.All(char.IsAsciiDigit);
            int result = an && bn ? (a.Length == b.Length ? string.CompareOrdinal(a, b) : a.Length.CompareTo(b.Length))
                : an != bn ? (an ? -1 : 1) : string.CompareOrdinal(a, b);
            if (result != 0) return result;
        }
        return left.Length.CompareTo(right.Length);
    }
    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (Prerelease.Length == 0 ? "" : "-" + Prerelease);
}
