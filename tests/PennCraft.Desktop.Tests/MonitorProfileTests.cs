using System.IO;
using System.Text.Json;
using System.Windows;
using Xunit;

namespace PennCraft.Desktop.Tests;

public sealed class MonitorProfileTests
{
    private static DisplayConfiguration Display(double scale = 1) => new([
        new("primary", new Rect(0, 0, 1920, 1080), new Rect(0, 0, 1920, 1040), scale)]);
    private static LayoutPresentation Pen(Rect bounds, bool visible = true, bool folded = false) =>
        LayoutPresentation.Capture(new PenSettings { IsVisible = visible, IsFolded = folded }, bounds);

    [Fact]
    public void ProfileBindingsPersistIndependentlyAndNeverModifySavedLayouts()
    {
        WithRoot(root =>
        {
            var library = new SavedLayoutStore(Path.Combine(root, "layouts.json"));
            var first = library.Add("Docked", Display().Stamp, new() { ["Default"] = Pen(new Rect(100, 100, 600, 300)) });
            var second = library.Add("Laptop", Display(1.5).Stamp, first.Pens);
            var bytes = File.ReadAllText(Path.Combine(root, "layouts.json"));
            var path = Path.Combine(root, "profiles.json");
            var store = new MonitorProfileStore(path);
            store.Bind(first.DisplayStamp, first);
            store.Bind(second.DisplayStamp, second);
            Assert.Equal(2, new MonitorProfileStore(path).Load().Length);
            var replacement = library.Add("Docked alternative", first.DisplayStamp, first.Pens);
            var unchangedLibrary = File.ReadAllText(Path.Combine(root, "layouts.json"));
            store.Bind(first.DisplayStamp, replacement);
            Assert.Equal(replacement.Id, store.Load().Single(profile => profile.DisplayStamp == first.DisplayStamp).LayoutId);
            store.Remove(first.DisplayStamp);
            Assert.Equal(second.Id, Assert.Single(store.Load()).LayoutId);
            Assert.Equal(unchangedLibrary, File.ReadAllText(Path.Combine(root, "layouts.json")));
            Assert.Contains("Docked", bytes);
            Assert.Throws<InvalidDataException>(() => store.Bind("different", first));
        });
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("{}")]
    [InlineData("{\"Version\":2,\"Profiles\":[]}")]
    [InlineData("{\"Version\":1,\"Profiles\":[null]}")]
    public void InvalidProfileCatalogsAreRetained(string contents)
    {
        WithRoot(root =>
        {
            var path = Path.Combine(root, "profiles.json");
            File.WriteAllText(path, contents);
            var store = new MonitorProfileStore(path);
            var failure = Record.Exception(() => store.Remove("any"));
            Assert.True(failure is JsonException or InvalidDataException);
            Assert.Equal(contents, File.ReadAllText(path));
        });
    }

