using System.IO;
using System.Net;
using System.Net.Http;
using PennCraft.Desktop.Updates;
using Xunit;

namespace PennCraft.Desktop.Tests;

public sealed class UpdateDownloadTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "PennCraft-update-tests", Guid.NewGuid().ToString("N"));
    public UpdateDownloadTests() => Directory.CreateDirectory(root);

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request, cancellationToken);
    }

    private sealed class NonSeekable(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public async Task VerifiedDownloadIsRecheckedAndHeldAgainstModificationBeforeInstallerHandoff()
    {
        byte[] bytes = [1, 2, 3, 4];
        var release = UpdateTestData.Release(bytes);
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) })));
        var download = await new UpdateClient(http).DownloadAsync(release, root, null, CancellationToken.None);
        Assert.Equal(bytes, File.ReadAllBytes(download.Path));
        using (var prepared = await PreparedInstaller.PrepareAsync(download, CancellationToken.None))
        {
            Assert.Throws<IOException>(() => File.WriteAllBytes(download.Path, [5, 6, 7, 8]));
            var start = prepared.StartInfo(@"C:\Apps with spaces\PennCraft");
            Assert.Equal(download.Path, start.FileName);
            Assert.True(start.UseShellExecute);
            Assert.Equal(new[] { "/NORESTART", @"/DIR=C:\Apps with spaces\PennCraft" }, start.ArgumentList);
            Assert.Throws<ArgumentException>(() => prepared.StartInfo("relative"));
        }
        File.WriteAllBytes(download.Path, [5, 6, 7, 8]);
        await Assert.ThrowsAsync<InvalidDataException>(() => PreparedInstaller.PrepareAsync(download, CancellationToken.None));
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("size")]
    [InlineData("oversize")]
    [InlineData("truncated")]
    public async Task CorruptOrIncompleteDownloadsNeverBecomeUsablePackages(string failure)
    {
        byte[] original = [1, 2, 3, 4];
        byte[] actual = failure switch { "oversize" => [1, 2, 3, 4, 5], "truncated" => [1, 2], "size" => [1, 2, 3], _ => [9, 9, 9, 9] };
        using var http = new HttpClient(new Handler((_, _) =>
        {
            HttpContent content = failure == "size" ? new ByteArrayContent(actual) : new StreamContent(new NonSeekable(actual));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }));
        await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateClient(http).DownloadAsync(UpdateTestData.Release(original), root, null, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetDirectories(root));
    }

    [Fact]
    public async Task RedirectsAreLimitedToApprovedHttpsAssetHosts()
    {
        using var http = new HttpClient(new Handler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new Uri("https://example.com/setup.exe");
            return Task.FromResult(response);
        }));
        await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateClient(http).DownloadAsync(UpdateTestData.Release(), root, null, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetDirectories(root));
        Assert.True(UpdateClient.AssetHost("release-assets.githubusercontent.com"));
        Assert.False(UpdateClient.AssetHost("github.com.example.com"));
    }

    [Fact]
    public async Task PublishedFeedUsesOfficialEndpointAndCancellationIsHonored()
    {
        using var http = new HttpClient(new Handler((request, cancellation) =>
        {
            Assert.Equal(ReleaseCatalog.ApiUrl, request.RequestUri!.AbsoluteUri);
            Assert.False(request.Headers.Contains("Authorization"));
            cancellation.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(UpdateTestData.Catalog(UpdateTestData.JsonRelease())) });
        }));
        var client = new UpdateClient(http);
        Assert.NotNull(await client.CheckAsync(ReleaseVersion.Parse("0.1.0-beta.2")!, true, UpdatePackageKind.Installer, CancellationToken.None));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.CheckAsync(ReleaseVersion.Parse("0.1.0-beta.2")!, true,
            UpdatePackageKind.Installer, cancelled.Token));
    }

    [Fact]
    public async Task MetadataIsBoundedAndApiRedirectsAreRejected()
    {
        using var large = new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent(new byte[2 * 1024 * 1024 + 1]) })));
        await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateClient(large).CheckAsync(
            ReleaseVersion.Parse("0.1.0-beta.2")!, true, UpdatePackageKind.Installer, CancellationToken.None));
        using var redirect = new HttpClient(new Handler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new Uri("https://example.com/releases");
            return Task.FromResult(response);
        }));
        await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateClient(redirect).CheckAsync(
            ReleaseVersion.Parse("0.1.0-beta.2")!, true, UpdatePackageKind.Installer, CancellationToken.None));
    }

    private sealed class CancellingStream(CancellationTokenSource cancellation) : MemoryStream(new byte[100000])
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            var result = base.ReadAsync(buffer, token);
            cancellation.Cancel();
            return result;
        }
    }

    [Fact]
    public async Task CancellingAnActiveDownloadRemovesItsPartialFile()
    {
        using var cancellation = new CancellationTokenSource();
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StreamContent(new CancellingStream(cancellation)) })));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new UpdateClient(http).DownloadAsync(
            UpdateTestData.Release(new byte[100000]), root, null, cancellation.Token));
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetDirectories(root));
    }

    [Fact]
    public async Task PortableDownloadCannotBecomeAnInstaller()
    {
        var release = UpdateTestData.Release(kind: UpdatePackageKind.Portable);
        await Assert.ThrowsAsync<InvalidOperationException>(() => PreparedInstaller.PrepareAsync(new(release, "unused"), CancellationToken.None));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
