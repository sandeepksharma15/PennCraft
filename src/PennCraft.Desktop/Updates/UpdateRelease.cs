using System.IO;
using System.Text.Json;

namespace PennCraft.Desktop.Updates;

internal enum UpdatePackageKind { Installer, Portable }
internal sealed record UpdateAsset(string Name, Uri Url, long Size, string Sha256, UpdatePackageKind Kind);
internal sealed record UpdateRelease(ReleaseVersion Version, Uri Page, string Notes, UpdateAsset Asset);

internal static class ReleaseCatalog
{
    internal const string Repository = "sandeepksharma15/PennCraft";
    internal const string ApiUrl = "https://api.github.com/repos/" + Repository + "/releases?per_page=100";

    internal static UpdateRelease? Select(string json, ReleaseVersion current, bool includePrereleases, UpdatePackageKind kind)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Unexpected release response.");
        var candidates = new List<(ReleaseVersion Version, JsonElement Release)>();
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (!release.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False
                || !release.TryGetProperty("prerelease", out var prerelease) || prerelease.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                continue;
            var tag = Text(release, "tag_name");
            if (tag is null || !tag.StartsWith('v')) continue;
            var version = ReleaseVersion.Parse(tag[1..]);
            if (version is null || version.IsPrerelease != prerelease.GetBoolean()
                || (!includePrereleases && version.IsPrerelease) || version.CompareTo(current) <= 0) continue;
            candidates.Add((version, release));
        }
        if (candidates.Count == 0) return null;
        var newest = candidates.OrderByDescending(value => value.Version).First();
        var expectedPage = $"https://github.com/{Repository}/releases/tag/v{newest.Version}";
        if (Text(newest.Release, "html_url") != expectedPage) throw new InvalidDataException("The release is not on the official repository.");
        var suffix = kind == UpdatePackageKind.Installer ? "setup.exe" : "portable.zip";
        var expectedName = $"PennCraft-{newest.Version}-win-x64-{suffix}";
        if (!newest.Release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("The release has no verified packages.");
        var matches = assets.EnumerateArray().Where(asset => Text(asset, "name") == expectedName).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("The release package is missing or ambiguous.");
        var asset = matches[0];
        var expectedUrl = $"https://github.com/{Repository}/releases/download/v{newest.Version}/{expectedName}";
        var digest = Text(asset, "digest");
        if (Text(asset, "state") != "uploaded" || Text(asset, "browser_download_url") != expectedUrl
            || !asset.TryGetProperty("size", out var size) || size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out var bytes) || bytes <= 0 || bytes > UpdatePackage.MaximumBytes
            || digest is null || !digest.StartsWith("sha256:", StringComparison.Ordinal) || digest.Length != 71
            || !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("The release package has no valid size, source or SHA-256 digest.");
        var notes = Text(newest.Release, "body") ?? "";
        return new(newest.Version, new Uri(expectedPage), notes[..Math.Min(notes.Length, 12000)],
            new(expectedName, new Uri(expectedUrl), bytes, digest[7..].ToLowerInvariant(), kind));
    }

    private static string? Text(JsonElement value, string name) => value.ValueKind == JsonValueKind.Object
        && value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;
}
