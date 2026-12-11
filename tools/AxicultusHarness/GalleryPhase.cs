// The gallery phase (a061): every window of the app it can open, one PNG each (and one per tab), for a person to compare
// before and after a layout change. Pictures go to logs\<Name>-gallery\ with a manifest.txt (file, window, size, note);
// windows it cannot open are listed there and in the log with the reason. Resizable windows are set to one fixed size so
// two runs compare like with like; the others keep their own size. Each window is shown modeless (held open against the
// watchdog) and closed again; nothing is pressed, typed or saved. The output and preview windows are not opened.
using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Axicultus.Wpf;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect32 rect);
    [StructLayout(LayoutKind.Sequential)] private struct Rect32 { public int Left, Top, Right, Bottom; }

    private static string _galleryDir = "";
    private static readonly StringBuilder GalleryManifest = new();

    private static async Task Gallery()
    {
        Ctx("gallery");
        _galleryDir = Path.Combine(_logDirectory, Path.GetFileNameWithoutExtension(((FileStream)_log.BaseStream).Name) + "-gallery");
        if (Directory.Exists(_galleryDir))
            foreach (string old in Directory.GetFiles(_galleryDir)) File.Delete(old);
        Directory.CreateDirectory(_galleryDir);
        GalleryManifest.Clear();
        Log("GALLERY", $"pictures in {_galleryDir}; DPI {VisualTreeHelper.GetDpi(_main).PixelsPerInchX}");

        // The main window at one size on the primary screen, then with the caption tab shown.
        Ctx("gallery MainWindow");
        var work = SystemParameters.WorkArea;
        _main.WindowState = WindowState.Normal;
        _main.Left = work.Left + 20;
        _main.Top = work.Top + 20;
        _main.Width = 1600;
        _main.Height = 1000;
        await Idle(2500);
        await GalleryWindow(_main, "MainWindow", "main window, fixed size");
        await A079Windows();
        _main.ShowCaptionTab(true);
        await Idle(1500);
        GalleryShot(_main, "MainWindow-captiontab", "main window, caption tab shown");
        if (_main.CaptionTab is { } console)
        {
            console.GetType().GetMethod("OpenSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(console, [console, new RoutedEventArgs()]);
            Keep.Add(console.Settings);
            await Idle(1200);
            GalleryShot(console.Settings, "CaptionSettingsWindow", "caption settings (shared with Axicultuss)");
            console.Settings.Hide();
            Keep.Remove(console.Settings);
        }
        _main.ShowCaptionTab(false);
        await Idle(800);
        if (_main.Atem is { } atem)
        {
            atem.OpenSettings();
            await Idle(1000);
            if (atem.SettingsWindow is { } settings)
            {
                Keep.Add(settings);
                GalleryShot(settings, "AtemSettingsWindow", "ATEM settings (shared with Axicultuss)");
                Keep.Remove(settings);
                settings.Close(); // (closing without OK saves nothing)
                await Idle(500);
            }
            else GalleryNotOpened("AtemSettingsWindow", "it did not open");
        }
        else GalleryNotOpened("AtemSettingsWindow", "the main window has no ATEM camera row");

        // (the item display options are those of the selected worship list item)
        if (_vm.SelectedItem == null && _vm.Queue.FirstOrDefault() is { } first) _vm.SelectedItem = first;
        await Idle(800);
        var types = typeof(App).Assembly.GetTypes().Concat(typeof(Axicultus.Wpf.Captions.CaptionSettingsWindow).Assembly.GetTypes())
            .Where(t => typeof(Window).IsAssignableFrom(t) && !t.IsAbstract)
            .Where(t => t.Name is not ("MainWindow" or "CaptionSettingsWindow"))
            .OrderBy(t => t.Name).ToArray();
        foreach (var type in types)
        {
            Ctx("gallery " + type.Name);
            switch (type.Name)
            {
                case "OutputWindow": GalleryNotOpened(type.Name, "the output (congregation) window: an operator output screen, its sizes are the operator's"); continue;
                case "PreviewWindow": GalleryNotOpened(type.Name, "the stage preview window on an output monitor: an operator output screen"); continue;
                case "DemoWindow" or "ControlsGalleryWindow" or "IconGalleryWindow" or "LiveBarDemoWindow" or "PocAHookTest" or "PocBComStress":
                    GalleryNotOpened(type.Name, "developer demo or proof-of-concept window, not part of the app's menus"); continue;
            }
            Window? window = null;
            string how;
            if (MainOpeners.TryGetValue(type.Name, out var opener))
            {
                // As the app opens it (a menu handler of the main window, often a modal dialog): started from the
                // dispatcher queue so a modal loop does not stop this phase, then found among the app's windows.
                how = "opened by MainWindow." + opener.Method;
                var known = _app.Windows.Cast<Window>().ToHashSet();
                _app.Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        var method = typeof(MainWindow).GetMethod(opener.Method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
                        object? result = method.Invoke(_main, method.GetParameters().Length == 1 ? [opener.Arg] : [_main, new RoutedEventArgs()]);
                    }
                    catch (Exception ex) { Log("GALLERY-FAIL", $"{type.Name}: {opener.Method}: {ex}"); }
                });
                for (int wait = 0; wait < 50 && window == null; wait++)
                {
                    await Task.Delay(100);
                    window = _app.Windows.Cast<Window>().FirstOrDefault(w => w.GetType() == type && !known.Contains(w) && w.IsVisible);
                }
                if (window == null)
                {
                    GalleryNotOpened(type.Name, $"MainWindow.{opener.Method} did not show it within 5 s");
                    // a late window of the handler still queued would block the next shots: close it when it comes
                    for (int wait = 0; wait < 50; wait++)
                    {
                        await Task.Delay(100);
                        if (_app.Windows.Cast<Window>().FirstOrDefault(w => w.GetType() == type && !known.Contains(w)) is { } late) { late.Close(); break; }
                    }
                    continue;
                }
                Keep.Add(window);
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = work.Left + 40;
                window.Top = work.Top + 40;
            }
            else
            {
                Window? fromDi = null;
                try { window = (fromDi = _sp.GetService(type) as Window) ?? MakeWithSampleValues(type) as Window; }
                catch (Exception ex) { GalleryNotOpened(type.Name, $"could not be made: {(ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message}"); continue; }
                if (window is null)
                {
                    GalleryNotOpened(type.Name, "not registered in DI and no constructor it could call with sample values (" +
                        string.Join("; ", type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(c => string.Join(", ", c.GetParameters().Select(p => p.ParameterType.Name)))) + ")");
                    continue;
                }
                how = fromDi != null ? "from DI" : "made with sample values"; // (asking DI again would make a second window)
                Keep.Add(window);
            }
            try
            {
                if (!window.IsVisible)
                {
                    window.Owner = _main;
                    window.WindowStartupLocation = WindowStartupLocation.Manual;
                    window.Left = work.Left + 40;
                    window.Top = work.Top + 40;
                    window.Show();
                }
                await Idle(900);
                if (window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip && window.SizeToContent == SizeToContent.Manual && window.WindowState == WindowState.Normal)
                {
                    window.Width = Math.Max(window.MinWidth, 1200);
                    window.Height = Math.Max(window.MinHeight, 820);
                    await Idle(500);
                }
                await GalleryWindow(window, type.Name, how);
            }
            catch (Exception ex) { GalleryNotOpened(type.Name, $"could not be shown: {ex.GetType().Name}: {ex.Message}"); }
            finally
            {
                Keep.Remove(window);
                try { window.Close(); } catch (Exception ex) { Log("WINDOW-CLOSE-FAIL", $"{type.Name}: {ex}"); }
                await Idle(400);
            }
        }
        File.WriteAllText(Path.Combine(_galleryDir, "manifest.txt"), GalleryManifest.ToString(), new UTF8Encoding(false));
        Log("GALLERY", $"{Directory.GetFiles(_galleryDir, "*.png").Length} picture(s), manifest {Path.Combine(_galleryDir, "manifest.txt")}");
    }

    // Windows the main window makes with its own data: the handler that opens each (and its one argument, if any).
    private static readonly Dictionary<string, (string Method, object? Arg)> MainOpeners = new()
    {
        ["OutputFormatWindow"] = ("OpenOutputFormat_Click", null),
        ["ItemDisplayOptionsWindow"] = ("EditItemDisplay_Click", null),
        ["MediaAssignmentWindow"] = ("SelectDefaultMedia_Click", null),
        ["DefaultBackgroundWindow"] = ("PickDefaultBackgroundColor_Click", null),
        ["NoticeScreenWindow"] = ("OpenInfoScreenEditorAsync", ""),
        ["PraiseBookIndexWindow"] = ("OpenPraiseBookIndex_Click", null),
        ["WorshipSessionNotesWindow"] = ("OpenSessionNotes_Click", null),
        ["OutputAlertsWindow"] = ("Main_Alerts_Click", null),
        ["ManageWorshipListsWindow"] = ("OpenManageWorshipLists_Click", null),
        ["ImageLibraryWindow"] = ("OpenImageLibrary_Click", null),
        ["MediaLibraryWindow"] = ("OpenMediaLibrary_Click", null),
        ["PowerPointLibraryWindow"] = ("OpenPowerPointLibrary_Click", null),
        ["BibleVersionManagerWindow"] = ("OpenBibleVersionManager_Click", null),
    };

    // A window (or its view model) made with its first constructor whose parameters all get a sample value: a service, the
    // main view model, a word, an empty list, false or 0, another view model made the same way, or null.
    private static object? MakeWithSampleValues(Type type, int depth = 0)
    {
        foreach (var constructor in type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).OrderBy(c => c.GetParameters().Length))
        {
            var parameters = constructor.GetParameters();
            var values = new object?[parameters.Length];
            bool ok = true;
            for (int i = 0; i < parameters.Length && ok; i++)
            {
                Type p = parameters[i].ParameterType;
                values[i] = p == typeof(MainViewModel) ? _vm
                    : _sp.GetService(p) is { } service ? service
                    : p == typeof(string) ? "예배"
                    : p.IsArray ? Array.CreateInstance(p.GetElementType()!, 0)
                    : p.IsGenericType && p.GetGenericArguments().Length == 1 && p.IsAssignableFrom(p.GetGenericArguments()[0].MakeArrayType())
                        ? Array.CreateInstance(p.GetGenericArguments()[0], 0)
                    : p.Name.EndsWith("ViewModel", StringComparison.Ordinal) && depth < 2 ? MakeWithSampleValues(p, depth + 1)
                    : parameters[i].HasDefaultValue ? parameters[i].DefaultValue
                    : p.IsValueType ? Activator.CreateInstance(p) : null;
                ok = values[i] != null || !p.IsValueType;
            }
            if (ok) return constructor.Invoke(values);
        }
        return null;
    }

    private static void GalleryNotOpened(string name, string reason)
    {
        Log("GALLERY", $"SKIP {name}: {reason}");
        GalleryManifest.AppendLine($"-\t{name}\t\t{reason}");
    }

    // A window and each tab of its tab controls (those not inside another tab control).
    private static async Task GalleryWindow(Window window, string name, string note)
    {
        GalleryShot(window, name, note);
        foreach (var tabs in TopTabControls(window).Where(t => t.IsVisible).ToArray())
        {
            int selected = tabs.SelectedIndex;
            for (int i = 0; i < tabs.Items.Count; i++)
            {
                if (i == selected || tabs.ItemContainerGenerator.ContainerFromIndex(i) is TabItem { Visibility: not Visibility.Visible }) continue;
                tabs.SelectedIndex = i;
                await Idle(500);
                string page = tabs.ItemContainerGenerator.ContainerFromIndex(i) is TabItem { Name: { Length: > 0 } tabName } ? tabName : "tab" + i;
                GalleryShot(window, $"{name}-{page}", $"{note} tab {i}".Trim());
            }
            tabs.SelectedIndex = selected;
            await Idle(300);
        }
    }

    private static IEnumerable<TabControl> TopTabControls(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TabControl tabs) yield return tabs;
            else foreach (var inner in TopTabControls(child)) yield return inner;
        }
    }

    // The window as the screen shows it (PrintWindow with the full content, title bar included).
    private static void GalleryShot(Window window, string name, string note)
    {
        try
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            GetWindowRect(handle, out var r);
            using var bitmap = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                IntPtr dc = graphics.GetHdc();
                try { PrintWindow(handle, dc, 2); } // PW_RENDERFULLCONTENT
                finally { graphics.ReleaseHdc(dc); }
            }
            string file = name + ".png";
            bitmap.Save(Path.Combine(_galleryDir, file), ImageFormat.Png);
            GalleryManifest.AppendLine($"{file}\t{name}\t{bitmap.Width}x{bitmap.Height}\t{note}");
            Log("GALLERY", $"SHOT {name} {bitmap.Width}x{bitmap.Height}");
        }
        catch (Exception ex) { Log("GALLERY-FAIL", $"{name}: {ex}"); }
    }
}
