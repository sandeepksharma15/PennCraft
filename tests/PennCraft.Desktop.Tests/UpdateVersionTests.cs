using PennCraft.Desktop.Updates;
using Xunit;

namespace PennCraft.Desktop.Tests;

public sealed class UpdateVersionTests
{
    [Theory]
    [InlineData("0.1.0-beta.2", "0.1.0-beta.10")]
    [InlineData("0.1.0-beta.10", "0.1.0-rc.1")]
    [InlineData("0.1.0-rc.1", "0.1.0")]
    [InlineData("0.1.0", "0.1.1-beta.1")]
    [InlineData("0.9.0", "0.10.0")]
    [InlineData("0.1.9", "1.0.0")]
    public void ReleaseOrderUsesNumericPartsAndStableFollowsPrerelease(string earlier, string later)
    {
        var first = ReleaseVersion.Parse(earlier)!;
        var second = ReleaseVersion.Parse(later)!;
        Assert.True(first.CompareTo(second) < 0);
        Assert.True(second.CompareTo(first) > 0);
        Assert.Equal(0, first.CompareTo(ReleaseVersion.Parse(earlier)));
        Assert.Equal(earlier, first.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("v0.1.0")]
    [InlineData("0.1")]
    [InlineData("01.0.0")]
    [InlineData("0.1.0-beta.0")]
    [InlineData("0.1.0-beta.01")]
    [InlineData("0.1.0-preview.1")]
    [InlineData("0.1.0-beta.999999999999999999999")]
    [InlineData("2147483648.0.0")]
    [InlineData("0.1.0+arbitrary")]
    public void UnsupportedOrMalformedVersionsAreRejected(string value) => Assert.Null(ReleaseVersion.Parse(value));

    [Fact]
    public void InstallationDetectionRequiresExactRegisteredFolder()
    {
        Assert.True(InstallationKind.Matches(@"C:\Apps\PennCraft\", @"c:\apps\PennCraft"));
        Assert.False(InstallationKind.Matches(@"D:\Portable", @"C:\Apps\PennCraft"));
        Assert.False(InstallationKind.Matches(@"D:\Portable", null));
        Assert.False(InstallationKind.Matches(@"D:\Portable", "relative"));
    }
}
