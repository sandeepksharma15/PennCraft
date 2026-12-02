using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using PennCraft.Desktop.Infrastructure;

namespace PennCraft.Desktop;

internal sealed record MonitorArea(string DeviceName, Rect Bounds, Rect WorkArea, double Scale);

internal sealed record DisplayConfiguration(MonitorArea[] Monitors)
{
    // Keep the existing saved-layout fingerprint format for backward compatibility.
    internal string Stamp => string.Join("|", Monitors.OrderBy(monitor => monitor.DeviceName, StringComparer.Ordinal)
        .Select(monitor => FormattableString.Invariant(
            $"{monitor.DeviceName}:{monitor.Bounds.X},{monitor.Bounds.Y},{monitor.Bounds.Width},{monitor.Bounds.Height}:{monitor.WorkArea.X},{monitor.WorkArea.Y},{monitor.WorkArea.Width},{monitor.WorkArea.Height}:{monitor.Scale}")));

    internal void Validate()
    {
        if (Monitors.Length == 0 || Monitors.Any(monitor => string.IsNullOrWhiteSpace(monitor.DeviceName)
            || !Finite(monitor.Bounds) || !Finite(monitor.WorkArea) || !monitor.Bounds.Contains(monitor.WorkArea)
            || !double.IsFinite(monitor.Scale) || monitor.Scale <= 0 || monitor.Scale > 16)
            || Monitors.Select(monitor => monitor.DeviceName).Distinct(StringComparer.Ordinal).Count() != Monitors.Length)
            throw new InvalidDataException("Windows could not determine a valid display configuration.");
    }

    private static bool Finite(Rect area) => !area.IsEmpty && area.Width > 0 && area.Height > 0
        && double.IsFinite(area.X) && double.IsFinite(area.Y) && double.IsFinite(area.Width) && double.IsFinite(area.Height);
}

internal sealed record MonitorProfile(
    [property: JsonRequired] string DisplayStamp, [property: JsonRequired] string LayoutId);
internal sealed record MonitorProfileCatalog(
    [property: JsonRequired] int Version, [property: JsonRequired] MonitorProfile[] Profiles);

/// <summary>One saved-layout association per exact display configuration. Never stores file membership.</summary>
internal sealed class MonitorProfileStore(string filePath)
{
    internal MonitorProfile[] Load()
    {
        if (!File.Exists(filePath)) return [];
        if (new FileInfo(filePath).LinkTarget is not null) throw new InvalidDataException("Linked monitor profile catalog.");
        var catalog = JsonSerializer.Deserialize<MonitorProfileCatalog>(File.ReadAllText(filePath));
        if (catalog is not { Version: 1, Profiles: not null } || catalog.Profiles.Length > 100
            || catalog.Profiles.Any(profile => profile is null || string.IsNullOrWhiteSpace(profile.DisplayStamp)
                || profile.DisplayStamp.Length > 16384 || !Guid.TryParseExact(profile.LayoutId, "N", out _))
            || catalog.Profiles.Select(profile => profile.DisplayStamp).Distinct(StringComparer.Ordinal).Count() != catalog.Profiles.Length)
            throw new InvalidDataException("The monitor profile catalog is invalid. It was retained.");
        return catalog.Profiles;
    }

    internal void Bind(string displayStamp, SavedLayout layout)
    {
        SavedLayoutStore.Validate(layout);
        if (layout.DisplayStamp != displayStamp) throw new InvalidDataException("Choose a layout saved for the current display configuration.");
        var profiles = Load();
        var next = profiles.Where(profile => profile.DisplayStamp != displayStamp)
            .Append(new MonitorProfile(displayStamp, layout.Id)).ToArray();
        if (next.Length > 100) throw new InvalidDataException("Remove a monitor profile before adding another (limit: 100).");
        Write(next);
    }

    internal void Remove(string displayStamp) =>
        Write([.. Load().Where(profile => profile.DisplayStamp != displayStamp)]);

    private void Write(MonitorProfile[] profiles)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        AtomicJsonFile.Write(filePath, new MonitorProfileCatalog(1, profiles));
    }
}

