using System.IO;
using System.Windows;
using System.Windows.Controls;
using PennCraft.Desktop.Items;
using Xunit;

namespace PennCraft.Desktop.Tests;

[Collection("Pen close UI")]
public sealed class ItemPresentationWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SortPersistsAndRefreshesMetadataWithoutChangingMembership(bool portal)
    {
        await PenWindowTestHost.RunAsync(portal, async (window, store, root) =>
        {
            await window.LayoutReady;
            var original = window.TransferSnapshot();
            var grid = (ItemsControl)window.FindName("ItemGrid");
            string[] Shown() => grid.Items.Cast<PenItem>().Select(item => Path.GetFileName(item.Path))
                .Where(name => name is "Item.txt" or "Entry1.txt" or "Entry2.txt").ToArray();
            File.WriteAllText(Path.Combine(root, "Entry1.txt"), new string('x', 20));
            File.WriteAllText(Path.Combine(root, "Entry2.txt"), new string('x', 10));
            Assert.True(window.SetItemSort(ItemSortMode.Size, true));
            await window.RefreshItemPresentationAsync();
            Assert.Equal(new[] { "Entry1.txt", "Entry2.txt", "Item.txt" }, Shown());
            Assert.Equal(ItemSortMode.Size, store.Load().SortMode);
            File.WriteAllText(Path.Combine(root, "Item.txt"), new string('y', 30));
            await window.RefreshItemPresentationAsync();
            Assert.Equal("Item.txt", Shown()[0]);
            Assert.True(window.SetItemSort(ItemSortMode.Name, false));
            await window.RefreshItemPresentationAsync();
            Assert.Equal(new[] { "Entry1.txt", "Entry2.txt", "Item.txt" }, Shown());
            Assert.Equal(original.ItemPaths, store.Load().ItemPaths);
            Assert.Equal(original.PortalFolder, store.Load().PortalFolder);
            var previous = store.Load();
            using (var locked = new FileStream(Path.Combine(root, "pen.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.False(window.SetItemSort(ItemSortMode.DateModified, true));
            Assert.Equal(previous.SortMode, window.TransferSnapshot().SortMode);
            window.ReserveTransfer();
            Assert.False(window.SetItemSort(ItemSortMode.Size, false));
            window.ReleaseTransfer();
            var called = false;
            window.SettingsRequested = () => called = true;
            window.BuildPenMenu().Items.OfType<MenuItem>().Single(item => (string)item.Header == "Settings…")
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.True(called);
            Assert.Equal(new string('y', 30), File.ReadAllText(Path.Combine(root, "Item.txt")));
        }, itemCount: 3);
    }

    [Fact]
    public async Task SettingsApplyUsesExplicitChoicesAndReportsFailedWrites()
    {
        await PenWindowTestHost.RunAsync(false, async (window, store, root) =>
        {
            await window.ItemsReady;
            var registration = new StartupPreferenceTests.Registration();
            bool? creation = null;
            var dialog = new SettingsDialog(new Windows.StartupPreference(registration, @"C:\Apps\PennCraft.exe"),
                true, enabled => { creation = enabled; return true; });
            try
            {
                Assert.False(dialog.Startup.IsChecked);
                dialog.Startup.IsChecked = true;
                dialog.Creation.IsChecked = false;
                dialog.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.NotNull(registration.Command);
                Assert.False(creation);
                registration.Fail = true;
                dialog.Startup.IsChecked = false;
                dialog.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains("could not be fully applied", dialog.Status.Text);
                Assert.NotNull(registration.Command);
            }
            finally { dialog.Close(); }
        });
    }
}