    [Fact]
    public void FailedProfileWritesRetainPreviousBinding()
    {
        WithRoot(root =>
        {
            var path = Path.Combine(root, "profiles.json");
            var store = new MonitorProfileStore(path);
            var layout = new SavedLayout(Guid.NewGuid().ToString("N"), "Work", Display().Stamp,
                new() { ["Default"] = Pen(new Rect(100, 100, 600, 300)) });
            store.Bind(layout.DisplayStamp, layout);
            var bytes = File.ReadAllText(path);
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var failure = Record.Exception(() => store.Remove(layout.DisplayStamp));
                Assert.True(failure is IOException or UnauthorizedAccessException);
            }
            Assert.Equal(bytes, File.ReadAllText(path));
        });
    }

    [Fact]
    public void ChangeTrackerDebouncesDefersBusyChangesAndOffersOncePerArrival()
    {
        var tracker = new DisplayChangeTracker();
        Assert.False(tracker.Observe("A"));
        Assert.True(tracker.Observe("A"));
        Assert.True(tracker.Observe("A")); // Busy: no completion yet.
        tracker.Complete("A");
        Assert.False(tracker.Observe("A"));
        Assert.False(tracker.Observe("B"));
        Assert.False(tracker.Observe("A")); // Brief disconnect was not stable.
        Assert.False(tracker.Observe("A"));
        Assert.False(tracker.Observe("B"));
        Assert.True(tracker.Observe("B"));
        Assert.False(tracker.Observe("C"));
        tracker.Complete("B"); // A stale dialog cannot complete the new setup.
        Assert.True(tracker.Observe("C"));
        tracker.Complete("C");
        Assert.False(tracker.Observe("A"));
        Assert.True(tracker.Observe("A")); // Returning configuration is a new arrival.
    }

    [Fact]
    public void UnavailableDisplayQueriesRequireFreshStableSamples()
    {
        var tracker = new DisplayChangeTracker();
        tracker.Observe("A");
        Assert.True(tracker.Observe("A"));
        tracker.Complete("A");
        tracker.Unavailable();
        Assert.False(tracker.Observe("A"));
        Assert.True(tracker.Observe("A")); // Recovery is retried after fresh stable reads.
        Assert.False(tracker.IsNewSetup); // The same configuration must not repeat a declined profile offer.
        tracker.Complete("A");
        Assert.False(tracker.Observe("A"));
        Assert.False(tracker.Observe("B"));
        Assert.True(tracker.Observe("B"));
        Assert.True(tracker.IsNewSetup);
    }

    [Fact]
    public void FingerprintRetainsSavedLayoutFormatAndTracksDpiWorkAreaAndPositions()
    {
        var display = Display();
        Assert.Equal("primary:0,0,1920,1080:0,0,1920,1040:1", display.Stamp);
        Assert.NotEqual(display.Stamp, Display(1.25).Stamp);
        Assert.NotEqual(display.Stamp, new DisplayConfiguration([
            display.Monitors[0] with { WorkArea = new Rect(0, 0, 1920, 1000) }]).Stamp);
        var other = new MonitorArea("secondary", new Rect(-1920, 0, 1920, 1080), new Rect(-1920, 0, 1920, 1040), 1.5);
        Assert.Equal(new DisplayConfiguration([other, display.Monitors[0]]).Stamp,
            new DisplayConfiguration([display.Monitors[0], other]).Stamp);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void DisconnectRecoveryPreservesHiddenFoldedAndItemScaleState(bool visible, bool folded)
    {
        var original = Pen(new Rect(2500, 100, 600, folded ? 36 : 300), visible, folded) with { ItemScale = 1.5 };
        var plan = DisplayRecoveryPlanner.Plan(new Dictionary<string, LayoutPresentation> { ["Default"] = original }, Display());
        var recovered = plan["Default"];
        Assert.True(Display().Monitors[0].WorkArea.Contains(recovered.Bounds.ToRect()));
        Assert.Equal(visible, recovered.IsVisible);
        Assert.Equal(folded, recovered.IsFolded);
        Assert.Equal(original.ItemScale, recovered.ItemScale);
        Assert.Equal(original.Height, recovered.Height);
        Assert.Empty(DisplayRecoveryPlanner.Plan(new Dictionary<string, LayoutPresentation> { ["Default"] = recovered }, Display()));
        Assert.Equal(2500, original.Bounds.X);
    }

    [Fact]
    public void ReachableHeadersStayPutIncludingNegativeMonitorCoordinates()
    {
        var display = new DisplayConfiguration([
            new("left", new Rect(-1920, -100, 1920, 1080), new Rect(-1920, -100, 1920, 1040), 1),
            Display().Monitors[0]]);
        var current = new Dictionary<string, LayoutPresentation>
        {
            ["Default"] = Pen(new Rect(-1800, 0, 600, 1500)),
            [Guid.NewGuid().ToString("N")] = Pen(new Rect(100, 100, 600, 300))
        };
        Assert.Empty(DisplayRecoveryPlanner.Plan(current, display));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void OversizedLostWindowsFitDestinationAndRespectMinimums(double scale)
    {
        var area = new Rect(0, 0, 800, 600);
        var display = new DisplayConfiguration([new("small", area, area, scale)]);
        var original = Pen(new Rect(5000, 0, 1800, 1500)) with { Width = 1200, Height = 1000 };
        var result = DisplayRecoveryPlanner.Plan(new Dictionary<string, LayoutPresentation> { ["Default"] = original }, display)["Default"];
        Assert.True(area.Contains(result.Bounds.ToRect()));
        Assert.True(result.Width >= PenSettings.MinimumWidth);
        Assert.True(result.Height >= PenSettings.MinimumHeight);
        Assert.True(result.Width * scale <= area.Width);
        Assert.True(result.Height * scale <= area.Height);
    }

    [Fact]
    public void TinyWorkAreasRetainMinimumSizeAndAnchorHeaderWithoutRepeatedChanges()
    {
        var area = new Rect(0, 0, 200, 80);
        var display = new DisplayConfiguration([new("tiny", area, area, 1)]);
        var current = new Dictionary<string, LayoutPresentation> { ["Default"] = Pen(new Rect(4000, 4000, 600, 300)) };
        var result = DisplayRecoveryPlanner.Plan(current, display)["Default"];
        Assert.Equal(area.Location, result.Bounds.ToRect().Location);
        Assert.Equal(PenSettings.MinimumWidth, result.Width);
        Assert.Equal(PenSettings.MinimumHeight, result.Height);
        Assert.Empty(DisplayRecoveryPlanner.Plan(new Dictionary<string, LayoutPresentation> { ["Default"] = result }, display));
    }

    [Fact]
    public void MatchingPresentationDoesNotPromptAndNewOrDeletedPensDoNotForceSwitch()
    {
        var original = Pen(new Rect(100, 100, 600, 300));
        var deleted = Guid.NewGuid().ToString("N");
        var saved = new SavedLayout(Guid.NewGuid().ToString("N"), "Work", "stamp",
            new() { ["Default"] = original, [deleted] = original });
        var current = new Dictionary<string, LayoutPresentation>
        {
            ["Default"] = original, [Guid.NewGuid().ToString("N")] = original
        };
        Assert.False(DisplayRecoveryPlanner.NeedsRestore(saved, current));
        current["Default"] = original with { IsVisible = false };
        Assert.True(DisplayRecoveryPlanner.NeedsRestore(saved, current));
        current.Remove("Default");
        Assert.False(DisplayRecoveryPlanner.NeedsRestore(saved, current));
    }

    private static void WithRoot(Action<string> test)
    {
        var root = Path.Combine(Path.GetTempPath(), "PennCraft-profiles", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { test(root); }
        finally { Directory.Delete(root, recursive: true); }
    }
}
