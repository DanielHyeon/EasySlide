using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Harness;

/// <summary>How a drag with the real pointer went: to its end (the product is then judged), or not: a window that is not the
/// app's lies over it, the pointer was moved from outside (the PC is in use), or the press never came to the edge.</summary>
internal enum DragEnd { Ran, Covered, Moved, NotTaken }

/// <summary>What a harness drag needs around it, for both harnesses (a121): the app's own window under the start and the end, a
/// clean start for each step, and a NOTE (no PASS, no FAIL) for a step the PC's user kept from running.</summary>
internal static class RealDrag
{
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point at);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point at);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    internal static int NotRun { get; private set; }

    /// <summary>The first window over one of the points that is not the app's: its title and class. Null: none.</summary>
    internal static string? Over(nint app, params Point[] points)
    {
        foreach (var point in points)
        {
            nint root = GetAncestor(WindowFromPoint(point), 2); // GA_ROOT
            if (root == app) continue;
            if (root == 0) return $"no window at {point}";
            var (title, name) = (new StringBuilder(200), new StringBuilder(200));
            GetWindowText(root, title, title.Capacity);
            GetClassName(root, name, name.Capacity);
            return $"'{title}' {name}";
        }
        return null;
    }

    /// <summary>As Over, after the app's window was put on top once (without the keyboard, which stays where the user has it).</summary>
    internal static async Task<string?> StillOver(nint app, params Point[] points)
    {
        if (Over(app, points) == null) return null;
        SetWindowPos(app, -1 /* HWND_TOPMOST */, 0, 0, 0, 0, 0x13 /* no size, no move, not activated */);
        await Task.Delay(300);
        return Over(app, points);
    }

    /// <summary>Null: the pointer is where the harness put it (sideways as close as the steps' widths are checked). Else where it is.</summary>
    internal static string? MovedFrom(Point put) =>
        GetCursorPos(out var at) && Math.Abs(at.X - put.X) <= 1 && Math.Abs(at.Y - put.Y) <= 2 ? null : $"the pointer is at {at}, the harness put it at {put}";

    /// <summary>One step: set to its start, dragged; once more when the pointer was moved from outside or the
    /// edge did not take the press (it did not twice: that is the product's, and the step counts). True: it ran. Else it is
    /// noted, counted and left as if it had run, so that the next step starts clean.</summary>
    internal static async Task<bool> Step(string what, Func<Task> start, Func<Task<(DragEnd End, string Why)>> drag, Func<Task> asIfRun, Action<string> log)
    {
        for (int turn = 0; ; turn++)
        {
            await start();
            var (end, why) = await drag();
            if (end == DragEnd.Ran || (end == DragEnd.NotTaken && turn > 0)) return true;
            if (end != DragEnd.Covered && turn == 0)
            {
                log($"NOTE {what}: {(end == DragEnd.Moved ? "moved from outside" : "not dragged")} ({why}); once more");
                await Task.Delay(1500);
                continue;
            }
            NotRun++;
            log($"NOTE step not run: {what}: {(end == DragEnd.Covered ? why + " lies over the edge" : "moved from outside again: " + why)}");
            await asIfRun();
            return false;
        }
    }

    internal static void Summary(Action<string> log) => log($"{(NotRun > 0 ? "NOTE " : "")}{NotRun} drag step(s) did not run");
}
