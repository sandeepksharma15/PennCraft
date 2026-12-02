using System.IO;
using System.Windows;
using System.Windows.Controls;
using PennCraft.Desktop.Updates;
using Xunit;

namespace PennCraft.Desktop.Tests;

[Collection("Pen close UI")]
public sealed class UpdateWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateControlsRequireExplicitDownloadAndRespectPackageKind(bool portable)
    {
        await PenWindowTestHost.RunAsync(false, async (window, store, root) =>
        {
            await window.ItemsReady;
            var kind = portable ? UpdatePackageKind.Portable : UpdatePackageKind.Installer;
            var client = new UpdateManagerTests.Client { Release = UpdateTestData.Release(kind: kind) };
            using var manager = new UpdateManager(new(Path.Combine(root, "updates.json"), true), client,
                ReleaseVersion.Parse("0.1.0-beta.2")!, kind, root);
            var installed = false;
            using var panel = new UpdateSettingsPanel(manager, _ => installed = true);
            Assert.True(panel.Check.IsEnabled);
            Assert.False(panel.Download.IsEnabled);
            await manager.CheckAsync(true);
            Assert.True(panel.Download.IsEnabled);
            Assert.Null(manager.Downloaded);
            Assert.False(installed);
            await manager.DownloadAsync();
            Assert.True(panel.Install.IsEnabled);
            Assert.Equal(portable ? Visibility.Collapsed : Visibility.Visible, panel.Install.Visibility);
            Assert.Equal(portable ? Visibility.Visible : Visibility.Collapsed, panel.Folder.Visibility);
            panel.Automatic.IsChecked = false;
            Assert.False(panel.Check.IsEnabled);
            Assert.False(panel.Install.IsEnabled);
            Assert.True(panel.SaveOptions());
            Assert.True(panel.Check.IsEnabled);
            if (!portable) panel.Install.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(!portable, installed);
            Assert.Equal("keep", File.ReadAllText(Path.Combine(root, "Item.txt")));
        });
    }

    [Fact]
    public async Task UpdateFlushRejectsBusyOperationsAndFailedSettingsWrites()
    {
        await PenWindowTestHost.RunAsync(false, async (window, store, root) =>
        {
            await window.ItemsReady;
            Assert.True(window.FlushBeforeUpdate());
            window.ReserveTransfer();
            Assert.False(window.FlushBeforeUpdate());
            window.ReleaseTransfer();
            using var locked = new FileStream(Path.Combine(root, "pen.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.False(window.FlushBeforeUpdate());
            Assert.Equal("keep", File.ReadAllText(Path.Combine(root, "Item.txt")));
        });
    }
}
