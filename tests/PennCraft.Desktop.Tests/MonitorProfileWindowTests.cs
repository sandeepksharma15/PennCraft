using System.IO;
using System.Windows;
using System.Windows.Controls;
using PennCraft.Desktop.Windows;
using Xunit;

namespace PennCraft.Desktop.Tests;

[Collection("Pen close UI")]
public sealed class MonitorProfileWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealRecoveryTransactionRetainsHiddenFoldedContentsAndFolderConnections(bool portal)
    {
        await PenWindowTestHost.RunAsync(portal, async (window, store, root) =>
        {
            await window.LayoutReady;
            Assert.True(window.SetItemScale(1.25));
            Assert.True(window.ToggleFold());
            window.HidePen();
            var original = window.CapturePresentation();
            var metadata = store.Load();
            var display = DesktopGeometry.CaptureDisplay();
            var lost = original with { Bounds = original.Bounds with { X = 50000, Y = 50000 } };
            var recovery = DisplayRecoveryPlanner.Plan(
                new Dictionary<string, LayoutPresentation> { ["Default"] = lost }, display);
            var target = recovery["Default"];
            var workspace = new WorkspaceStore(root);
            workspace.Save(new WorkspaceSettings(1, ["Default"]));
            var transaction = new SavedLayoutTransaction(workspace);
            window.BeginLayout();
            try
            {
                Assert.True(transaction.Execute(new() { ["Default"] = original }, () =>
                {
                    window.ApplyPresentation(target);
                    return new() { ["Default"] = window.CapturePresentation() };
                }, () => window.ApplyPresentation(original)));
            }
            finally { window.EndLayout(); }
            Assert.False(window.UserVisible);
            Assert.False(window.IsVisible);
            Assert.True(window.IsFolded);
            Assert.Equal(1.25, window.ItemScale);
            Assert.Equal(metadata.Height, store.Load().Height);
            Assert.Equal(metadata.ItemPaths, store.Load().ItemPaths);
            Assert.Equal(metadata.PortalFolder, store.Load().PortalFolder);
            Assert.Equal(metadata.Title, store.Load().Title);
            Assert.Equal("keep", File.ReadAllText(Path.Combine(root, "Item.txt")));
        }, penId: "Default");
    }

    [Fact]
    public async Task ManagerLinksClearsAndRejectsBindingAfterDisplayChanged()
    {
        await PenWindowTestHost.RunAsync(false, async (window, _, root) =>
        {
            await window.ItemsReady;
            var display = DesktopGeometry.CaptureDisplay();
            var layouts = new SavedLayoutStore(Path.Combine(root, "layouts.json"));
            var saved = layouts.Add("Current setup", display.Stamp, new() { ["Default"] = window.CapturePresentation() });
            var profiles = new MonitorProfileStore(Path.Combine(root, "profiles.json"));
            var stamp = display.Stamp;
            var dialog = new MonitorProfilesDialog(profiles, layouts, display, () => stamp, window);
            try
            {
                var panel = (StackPanel)((ScrollViewer)dialog.Content).Content;
                var buttons = panel.Children.OfType<Button>().ToArray();
                Assert.True(buttons[0].IsEnabled);
                Assert.False(buttons[1].IsEnabled);
                stamp = "changed";
                buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Empty(profiles.Load());
                stamp = display.Stamp;
                buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(saved.Id, Assert.Single(profiles.Load()).LayoutId);
                Assert.True(buttons[1].IsEnabled);
                buttons[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Empty(profiles.Load());
                Assert.Equal(saved.Id, Assert.Single(layouts.Load()).Id);
            }
            finally { dialog.Close(); }
        });
    }
}
