using System.IO;
using PennCraft.Desktop.Updates;
using Xunit;

namespace PennCraft.Desktop.Tests;

public sealed class UpdateManagerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "PennCraft-update-manager-tests", Guid.NewGuid().ToString("N"));
    private readonly DateTimeOffset initial = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private DateTimeOffset now;
    public UpdateManagerTests() { Directory.CreateDirectory(root); now = initial; }

    internal sealed class Client : IUpdateClient
    {
        internal int Checks;
        internal Exception? Error;
        internal Func<CancellationToken, Task<UpdateRelease?>>? Check;
        internal UpdateRelease? Release = UpdateTestData.Release();
        public async Task<UpdateRelease?> CheckAsync(ReleaseVersion current, bool includePrereleases, UpdatePackageKind kind, CancellationToken cancellation)
        {
            Checks++;
            if (Error is not null) throw Error;
            return Check is null ? Release : await Check(cancellation);
        }
        public Task<DownloadedUpdate> DownloadAsync(UpdateRelease release, string directory, IProgress<int>? progress, CancellationToken cancellation)
        {
            if (Error is not null) throw Error;
            return Task.FromResult(new DownloadedUpdate(release, Path.Combine(directory, release.Asset.Name)));
        }
    }

    private UpdatePreferencesStore CreateStore() => new(Path.Combine(root, "updates.json"), true);
    private UpdateManager Manager(Client client) => new(CreateStore(), client, ReleaseVersion.Parse("0.1.0-beta.2")!,
        UpdatePackageKind.Installer, root, () => now);

    [Fact]
    public void StableBuildDefaultsExcludeBetasAndAllAttemptsAreOffWhenDisabled()
    {
        var store = new UpdatePreferencesStore(Path.Combine(root, "stable.json"), false);
        Assert.False(store.Load().IncludePrereleases);
        Assert.True(store.Load().AutomaticChecks);
        Assert.False((store.Load() with { AutomaticChecks = false }).IsDue(now));
    }

    [Fact]
    public async Task DailySchedulePersistsAcrossRestartsAndManualCheckBypassesIt()
    {
        var client = new Client();
        using (var manager = Manager(client))
        {
            Assert.True(manager.Preferences.AutomaticChecks);
            Assert.True(manager.Preferences.IncludePrereleases);
            await manager.CheckAsync(false);
            await manager.CheckAsync(false);
            Assert.Equal(1, client.Checks);
            await manager.CheckAsync(true);
            Assert.Equal(2, client.Checks);
        }
        using var restarted = Manager(client);
        await restarted.CheckAsync(false);
        Assert.Equal(2, client.Checks);
        now = now.AddDays(1);
        await restarted.CheckAsync(false);
        Assert.Equal(3, client.Checks);
        now = initial.AddDays(-1); // A backwards clock must not suppress checks indefinitely.
        await restarted.CheckAsync(false);
        Assert.Equal(4, client.Checks);
        Assert.True(restarted.SaveOptions(false, true));
        now = now.AddDays(2);
        await restarted.CheckAsync(false);
        Assert.Equal(4, client.Checks);
    }

    [Fact]
    public async Task RemindersAndSkippedVersionsPersistButNewerReleasesCanNotify()
    {
        var client = new Client();
        using (var manager = Manager(client))
        {
            await manager.CheckAsync(true);
            Assert.True(manager.ShouldNotify);
            manager.MarkNotified();
            Assert.False(manager.ShouldNotify);
            manager.RemindLater();
            Assert.False(manager.ShouldNotify);
        }
        using var restarted = Manager(client);
        await restarted.CheckAsync(true);
        Assert.False(restarted.ShouldNotify);
        now = now.AddDays(1);
        Assert.True(restarted.ShouldNotify);
        restarted.SkipVersion();
        Assert.False(restarted.ShouldNotify);
        await restarted.CheckAsync(true);
        Assert.NotNull(restarted.Available);
        Assert.False(restarted.ShouldNotify);
        client.Release = UpdateTestData.Release(version: "0.1.0-beta.4");
        await restarted.CheckAsync(true);
        Assert.True(restarted.ShouldNotify);
    }

    [Fact]
    public async Task FailedChecksAreThrottledAndDoNotLeaveBusyStateOrDownloads()
    {
        var client = new Client { Error = new IOException("Offline") };
        using var manager = Manager(client);
        await manager.CheckAsync(false);
        Assert.False(manager.IsBusy);
        Assert.Contains("Could not check", manager.Status);
        await manager.CheckAsync(false);
        Assert.Equal(1, client.Checks);
        client.Error = null;
        await manager.CheckAsync(true);
        await manager.DownloadAsync();
        Assert.NotNull(manager.Downloaded);
        client.Error = new InvalidDataException("Wrong hash");
        await manager.DownloadAsync();
        Assert.Null(manager.Downloaded);
        Assert.Contains("Nothing was installed", manager.Status);
        Assert.False(manager.IsBusy);
    }

    [Fact]
    public async Task UnexpectedUpdaterFailuresRemainInsideTheOptionalFeature()
    {
        var client = new Client { Error = new System.Security.Cryptography.CryptographicException("Provider unavailable") };
        using var manager = Manager(client);
        await manager.CheckAsync(true);
        Assert.False(manager.IsBusy);
        Assert.Null(manager.Available);
        Assert.Contains("Could not check", manager.Status);
        client.Error = null;
        await manager.CheckAsync(true);
        client.Error = new System.Security.Cryptography.CryptographicException("Provider unavailable");
        await manager.DownloadAsync();
        Assert.False(manager.IsBusy);
        Assert.Null(manager.Downloaded);
        Assert.Contains("Nothing was installed", manager.Status);
    }

    [Fact]
    public async Task ConcurrentChecksAreCoalescedAndCancellationLeavesAppUsable()
    {
        var pending = new TaskCompletionSource<UpdateRelease?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new Client { Check = token => pending.Task.WaitAsync(token) };
        using var manager = Manager(client);
        var first = manager.CheckAsync(true);
        await manager.CheckAsync(true);
        Assert.Equal(1, client.Checks);
        Assert.False(manager.SaveOptions(false, false));
        manager.Cancel();
        await first;
        Assert.False(manager.IsBusy);
        Assert.Contains("cancelled", manager.Status);
        client.Check = null;
        await manager.CheckAsync(true);
        Assert.NotNull(manager.Available);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{bad json")]
    [InlineData("{\"Version\":9,\"AutomaticChecks\":true,\"IncludePrereleases\":true}")]
    public async Task CorruptPreferencesAreRetainedAndNeverEnableBackgroundChecks(string contents)
    {
        var file = Path.Combine(root, "updates.json");
        File.WriteAllText(file, contents);
        var client = new Client();
        using var manager = Manager(client);
        Assert.False(manager.PreferencesAvailable);
        await manager.CheckAsync(false);
        Assert.Equal(0, client.Checks);
        Assert.False(manager.SaveOptions(true, true));
        Assert.Equal(contents, File.ReadAllText(file));
    }

    [Fact]
    public async Task ChannelChangesInvalidateDownloadsAndFailedWritesKeepOptions()
    {
        var client = new Client();
        using var manager = Manager(client);
        await manager.CheckAsync(true);
        await manager.DownloadAsync();
        Assert.True(manager.SaveOptions(true, false));
        Assert.Null(manager.Available);
        Assert.Null(manager.Downloaded);
        var previous = File.ReadAllText(Path.Combine(root, "updates.json"));
        using (var locked = new FileStream(Path.Combine(root, "updates.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.False(manager.SaveOptions(false, true));
        Assert.True(manager.Preferences.AutomaticChecks);
        Assert.False(manager.Preferences.IncludePrereleases);
        Assert.Equal(previous, File.ReadAllText(Path.Combine(root, "updates.json")));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
