using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace PennCraft.Desktop.Windows;

internal sealed partial class ShellIconLoader
{
    internal static uint RecycleBinIconId(long itemCount) => itemCount > 0 ? 32u : 31u;

    private static BitmapSource? LoadRecycleBinIcon()
    {
        var query = new RecycleBinInfo { Size = (uint)Marshal.SizeOf<RecycleBinInfo>() };
        // Query every volume for the current user; do not cache a namespace icon indefinitely.
        Marshal.ThrowExceptionForHR(SHQueryRecycleBin(null, ref query));
        var stock = new StockIconInfo { Size = (uint)Marshal.SizeOf<StockIconInfo>() };
        try
        {
            Marshal.ThrowExceptionForHR(SHGetStockIconInfo(RecycleBinIconId(query.Items), 0x100, ref stock));
            if (stock.Icon == 0) return null;
            var bitmap = Imaging.CreateBitmapSourceFromHIcon(stock.Icon, Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(32, 32));
            bitmap.Freeze();
            return bitmap;
        }
        finally { if (stock.Icon != 0) DestroyIcon(stock.Icon); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RecycleBinInfo
    {
        public uint Size;
        public long Bytes;
        public long Items;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct StockIconInfo
    {
        public uint Size;
        public nint Icon;
        public int SystemImageIndex;
        public int IconIndex;
        public fixed char Path[260];
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBin(string? root, ref RecycleBinInfo info);

    [LibraryImport("shell32.dll")]
    private static partial int SHGetStockIconInfo(uint id, uint flags, ref StockIconInfo info);
}
