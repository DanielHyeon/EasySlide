using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// A screen in physical pixels: its bounds, its work area (without the taskbar), its scale (1 at 96 DPI) and its Windows
/// device name (\\.\DISPLAYn).
/// </summary>
public sealed record CaptionScreen(Rect Bounds, Rect WorkArea, double Scale, bool Primary, string Name = "");

/// <summary>
/// Where the caption settings window goes, in physical pixels: one coordinate space over screens of different scales.
/// </summary>
internal static class CaptionWindowPlacement
{
    /// <summary>The connected screens.</summary>
    public static IReadOnlyList<CaptionScreen> Screens() => [.. System.Windows.Forms.Screen.AllScreens.Select(screen => new CaptionScreen(
        Pixels(screen.Bounds), Pixels(screen.WorkingArea), Axicultus.Interop.DesktopPixels.Scale(screen.Bounds), screen.Primary, screen.DeviceName))];

    private static Rect Pixels(System.Drawing.Rectangle area) => new(area.X, area.Y, area.Width, area.Height);

    /// <summary>The screen holding the point, else the nearest one.</summary>
    internal static CaptionScreen At(Point point, IReadOnlyList<CaptionScreen> screens) =>
        screens.FirstOrDefault(screen => screen.Bounds.Contains(point))
        ?? screens.OrderBy(screen => Distance(screen.Bounds, point)).First();

    private static double Distance(Rect area, Point point)
    {
        double dx = Math.Max(0, Math.Max(area.Left - point.X, point.X - area.Right));
        double dy = Math.Max(0, Math.Max(area.Top - point.Y, point.Y - area.Bottom));
        return dx * dx + dy * dy;
    }

    /// <summary>The wanted rectangle no larger than the work area and inside it.</summary>
    internal static Rect Inside(Rect wanted, Rect work)
    {
        double width = Math.Min(wanted.Width, work.Width), height = Math.Min(wanted.Height, work.Height);
        return new(Math.Clamp(wanted.Left, work.Left, work.Right - width), Math.Clamp(wanted.Top, work.Top, work.Bottom - height), width, height);
    }

    /// <summary>The smallest a window may be on the screen: its designed minimum (WPF units), or less on a small screen.</summary>
    internal static Size Minimum(Size design, CaptionScreen screen) =>
        new(Math.Min(design.Width, screen.WorkArea.Width / screen.Scale), Math.Min(design.Height, screen.WorkArea.Height / screen.Scale));

    /// <summary>A shown window's rectangle in pixels (where it really is, maximized too); null before it has a handle.</summary>
    internal static Rect? Bounds(Window window) => Bounds(new System.Windows.Interop.WindowInteropHelper(window).Handle);

    /// <summary>A window's rectangle in pixels by its handle; null for none.</summary>
    internal static Rect? Bounds(nint handle) =>
        handle != 0 && Axicultus.Interop.DesktopWindows.GetWindowRect(handle, out var bounds) && bounds.Width > 0
            ? new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height) : null;

    /// <summary>
    /// A main window's rectangle in pixels as the key screen judges it: where it is, or, minimized, where it comes back to
    /// (Windows parks a minimized window off every monitor); null when there is no such window (not made yet, or gone).
    /// </summary>
    internal static Rect? Main(nint handle)
    {
        var window = (Windows.Win32.Foundation.HWND)handle;
        if (handle == 0 || !Windows.Win32.PInvoke.IsWindow(window)) return null;
        var placement = new Windows.Win32.UI.WindowsAndMessaging.WINDOWPLACEMENT { length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Windows.Win32.UI.WindowsAndMessaging.WINDOWPLACEMENT>() };
        if (!Windows.Win32.PInvoke.GetWindowPlacement(window, ref placement)) return Bounds(handle);
        // Maximized: its monitor (its frame reaches into the neighbour by more the higher the DPI).
        if (placement.showCmd == Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED)
            return Pixels(System.Windows.Forms.Screen.FromHandle(handle).Bounds);
        if (placement.showCmd != Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOWMINIMIZED) return Bounds(handle);
        var normal = placement.rcNormalPosition;
        // (the restore rectangle is in workspace coordinates, from the primary monitor's work area, unless a tool window)
        var origin = new Point();
        const int toolWindow = 0x80;
        if ((Windows.Win32.PInvoke.GetWindowLong(window, Windows.Win32.UI.WindowsAndMessaging.WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE) & toolWindow) == 0
            && System.Windows.Forms.Screen.PrimaryScreen is { } primary)
            origin = new Point(primary.WorkingArea.Left - primary.Bounds.Left, primary.WorkingArea.Top - primary.Bounds.Top);
        var restored = new Rect(normal.left + origin.X, normal.top + origin.Y, normal.right - normal.left, normal.bottom - normal.top);
        // Minimized from maximized: it comes back maximized on the monitor holding most of its restore rectangle, or on the
        // primary one when no monitor holds any of it (as of a monitor unplugged; the nearest is not where Windows puts it).
        if (!placement.flags.HasFlag(Windows.Win32.UI.WindowsAndMessaging.WINDOWPLACEMENT_FLAGS.WPF_RESTORETOMAXIMIZED)) return restored;
        var rectangle = new System.Drawing.Rectangle((int)restored.X, (int)restored.Y, (int)restored.Width, (int)restored.Height);
        var screens = System.Windows.Forms.Screen.AllScreens;
        return Pixels((screens.Any(s => s.Bounds.IntersectsWith(rectangle)) ? null : System.Windows.Forms.Screen.PrimaryScreen)?.Bounds
            ?? System.Windows.Forms.Screen.FromRectangle(rectangle).Bounds);
    }

    /// <summary>Puts the window at the pixel rectangle (before it is shown: no jump), with its minimum for that screen.</summary>
    internal static void Apply(Window window, Rect bounds, Size minimum)
    {
        (window.MinWidth, window.MinHeight) = (minimum.Width, minimum.Height);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        Axicultus.Interop.DesktopPixels.Place(new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle(), bounds.Left, bounds.Top, bounds.Width, bounds.Height);
    }
}
