using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace PennCraft.Desktop.Updates;

internal interface IUpdateClient
{
    Task<UpdateRelease?> CheckAsync(ReleaseVersion current, bool includePrereleases, UpdatePackageKind kind, CancellationToken cancellation);
    Task<DownloadedUpdate> DownloadAsync(UpdateRelease release, string directory, IProgress<int>? progress, CancellationToken cancellation);
}

/// <summary>No credentials, arbitrary feeds or redirects outside GitHub's asset hosts.</summary>
internal sealed class UpdateClient(HttpClient http) : IUpdateClient
{
    internal static HttpClient CreateHttpClient() => new(new HttpClientHandler
    {
        AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public async Task<UpdateRelease?> CheckAsync(ReleaseVersion current, bool includePrereleases, UpdatePackageKind kind, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await GetAsync(new Uri(ReleaseCatalog.ApiUrl), false, timeout.Token).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        using var memory = new MemoryStream();
        await CopyBoundedAsync(stream, memory, 2 * 1024 * 1024, null, null, timeout.Token).ConfigureAwait(false);
        return ReleaseCatalog.Select(Encoding.UTF8.GetString(memory.ToArray()), current, includePrereleases, kind);
    }

    public async Task<DownloadedUpdate> DownloadAsync(UpdateRelease release, string directory, IProgress<int>? progress, CancellationToken cancellation)
    {
        var asset = release.Asset;
        UpdatePackage.ValidateAsset(release);
        var staging = Path.Combine(directory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var temporary = Path.Combine(staging, asset.Name + ".partial");
        var destination = Path.Combine(staging, asset.Name);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        try
        {
            using var response = await GetAsync(asset.Url, true, timeout.Token).ConfigureAwait(false);
            if (response.Content.Headers.ContentLength is { } length && length != asset.Size)
                throw new InvalidDataException("The update size does not match the published release.");
            await using (var source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
            await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var copied = await CopyBoundedAsync(source, target, asset.Size, hash,
                    new DownloadProgress(progress, asset.Size), timeout.Token).ConfigureAwait(false);
                if (copied != asset.Size || !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), asset.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The update failed SHA-256 or size verification. Nothing was installed.");
                await target.FlushAsync(timeout.Token).ConfigureAwait(false);
            }
            File.Move(temporary, destination);
            progress?.Report(100);
            return new(release, destination);
        }
        finally
        {
            // Only the partial file created by this attempt. Verified downloads are kept for explicit use.
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (!File.Exists(destination))
            {
                // Delete only this attempt's empty directory; never recursively delete cache contents.
                try { Directory.Delete(staging); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private async Task<HttpResponseMessage> GetAsync(Uri uri, bool asset, CancellationToken cancellation)
    {
        for (var redirects = 0; redirects <= 5; redirects++)
        {
            if (uri.Scheme != "https" || !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort
                || (asset ? !AssetHost(uri.Host) : uri.AbsoluteUri != ReleaseCatalog.ApiUrl))
                throw new InvalidDataException("An update request was redirected outside the approved source.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("PennCraft/" + AppInfo.Version);
            if (!asset)
            {
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            }
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                var next = new Uri(uri, location);
                response.Dispose();
                uri = next;
                continue;
            }
            try { response.EnsureSuccessStatusCode(); return response; }
            catch { response.Dispose(); throw; }
        }
        throw new InvalidDataException("Too many update download redirects.");
    }

    internal static bool AssetHost(string host) => host is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";

    private sealed class DownloadProgress(IProgress<int>? progress, long size) : IProgress<long>
    {
        private int lastPercent = -1;
        public void Report(long bytes)
        {
            var percent = (int)(bytes * 100 / size);
            if (percent == lastPercent) return;
            lastPercent = percent;
            progress?.Report(percent);
        }
    }

    private static async Task<long> CopyBoundedAsync(Stream source, Stream target, long maximum, IncrementalHash? hash,
        IProgress<long>? progress, CancellationToken cancellation)
    {
        var buffer = new byte[65536];
        long total = 0;
        int count;
        while ((count = await source.ReadAsync(buffer.AsMemory(), cancellation).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > maximum) throw new InvalidDataException("The update response exceeds its permitted size.");
            hash?.AppendData(buffer, 0, count);
            await target.WriteAsync(buffer.AsMemory(0, count), cancellation).ConfigureAwait(false);
            progress?.Report(total);
        }
        return total;
    }
}
