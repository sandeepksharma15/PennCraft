using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace PennCraft.Desktop.Updates;

internal sealed record DownloadedUpdate(UpdateRelease Release, string Path);

internal static class UpdatePackage
{
    internal const long MaximumBytes = 2L * 1024 * 1024 * 1024;

    internal static void ValidateAsset(UpdateRelease release)
    {
        var asset = release.Asset;
        var suffix = asset.Kind == UpdatePackageKind.Installer ? "setup.exe" : "portable.zip";
        var name = $"PennCraft-{release.Version}-win-x64-{suffix}";
        var expected = $"https://github.com/{ReleaseCatalog.Repository}/releases/download/v{release.Version}/{name}";
        if (asset.Name != name || asset.Url.AbsoluteUri != expected || asset.Size <= 0 || asset.Size > MaximumBytes
            || asset.Sha256.Length != 64 || !asset.Sha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid update package identity.");
    }

    internal static async Task<FileStream> OpenVerifiedAsync(DownloadedUpdate update, CancellationToken cancellation)
    {
        ValidateAsset(update.Release);
        if (!Path.IsPathFullyQualified(update.Path) || Path.GetFileName(update.Path) != update.Release.Asset.Name)
            throw new InvalidDataException("Invalid downloaded update path.");
        var stream = new FileStream(update.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        try
        {
            if (stream.Length != update.Release.Asset.Size) throw new InvalidDataException("The downloaded package changed. Download it again.");
            var hash = await SHA256.HashDataAsync(stream, cancellation);
            if (!Convert.ToHexString(hash).Equals(update.Release.Asset.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded package changed. Download it again.");
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }
}

/// <summary>Retains a verified read lease through process launch, preventing replacement between verification and execution.</summary>
internal sealed class PreparedInstaller : IDisposable
{
    private readonly DownloadedUpdate update;
    private readonly FileStream lease;
    private PreparedInstaller(DownloadedUpdate update, FileStream lease) { this.update = update; this.lease = lease; }
    internal string Path => update.Path;
    internal static async Task<PreparedInstaller> PrepareAsync(DownloadedUpdate update, CancellationToken cancellation)
    {
        if (update.Release.Asset.Kind != UpdatePackageKind.Installer) throw new InvalidOperationException("Portable updates are replaced manually.");
        return new(update, await UpdatePackage.OpenVerifiedAsync(update, cancellation));
    }

    internal void Start(string installationDirectory)
    {
        using var process = Process.Start(StartInfo(installationDirectory)) ?? throw new InvalidOperationException("Windows could not start setup.");
    }

    internal ProcessStartInfo StartInfo(string installationDirectory)
    {
        if (!System.IO.Path.IsPathFullyQualified(installationDirectory))
            throw new ArgumentException("The installation folder must be absolute.", nameof(installationDirectory));
        var start = new ProcessStartInfo(Path) { UseShellExecute = true };
        start.ArgumentList.Add("/NORESTART");
        start.ArgumentList.Add("/DIR=" + installationDirectory.TrimEnd(System.IO.Path.DirectorySeparatorChar));
        return start;
    }

    public void Dispose() => lease.Dispose();
}
