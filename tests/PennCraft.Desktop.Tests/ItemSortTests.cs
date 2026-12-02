using System.IO;
using PennCraft.Desktop.Items;
using PennCraft.Desktop.Windows;
using Xunit;

namespace PennCraft.Desktop.Tests;

public sealed class ItemSortTests
{
    [Theory]
    [InlineData(ItemSortMode.Name, false, "folder,Alpha,Beta,Missing")]
    [InlineData(ItemSortMode.Type, false, "folder,Beta,Alpha,Missing")]
    [InlineData(ItemSortMode.Size, true, "folder,Alpha,Beta,Missing")]
    [InlineData(ItemSortMode.Size, false, "folder,Beta,Alpha,Missing")]
    [InlineData(ItemSortMode.DateModified, true, "folder,Beta,Alpha,Missing")]
    [InlineData(ItemSortMode.None, false, "Missing,Beta,folder,Alpha")]
    public void OrderingHasStableTiesFoldersFirstAndUnknownMetadataLast(ItemSortMode mode, bool descending, string expected)
    {
        var now = DateTime.UtcNow;
        ItemSortEntry[] entries =
        [
            new("Missing", "Missing", ".z", false, null, null),
            new("Beta", "Beta", ".pdf", false, 5, now),
            new("folder", "folder", "Folder", true, null, now),
            new("Alpha", "Alpha", ".txt", false, 50, now.AddDays(-1))
        ];
        Assert.Equal(expected.Split(','), ItemSort.Order(entries, mode, descending));
        Assert.Equal("Missing", entries[0].Path);
    }

    [Fact]
    public void MetadataReadsFileSizeAndModifiedTimeAndRetainsUnavailableEntries()
    {
        var root = Path.Combine(Path.GetTempPath(), "PennCraft-sort-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var file = Path.Combine(root, "Document.pdf");
            File.WriteAllText(file, "12345");
            Assert.Equal(5, ItemSortEntry.Read(file, ItemSortMode.Size).Size);
            Assert.NotNull(ItemSortEntry.Read(file, ItemSortMode.DateModified).Modified);
            Assert.True(ItemSortEntry.Read(root, ItemSortMode.Size).Folder);
            Assert.Null(ItemSortEntry.Read(Path.Combine(root, "missing"), ItemSortMode.Size).Size);
            Assert.Equal("Recycle Bin", ItemSortEntry.Read(VirtualDesktopItem.RecycleBin, ItemSortMode.Name).Name);
            Assert.Equal("12345", File.ReadAllText(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task NativeRecycleBinIconCanBeReadRepeatedlyWithoutChangingContents()
    {
        using var loader = new ShellIconLoader();
        var first = await loader.LoadAsync(VirtualDesktopItem.RecycleBin);
        var refreshed = await loader.LoadAsync(VirtualDesktopItem.RecycleBin);
        Assert.NotNull(first);
        Assert.NotNull(refreshed);
        Assert.True(first.IsFrozen);
        Assert.True(refreshed.IsFrozen);
    }

    [Fact]
    public void LegacySettingsKeepOriginalOrderAndInvalidSortFallsBack()
    {
        Assert.Equal(ItemSortMode.None, new PenSettings().Normalize().SortMode);
        Assert.Equal(ItemSortMode.None, (new PenSettings { SortMode = (ItemSortMode)99 }).Normalize().SortMode);
        Assert.Equal(31u, ShellIconLoader.RecycleBinIconId(0));
        Assert.Equal(32u, ShellIconLoader.RecycleBinIconId(1));
        Assert.Equal(32u, ShellIconLoader.RecycleBinIconId(long.MaxValue));
    }
}