/// <summary>Two consecutive samples settle transient changes; pending changes survive busy operations.</summary>
internal sealed class DisplayChangeTracker
{
    private string? candidate;
    private int samples;
    private string? completed;
    private bool retryRecovery;
    internal bool IsNewSetup => candidate != completed;

    internal bool Observe(string stamp)
    {
        if (candidate != stamp) { candidate = stamp; samples = 1; }
        else samples = Math.Min(2, samples + 1);
        return samples >= 2 && (candidate != completed || retryRecovery);
    }

    internal void Unavailable()
    {
        candidate = null;
        samples = 0;
        retryRecovery = true;
    }

    internal void Complete(string stamp)
    {
        if (candidate == stamp && samples >= 2) { completed = stamp; retryRecovery = false; }
    }
}

internal static class DisplayRecoveryPlanner
{
    internal static Dictionary<string, LayoutPresentation> Plan(
        IReadOnlyDictionary<string, LayoutPresentation> current, DisplayConfiguration display)
    {
        display.Validate();
        var changes = new Dictionary<string, LayoutPresentation>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, presentation) in current)
        {
            presentation.Validate();
            var bounds = presentation.Bounds.ToRect();
            if (display.Monitors.Any(monitor => HeaderReachable(bounds, monitor))) continue;
            var destination = display.Monitors.OrderBy(monitor => Distance(bounds, monitor.WorkArea)).First();
            var area = destination.WorkArea;
            var scale = destination.Scale;
            // Preserve logical size where possible; cap oversized containers to the destination work area.
            // On exceptionally small work areas keep minimum size and anchor the header/menu at the top-left.
            var width = Math.Max(PenSettings.MinimumWidth * scale, Math.Min(presentation.Width * scale, area.Width));
            var height = presentation.IsFolded ? PenSettings.FoldedHeight * scale
                : Math.Max(PenSettings.MinimumHeight * scale, Math.Min(presentation.Height * scale, area.Height));
            width = Math.Ceiling(width);
            height = Math.Ceiling(height);
            var safe = new Rect(
                Math.Clamp(bounds.X, area.Left, Math.Max(area.Left, area.Right - width)),
                Math.Clamp(bounds.Y, area.Top, Math.Max(area.Top, area.Bottom - height)),
                width, height);
            if (safe == bounds && Math.Abs(presentation.Width - width / scale) < 0.01
                && (presentation.IsFolded || Math.Abs(presentation.Height - height / scale) < 0.01)) continue;
            changes.Add(id, presentation with
            {
                Bounds = PixelBounds.From(safe),
                Width = safe.Width / scale,
                Height = presentation.IsFolded ? presentation.Height : safe.Height / scale
            });
        }
        return changes;
    }

    private static bool HeaderReachable(Rect bounds, MonitorArea monitor)
    {
        var header = new Rect(bounds.Location,
            new Size(Math.Min(bounds.Width, PenSettings.MinimumWidth * monitor.Scale),
                Math.Min(bounds.Height, PenSettings.FoldedHeight * monitor.Scale)));
        return monitor.WorkArea.Contains(header);
    }

    private static double Distance(Rect bounds, Rect area)
    {
        var x = Math.Clamp(bounds.Left, area.Left, area.Right) - bounds.Left;
        var y = Math.Clamp(bounds.Top, area.Top, area.Bottom) - bounds.Top;
        return x * x + y * y;
    }

    internal static bool NeedsRestore(SavedLayout layout, IReadOnlyDictionary<string, LayoutPresentation> current) =>
        layout.Pens.Any(pair => current.TryGetValue(pair.Key, out var actual)
            && (pair.Value.Bounds != actual.Bounds || pair.Value.IsVisible != actual.IsVisible
                || pair.Value.IsFolded != actual.IsFolded || pair.Value.ItemScale != actual.ItemScale
                || Math.Abs(pair.Value.Width - actual.Width) > 0.01 || Math.Abs(pair.Value.Height - actual.Height) > 0.01));
}
