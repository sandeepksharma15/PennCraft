using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using PennCraft.Desktop.Updates;

namespace PennCraft.Desktop.Tests;

internal static class UpdateTestData
{
    internal static UpdateRelease Release(byte[]? bytes = null, UpdatePackageKind kind = UpdatePackageKind.Installer, string version = "0.1.0-beta.3")
    {
        bytes ??= [1, 2, 3, 4];
        var suffix = kind == UpdatePackageKind.Installer ? "setup.exe" : "portable.zip";
        var name = $"PennCraft-{version}-win-x64-{suffix}";
        return new(ReleaseVersion.Parse(version)!, new Uri($"https://github.com/{ReleaseCatalog.Repository}/releases/tag/v{version}"), "Changes",
            new(name, new Uri($"https://github.com/{ReleaseCatalog.Repository}/releases/download/v{version}/{name}"),
                bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), kind));
    }

    internal static JsonObject JsonRelease(string version = "0.1.0-beta.3", bool draft = false, UpdatePackageKind kind = UpdatePackageKind.Installer)
    {
        var value = Release(kind: kind, version: version);
        return JsonSerializer.SerializeToNode(new
        {
            tag_name = "v" + version, draft, prerelease = value.Version.IsPrerelease,
            html_url = value.Page.AbsoluteUri, body = value.Notes,
            assets = new[] { new { name = value.Asset.Name, state = "uploaded",
                browser_download_url = value.Asset.Url.AbsoluteUri, size = value.Asset.Size, digest = "sha256:" + value.Asset.Sha256 } }
        })!.AsObject();
    }

    internal static string Catalog(params JsonObject[] releases) => new JsonArray(releases.Select(value => (JsonNode)value).ToArray()).ToJsonString();
}
