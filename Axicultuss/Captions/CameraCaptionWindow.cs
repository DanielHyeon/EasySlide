#nullable enable
using System;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using Axicultus.Interop;
using Axicultus.Wpf.Captions;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Axicultus.Captions;

/// <summary>When and where the camera caption is over the show window (a047 design 2.13, 2h).</summary>
internal static class CameraCaptionRules
{
    /// <summary>
    /// Shown only while the show runs with its window up, the screen is not black, and the session has a caption for the
    /// camera (CaptionSession.HasAudienceText: on air, the destination "camera" on, the screen not off: the clear is off too).
    /// </summary>
    internal static bool Shows(bool showRunning, bool showWindowShown, bool black, bool cameraText, Rectangle area) =>
        showRunning && showWindowShown && !black && cameraText && area.Width > 0 && area.Height > 0;

    /// <summary>
    /// The congregation area: the show window's (on the output monitor or a manual area), or, while the show window is
    /// 0x0 over a PowerPoint slide show (NoPowerpointPanelOverlay), the area it is sized to otherwise (Gf.LS_*).
    /// </summary>
    internal static Rectangle Area(Rectangle showWindow, Rectangle output) =>
        showWindow.Width > 0 && showWindow.Height > 0 ? showWindow : output;
}

/// <summary>
/// The camera caption on the congregation screen: a borderless, per-pixel transparent window (an HwndSource) over the show
/// window holding the caption library's CameraCaptionView, the one the WPF app's output window shows, so the look is the
/// same. Owned by the show window, so Windows keeps it above it wherever the app puts the show window in the z-order (above
/// PowerPoint's slide show too). Never active: no activation, no keyboard, the mouse goes through it, not in the taskbar or
/// Alt+Tab. Shown and hidden with SetWindowPos, never ShowWindow: showing an owned window with ShowWindow (WPF's Show too)
/// lifts its owner above a window the app put over it (design 2i.4); SWP_NOOWNERZORDER leaves the owner where it is.
/// </summary>
internal sealed class CameraCaptionWindow
{
    private const int Popup = unchecked((int)0x80000000), ExNoActivate = 0x08000000, ExTransparent = 0x20, ExToolWindow = 0x80, ExTopmost = 0x08;
    private const uint NoSize = 0x1, NoMove = 0x2, NoZOrder = 0x4, NoActivate = 0x10, ShowWindow = 0x40, HideWindow = 0x80, NoOwnerZOrder = 0x200;
    private readonly CaptionSession _session;
    private readonly HwndSource _source;
    private readonly Action<Exception> _failed;
    private int _framesToUncloak;

    /// <param name="failed">Told of a cloak or uncloak that failed (the window is then hidden; the next reveal tries again).</param>
    internal CameraCaptionWindow(CaptionSession session, IntPtr owner, Action<Exception> failed)
    {
        _session = session;
        _failed = failed;
        OwnerHandle = owner;
        Root = new Grid { IsHitTestVisible = false, Children = { View } };
        Root.SizeChanged += (_, e) => View.Fit(e.NewSize); // (as the WPF app's output window: the area in WPF units)
        _source = new HwndSource(new HwndSourceParameters("Camera caption")
        {
            ParentWindow = owner, // (a popup's parent is its owner)
            WindowStyle = Popup,
            ExtendedWindowStyle = ExNoActivate | ExTransparent | ExToolWindow | ExTopmost,
            UsesPerPixelOpacity = true,
            Width = 1,
            Height = 1,
        });
        _source.CompositionTarget.BackgroundColor = Colors.Transparent;
        _source.RootVisual = Root;
        // (also when its show window goes: Windows destroys the windows it owns)
        _source.Disposed += (_, _) =>
        {
            CompositionTarget.Rendering -= Uncloak;
            Closed?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Its window is gone (closed, or with its show window).</summary>
    internal event EventHandler? Closed;

    internal Grid Root { get; }

    internal CameraCaptionView View { get; } = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
    };

    /// <summary>The show window's handle it was made for.</summary>
    internal IntPtr OwnerHandle { get; }

    internal IntPtr Handle => _source.IsDisposed ? IntPtr.Zero : _source.Handle;

    /// <summary>
    /// Shown on the area (device pixels), directly above the show window, not activated; its caption bound to the session
    /// while shown. A layered window keeps the last image it pushed (design 2i.2): it is shown cloaked and uncloaked once
    /// WPF has rendered frames with the caption it has now, so the caption it had before it was hidden never shows.
    /// </summary>
    internal void Reveal(Rectangle area)
    {
        View.DataContext = _session;
        View.Visibility = Visibility.Visible;
        IntPtr handle = Handle;
        if (PInvoke.IsWindowVisible((HWND)handle))
        {
            if (!DesktopWindows.GetWindowRect(handle, out var at) || at != area)
                DesktopWindows.SetWindowPos(handle, 0, area.X, area.Y, area.Width, area.Height, NoZOrder | NoActivate | NoOwnerZOrder);
            return;
        }
        if (Cloak(handle, true) is { } error) // (never shown without the cloak: it would show the image it held)
        {
            Conceal();
            _failed(error);
            return;
        }
        _framesToUncloak = 3; // (the frame that renders it, then two: it has been presented)
        CompositionTarget.Rendering -= Uncloak;
        CompositionTarget.Rendering += Uncloak;
        // Directly above the show window: below the window that is above it (or the top of the topmost windows).
        nint above = PInvoke.GetWindow((HWND)OwnerHandle, GET_WINDOW_CMD.GW_HWNDPREV);
        DesktopWindows.SetWindowPos(handle, above == 0 ? -1 : above, area.X, area.Y, area.Width, area.Height,
            ShowWindow | NoActivate | NoOwnerZOrder | (above == handle ? NoZOrder : 0));
    }

    /// <summary>Hidden at once, not destroyed; its caption emptied and unbound (a hidden caption does no layout work on a page turn).</summary>
    internal void Conceal()
    {
        CompositionTarget.Rendering -= Uncloak;
        IntPtr handle = Handle;
        if (PInvoke.IsWindowVisible((HWND)handle))
            DesktopWindows.SetWindowPos(handle, 0, 0, 0, 0, 0, HideWindow | NoMove | NoSize | NoZOrder | NoActivate | NoOwnerZOrder);
        View.Visibility = Visibility.Collapsed;
        View.DataContext = null;
    }

    internal void Close() => _source.Dispose();

    // Never throws (a Rendering handler): an uncloak that failed hides the window, else it would stay shown but cloaked and a reveal of a shown window would not uncloak it.
    private void Uncloak(object? sender, EventArgs e)
    {
        if (--_framesToUncloak > 0) return;
        CompositionTarget.Rendering -= Uncloak;
        try
        {
            if (Handle == IntPtr.Zero || Cloak(Handle, false) is not { } error) return;
            Conceal();
            _failed(error);
        }
        catch (Exception error) { try { _failed(error); } catch { } }
    }

    // Null when done, else why not.
    private static unsafe Exception? Cloak(IntPtr handle, bool on)
    {
        int value = on ? 1 : 0;
        var result = PInvoke.DwmSetWindowAttribute((HWND)handle, Windows.Win32.Graphics.Dwm.DWMWINDOWATTRIBUTE.DWMWA_CLOAK, &value, sizeof(int));
        return result.Succeeded ? null : new InvalidOperationException($"DWM {(on ? "cloak" : "uncloak")} of the camera caption failed: 0x{result.Value:X8}");
    }
}