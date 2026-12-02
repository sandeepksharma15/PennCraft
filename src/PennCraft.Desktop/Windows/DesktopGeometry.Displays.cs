using System.Windows;

namespace PennCraft.Desktop.Windows;

internal static partial class DesktopGeometry
{
    internal static DisplayConfiguration CaptureDisplay()
    {
        var display = new DisplayConfiguration([.. System.Windows.Forms.Screen.AllScreens.Select(screen => new MonitorArea(
            screen.DeviceName,
            new Rect(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height),
            new Rect(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height),
            LayoutScale(screen)))]);
        display.Validate();
        return display;
    }
}
