using System.IO;
using System.Security;

namespace PennCraft.Desktop.Items;

public enum ItemSortMode { None, Name, Type, Size, DateModified }

internal sealed record ItemSortEntry(string Path, string Name, string Type, bool Folder, long? Size, DateTime? Modified)
{
    internal static ItemSortEntry Read(string path, ItemSortMode mode)
    {
        var item = new PenItem(path);
        if (VirtualDesktopItem.IsRecycleBin(path)) return new(path, item.DisplayName, "System item", false, null, null);
        var type = System.IO.Path.GetExtension(path);
        try
        {
            var attributes = File.GetAttributes(path);
            var folder = (attributes & FileAttributes.Directory) != 0;
            if (folder) return new(path, item.DisplayName, "Folder", true, null,
                mode == ItemSortMode.DateModified ? Directory.GetLastWriteTimeUtc(path) : null);
            var file = new FileInfo(path);
            return new(path, item.DisplayName, type, false, mode == ItemSortMode.Size ? file.Length : null,
                mode == ItemSortMode.DateModified ? file.LastWriteTimeUtc : null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        { return new(path, item.DisplayName, type, false, null, null); }
    }
}

internal static class ItemSort
{
    internal static string[] Order(IEnumerable<ItemSortEntry> entries, ItemSortMode mode, bool descending)
    {
        var snapshot = entries.ToArray();
        if (mode == ItemSortMode.None) return snapshot.Select(entry => entry.Path).ToArray();
        // Folders lead; missing metadata follows known values in either direction.
        return snapshot.OrderBy(entry => !entry.Folder)
            .ThenBy(entry => mode == ItemSortMode.Size ? !entry.Size.HasValue
                : mode == ItemSortMode.DateModified && !entry.Modified.HasValue)
            .ThenBy(entry => entry, Comparer<ItemSortEntry>.Create((left, right) =>
            {
                var comparison = mode switch
                {
                    ItemSortMode.Type => StringComparer.OrdinalIgnoreCase.Compare(left.Type, right.Type),
                    ItemSortMode.Size => Nullable.Compare(left.Size, right.Size),
                    ItemSortMode.DateModified => Nullable.Compare(left.Modified, right.Modified),
                    _ => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name)
                };
                return descending ? -comparison : comparison;
            }))
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .Select(entry => entry.Path).ToArray();
    }
}
