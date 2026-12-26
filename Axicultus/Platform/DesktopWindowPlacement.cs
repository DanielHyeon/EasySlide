using static Axicultus.Interop.DesktopWindows;
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Axicultus.Wpf.Shell;

namespace Axicultus.Wpf.Platform;

internal static class DesktopWindowPlacement
{
    // Physical desktop pixels stay in one coordinate space even across a DPI boundary.
    internal static void Apply(Window window, OutputWindowPlacement placement)
        => Apply(new WindowInteropHelper(window).EnsureHandle(), placement);

    // (Axicultus.Interop.DesktopPixels; the caption settings window is placed the same way)
    internal static void Apply(nint handle, OutputWindowPlacement placement)
        => Axicultus.Interop.DesktopPixels.Place(handle, placement.Left, placement.Top, placement.Width, placement.Height);

    internal static bool IsSeparateAudienceMonitor(OutputWindowPlacement placement)
    {
        if (placement.AsSingleMonitor || Application.Current is not { } app || !app.Dispatcher.CheckAccess() || app.MainWindow is not { } shell)
            return false;
        var operatorHandle = new WindowInteropHelper(shell).Handle;
        if (operatorHandle == 0) return false;
        var center = new System.Drawing.Point((int)(placement.Left + placement.Width / 2), (int)(placement.Top + placement.Height / 2));
        return System.Windows.Forms.Screen.FromPoint(center).DeviceName != System.Windows.Forms.Screen.FromHandle(operatorHandle).DeviceName;
    }

    internal static void RevealSlideShow(nint handle, OutputWindowPlacement placement, bool playerHadFocus)
    {
        // The operator may have closed or moved the Office window while the video was playing.
        if (!GetWindowRect(handle, out var rect) || rect.Left != (int)placement.Left || rect.Top != (int)placement.Top ||
            rect.Right - rect.Left != (int)placement.Width || rect.Bottom - rect.Top != (int)placement.Height) return;
        // On its own monitor the show stayed over the output window (a133): it is seen when the player's window goes.
        if (!playerHadFocus || IsSeparateAudienceMonitor(placement)) return;
        if (!WindowHasClass(handle, "screenClass", StringComparison.OrdinalIgnoreCase)) return;
        SetTopmost(handle, false);
        SetForegroundWindow(handle);
    }

    internal static bool IsOver(nint window, nint other)
    {
        nint first = 0;
        EnumWindows((handle, _) =>
        {
            if (handle != window && handle != other) return true;
            first = handle;
            return false;
        }, 0);
        return first == window;
    }

    internal static bool OnSameMonitor(nint window, nint other)
        => System.Windows.Forms.Screen.FromHandle(window).DeviceName == System.Windows.Forms.Screen.FromHandle(other).DeviceName;

    // a133: takes the topmost state off a window and puts it directly under another one that is not topmost (any more),
    // so that on the same monitor it does not cover that one. Without such a window it stays over the ones that are not topmost.
    internal static void PutUnder(nint window, nint other)
    {
        const uint noMoveSizeOrActivation = 0x0001 | 0x0002 | 0x0010;
        if (other == 0 || OfficeLib.PowerPoint.IsTopMostWindow(other) || !SetWindowPos(window, other, 0, 0, 0, 0, noMoveSizeOrActivation)
            || OfficeLib.PowerPoint.IsTopMostWindow(window)) SetTopmost(window, false);
    }

    // a133: puts a window of this app directly over another one, under whatever is over that already (the media
    // player's window), without activating it. Nothing is sent to the other window: its program may not answer.
    internal static void PutOver(nint own, nint other)
    {
        nint above = 0;
        bool over = false;
        EnumWindows((handle, _) =>
        {
            if (handle == other || (over = handle == own)) return false;
            above = handle;
            return true;
        }, 0);
        const uint noMoveSizeOrActivation = 0x0001 | 0x0002 | 0x0010;
        if (!over && (above == 0 || !SetWindowPos(own, above, 0, 0, 0, 0, noMoveSizeOrActivation))) SetTopmost(own, true);
    }

    internal static void SetTopmost(nint handle, bool topmost)
    {
        const uint noMoveSizeOrActivation = 0x0001 | 0x0002 | 0x0010;
        if (!SetWindowPos(handle, new IntPtr(topmost ? -1 : -2), 0, 0, 0, 0, noMoveSizeOrActivation))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

}
