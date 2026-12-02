using System.Globalization;
using System.Text.RegularExpressions;

namespace PennCraft.Desktop.Updates;

/// <summary>The release pipeline publishes stable, beta.N and rc.N versions.</summary>
internal sealed record ReleaseVersion(int Major, int Minor, int Patch, string? Channel, int Iteration) : IComparable<ReleaseVersion>
{
    private static readonly Regex Pattern = new(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-(beta|rc)\.([1-9][0-9]*))?$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    internal bool IsPrerelease => Channel is not null;
    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (Channel is null ? "" : $"-{Channel}.{Iteration}");

    internal static ReleaseVersion? Parse(string? value)
    {
        if (value is null || value.Length > 80) return null;
        var match = Pattern.Match(value);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
            || !int.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var patch)) return null;
        var channel = match.Groups[4].Success ? match.Groups[4].Value : null;
        var iteration = 0;
        if (channel is not null && !int.TryParse(match.Groups[5].Value, NumberStyles.None, CultureInfo.InvariantCulture, out iteration)) return null;
        return new(major, minor, patch, channel, iteration);
    }

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) return 1;
        var result = Major.CompareTo(other.Major);
        if (result == 0) result = Minor.CompareTo(other.Minor);
        if (result == 0) result = Patch.CompareTo(other.Patch);
        if (result == 0) result = Rank(Channel).CompareTo(Rank(other.Channel));
        return result == 0 ? Iteration.CompareTo(other.Iteration) : result;
    }

    private static int Rank(string? channel) => channel switch { "beta" => 0, "rc" => 1, _ => 2 };
}
