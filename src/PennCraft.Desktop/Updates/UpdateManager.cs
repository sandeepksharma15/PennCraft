using System.IO;
using PennCraft.Desktop.Windows;
using System.Net.Http;
using System.Text.Json;

namespace PennCraft.Desktop.Updates;

/// <summary>UI-thread state machine; network and file work is asynchronous, installation is always a separate user action.</summary>
internal sealed class UpdateManager : IDisposable
{
    private readonly UpdatePreferencesStore store;
    private readonly IUpdateClient client;
    private readonly ReleaseVersion current;
    private readonly string directory;
    private readonly Func<DateTimeOffset> clock;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? operation;
    private bool disposed;
    private string? notifiedVersion;
    private DateTimeOffset notifiedAt;

    internal UpdateManager(UpdatePreferencesStore store, IUpdateClient client, ReleaseVersion current,
        UpdatePackageKind kind, string directory, Func<DateTimeOffset>? clock = null)
    {
        this.store = store; this.client = client; this.current = current; Kind = kind;
        this.directory = directory; this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        try { Preferences = store.Load(); PreferencesAvailable = true; }
        catch (Exception exception) when (Expected(exception))
        {
            Preferences = new() { AutomaticChecks = false, IncludePrereleases = current.IsPrerelease };
            Status = "Update settings could not be read. Existing records were retained. " + exception.Message;
            Diagnostics.Write(Status);
        }
    }

    internal UpdatePackageKind Kind { get; }
    internal UpdatePreferences Preferences { get; private set; }
    internal bool PreferencesAvailable { get; }
    internal bool IsBusy { get; private set; }
    internal UpdateRelease? Available { get; private set; }
    internal DownloadedUpdate? Downloaded { get; private set; }
    internal string Status { get; private set; } = "No update check yet.";
    internal event EventHandler? Changed;

    internal bool ShouldNotify => !disposed && Available is { } release
        && Preferences.AutomaticChecks && Preferences.SkippedVersion != release.Version.ToString()
        && (Preferences.RemindAfterUtc is null || clock() >= Preferences.RemindAfterUtc)
        && (notifiedVersion != release.Version.ToString() || clock() - notifiedAt >= TimeSpan.FromDays(1));

    internal void MarkNotified()
    {
        notifiedVersion = Available?.Version.ToString();
        notifiedAt = clock();
    }

    internal bool SaveOptions(bool automatic, bool prereleases)
    {
        if (IsBusy || disposed || !PreferencesAvailable) return false;
        var changedChannel = prereleases != Preferences.IncludePrereleases;
        if (!Save(Preferences with { AutomaticChecks = automatic, IncludePrereleases = prereleases,
                LastAttemptUtc = changedChannel ? null : Preferences.LastAttemptUtc })) return false;
        if (changedChannel) { Available = null; Downloaded = null; }
        Status = "Update preferences saved.";
        RaiseChanged();
        return true;
    }

    internal async Task CheckAsync(bool manual)
    {
        if (disposed || IsBusy || !PreferencesAvailable || (!manual && !Preferences.IsDue(clock()))) return;
        if (!Save(Preferences with { LastAttemptUtc = clock() })) return;
        IsBusy = true;
        Status = "Checking published PennCraft releases…";
        RaiseChanged();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operation = cancellation;
        try
        {
            var release = await client.CheckAsync(current, Preferences.IncludePrereleases, Kind, cancellation.Token);
            if (disposed) return;
            if (Available?.Version != release?.Version || Available?.Asset != release?.Asset) Downloaded = null;
            Available = release;
            Status = release is null ? $"PennCraft {current} is up to date for this update channel."
                : $"PennCraft {release.Version} is available.";
        }
        catch (Exception exception) when (Expected(exception))
        {
            if (!disposed)
            {
                Available = null; Downloaded = null;
                Status = exception is OperationCanceledException ? "Update check cancelled or timed out. Try again later."
                    : "Could not check for updates. Try again later. " + exception.Message;
                Diagnostics.Write(Status);
            }
        }
        finally { operation = null; IsBusy = false; if (!disposed) RaiseChanged(); }
    }

    internal async Task DownloadAsync(IProgress<int>? progress = null)
    {
        if (disposed || IsBusy || Available is not { } release) return;
        IsBusy = true; Downloaded = null; Status = "Downloading and verifying the update…";
        RaiseChanged();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operation = cancellation;
        try
        {
            var download = await client.DownloadAsync(release, directory, progress, cancellation.Token);
            if (disposed) return;
            Downloaded = download;
            Status = Kind == UpdatePackageKind.Installer
                ? "Download verified. Choose Install update when ready."
                : "ZIP verified. Open its folder, exit PennCraft, and extract into a fresh permanent folder. Do not mix old and new DLLs.";
        }
        catch (Exception exception) when (Expected(exception))
        {
            if (!disposed)
            {
                Status = exception is OperationCanceledException ? "Download cancelled or timed out. Nothing was installed."
                    : "The update could not be downloaded or verified. Nothing was installed. " + exception.Message;
                Diagnostics.Write(Status);
            }
        }
        finally { operation = null; IsBusy = false; if (!disposed) RaiseChanged(); }
    }

    internal void RemindLater()
    {
        if (IsBusy || disposed || Available is null) return;
        if (Save(Preferences with { RemindAfterUtc = clock().AddDays(1) }))
        { Status = "A reminder can appear tomorrow."; RaiseChanged(); }
    }

    internal void SkipVersion()
    {
        if (IsBusy || disposed || Available is null) return;
        if (Save(Preferences with { SkippedVersion = Available.Version.ToString(), RemindAfterUtc = null }))
        { Status = "This version will not trigger automatic reminders. Check now can still find it."; RaiseChanged(); }
    }

    internal void Cancel() => operation?.Cancel();
    internal void Report(string status) { Status = status; RaiseChanged(); }

    private bool Save(UpdatePreferences preferences)
    {
        if (!PreferencesAvailable) return false;
        try { store.Save(preferences); Preferences = preferences; return true; }
        catch (Exception exception) when (Expected(exception))
        {
            Status = "Update preferences could not be saved. " + exception.Message;
            Diagnostics.Write(Status);
            RaiseChanged();
            return false;
        }
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    internal static bool Expected(Exception exception) => exception is IOException or InvalidDataException or UnauthorizedAccessException
        or HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException
        or ArgumentException or System.Security.SecurityException;

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
