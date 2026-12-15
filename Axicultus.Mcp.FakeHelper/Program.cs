// A stand-in PowerPoint helper for the tests. What it does is the last part of its file name (the tests copy the exe as
// Axicultus.Mcp.FakeHelper.<what>.exe):
//   exit              ends at once, without reading its request;
//   sleep             does not read its request and sleeps a minute;
//   powerpoint-exit   starts PowerPoint (on its desktop), then ends without a line, keeping PowerPoint's reference;
//   powerpoint-fail   starts PowerPoint, writes {"failed":…} without the PowerPoint line first, then ends;
//   answer-and-leave-a-writer  reads its request, starts the stderr-writer copy (which inherits its output pipes), answers
//                     {"done":{}} and ends 300 ms later, so the server ends the call while the pipes still carry lines;
//   stderr-writer     writes a line to standard error every 5 ms for 8 s.
// It does nothing on the normal desktop: it runs only where the server put it.
using System.Runtime.InteropServices;
using System.Text;

var name = new byte[512];
string desktop = GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, name, name.Length, out int length)
    ? Encoding.Unicode.GetString(name, 0, Math.Max(0, length - 2)) : "";
if (!desktop.StartsWith("Axicultus.Mcp-", StringComparison.Ordinal)) return 2;
string what = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "").Split('.').Last();
switch (what)
{
    case "exit":
        return 0;
    case "sleep":
        Thread.Sleep(TimeSpan.FromMinutes(1));
        return 0;
    case "powerpoint-exit":
    case "powerpoint-fail":
        object app = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application")!)!;
        if (what == "powerpoint-fail") Console.Out.WriteLine("""{"failed":"the stand-in failed after starting PowerPoint"}""");
        Console.Out.Flush();
        GC.KeepAlive(app);
        Environment.Exit(0); // the reference is not released: PowerPoint stays, as when a helper is killed
        return 0;
    case "answer-and-leave-a-writer":
        Console.In.ReadLine();
        string writer = Path.Combine(AppContext.BaseDirectory, "Axicultus.Mcp.FakeHelper.stderr-writer.exe");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(writer) { UseShellExecute = false })!.Dispose();
        Console.Out.WriteLine("""{"done":{}}""");
        Console.Out.Flush();
        Thread.Sleep(300);
        return 0;
    case "stderr-writer":
        for (var written = System.Diagnostics.Stopwatch.StartNew(); written.Elapsed < TimeSpan.FromSeconds(8); Thread.Sleep(5))
            Console.Error.WriteLine($"stand-in line at {written.ElapsedMilliseconds} ms");
        return 0;
    default:
        Console.Error.WriteLine($"unknown stand-in '{what}'");
        return 3;
}

[DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint thread);
[DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
[DllImport("user32.dll", SetLastError = true)] static extern bool GetUserObjectInformationW(IntPtr handle, int index, byte[] information, int length, out int needed);
