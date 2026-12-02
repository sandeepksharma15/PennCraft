using System.Windows.Threading;
using PennCraft.Desktop.Items;

namespace PennCraft.Desktop;

public partial class MainWindow
{
    private readonly DispatcherTimer itemPresentationTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool presentationRefreshBusy;
    private bool recycleRefreshBusy;
    private int sortRevision;
    private Task sortRefresh = Task.CompletedTask;
    private bool sortRequested;
    internal Action? SettingsRequested { get; set; }

    private void StartItemPresentation()
    {
        itemPresentationTimer.Tick += async (_, _) => await RefreshItemPresentationAsync();
        itemPresentationTimer.Start();
    }

    internal bool SetItemSort(ItemSortMode mode, bool descending)
    {
        if (!Enum.IsDefined(mode)) return false;
        return ChangePresentation(previous => previous with { SortMode = mode, SortDescending = descending }, () =>
        {
            sortRevision++;
            RefreshItemViews();
        });
    }

    internal async Task RefreshItemPresentationAsync()
    {
        if (itemsDisposed || presentationRefreshBusy || !CanChangePresentation) return;
        presentationRefreshBusy = true;
        try
        {
            await ApplyItemSortAsync();
            if (!itemsDisposed && items.FirstOrDefault(item => VirtualDesktopItem.IsRecycleBin(item.Path)) is { } recycle
                && !recycleRefreshBusy)
            {
                recycleRefreshBusy = true;
                try { await LoadItemIconAsync(recycle); }
                finally { recycleRefreshBusy = false; }
            }
        }
        finally { presentationRefreshBusy = false; }
    }

    private Task ApplyItemSortAsync()
    {
        // Share in-flight work and coalesce changes while a slow provider is being read.
        sortRequested = true;
        if (!sortRefresh.IsCompleted) return sortRefresh;
        return sortRefresh = DrainSortRequestsAsync();
    }

    private async Task DrainSortRequestsAsync()
    {
        while (sortRequested && !itemsDisposed)
        {
            sortRequested = false;
            await SortItemsAsync();
        }
    }

    private async Task SortItemsAsync()
    {
        if (itemsDisposed || settings.SortMode == ItemSortMode.None || !CanChangePresentation) return;
        var revision = ++sortRevision;
        var mode = settings.SortMode;
        var descending = settings.SortDescending;
        var paths = DisplayPaths.ToArray();
        var ordered = await Task.Run(() => ItemSort.Order(paths.Select(path => ItemSortEntry.Read(path, mode)), mode, descending));
        if (itemsDisposed || revision != sortRevision || !CanChangePresentation || !paths.SequenceEqual(DisplayPaths)) return;
        ReorderItemViews(ordered);
    }

    private void ReorderItemViews(string[] paths)
    {
        var existing = items.ToDictionary(item => item.Path, StringComparer.OrdinalIgnoreCase);
        if (existing.Count != paths.Length || paths.Any(path => !existing.ContainsKey(path))) return;
        for (var index = 0; index < paths.Length; index++)
        {
            var current = items.IndexOf(existing[paths[index]]);
            if (current != index) items.Move(current, index);
        }
    }
}
