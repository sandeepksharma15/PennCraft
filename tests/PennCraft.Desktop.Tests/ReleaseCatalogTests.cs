using System.IO;
using System.Text.Json.Nodes;
using PennCraft.Desktop.Updates;
using Xunit;

namespace PennCraft.Desktop.Tests;

public sealed class ReleaseCatalogTests
{
    private static readonly ReleaseVersion Current = ReleaseVersion.Parse("0.1.0-beta.2")!;

    [Fact]
    public void FindsNewestPublishedVersionRatherThanResponseOrderAndHonorsChannel()
    {
        var json = UpdateTestData.Catalog(UpdateTestData.JsonRelease("0.1.0-beta.3"), UpdateTestData.JsonRelease("0.1.0"),
            UpdateTestData.JsonRelease("0.2.0-beta.1"), UpdateTestData.JsonRelease("0.3.0-beta.1", draft: true));
        Assert.Equal("0.2.0-beta.1", ReleaseCatalog.Select(json, Current, true, UpdatePackageKind.Installer)!.Version.ToString());
        Assert.Equal("0.1.0", ReleaseCatalog.Select(json, Current, false, UpdatePackageKind.Installer)!.Version.ToString());
        Assert.Null(ReleaseCatalog.Select(UpdateTestData.Catalog(UpdateTestData.JsonRelease("0.1.0-beta.2")), Current, true, UpdatePackageKind.Installer));
        Assert.Null(ReleaseCatalog.Select(UpdateTestData.Catalog(UpdateTestData.JsonRelease("0.1.0-beta.1")), Current, true, UpdatePackageKind.Installer));
    }

    [Fact]
    public void SelectsPortablePackageAndRejectsMissingInstaller()
    {
        var json = UpdateTestData.Catalog(UpdateTestData.JsonRelease(kind: UpdatePackageKind.Portable));
        Assert.Equal(UpdatePackageKind.Portable, ReleaseCatalog.Select(json, Current, true, UpdatePackageKind.Portable)!.Asset.Kind);
        Assert.Throws<InvalidDataException>(() => ReleaseCatalog.Select(json, Current, true, UpdatePackageKind.Installer));
    }

    [Theory]
    [InlineData("digest")]
    [InlineData("size")]
    [InlineData("url")]
    [InlineData("state")]
    [InlineData("name")]
    [InlineData("duplicate")]
    [InlineData("page")]
    public void UnverifiedAmbiguousAndForeignPackagesAreRejected(string field)
    {
        var release = UpdateTestData.JsonRelease();
        var assets = release["assets"]!.AsArray();
        var asset = assets[0]!;
        switch (field)
        {
            case "digest": asset["digest"] = "sha256:missing"; break;
            case "size": asset["size"] = -1; break;
            case "url": asset["browser_download_url"] = "https://example.com/update.exe"; break;
            case "state": asset["state"] = "new"; break;
            case "name": asset["name"] = "../setup.exe"; break;
            case "duplicate": assets.Add(asset.DeepClone()); break;
            case "page": release["html_url"] = "https://github.com/other/project/releases/tag/v0.1.0-beta.3"; break;
        }
        Assert.Throws<InvalidDataException>(() => ReleaseCatalog.Select(UpdateTestData.Catalog(release), Current, true, UpdatePackageKind.Installer));
    }

    [Fact]
    public void InconsistentPrereleaseFlagIsIgnored()
    {
        var release = UpdateTestData.JsonRelease();
        release["prerelease"] = false;
        Assert.Null(ReleaseCatalog.Select(UpdateTestData.Catalog(release), Current, true, UpdatePackageKind.Installer));
    }
}
