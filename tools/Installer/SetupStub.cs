// The Setup exe's own part (a109), in place of IExpress: its cabinet stopped near 250 MB (it put a 906 MB package.zip
// over a second volume it never packed, measured 2026-12-22). New-SetupExe.ps1 compiles this with the .NET Framework's
// csc, which every Windows 10 and 11 has, so it runs before .NET 11 is there, and appends the files to it:
// for each, its name (Int32 byte count + UTF-8), its length (Int64) and its bytes; then the offset where the first file
// starts (Int64) and the mark "AXSETUP1". It writes them into a new folder under %TEMP%, runs Setup.cmd there, waits,
// removes the folder and returns Setup.cmd's exit code.
using System;
using System.Diagnostics;
using System.IO;
using System.Text;

static class SetupStub
{
    const string Mark = "AXSETUP1";

    static int Main()
    {
        string dir = Path.Combine(Path.GetTempPath(), "AxicultusSetup-" + Guid.NewGuid().ToString("N").Substring(0, 12));
        try
        {
            Console.WriteLine("Axicultus 설치 파일을 푸는 중입니다 (1~3분 걸릴 수 있습니다) ...");
            Unpack(Process.GetCurrentProcess().MainModule.FileName, dir);
            // (by its full path: with NoDefaultCurrentDirectoryInExePath set, cmd does not look in the working folder)
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c \"\"" + Path.Combine(dir, "Setup.cmd") + "\"\"") { UseShellExecute = false, WorkingDirectory = dir };
            using (var p = Process.Start(start))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine();
            Console.WriteLine("[실패] " + e.Message);
            Console.WriteLine("아무것도 설치하지 않았습니다.");
            if (Environment.GetEnvironmentVariable("AXICULTUS_SETUP_NOPAUSE") != "1")
            {
                Console.WriteLine("아무 키나 누르면 창이 닫힙니다.");
                try { Console.ReadKey(true); } catch (InvalidOperationException) { }
            }
            return 1;
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static void Unpack(string self, string dir)
    {
        const string cut = "설치 파일이 손상되었습니다 (끝까지 받지 못했을 수 있습니다). 설치 파일을 다시 받아 주세요.";
        using (var s = new FileStream(self, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var r = new BinaryReader(s);
            if (s.Length < 16) throw new InvalidDataException(cut);
            s.Seek(-16, SeekOrigin.End);
            long first = r.ReadInt64();
            if (Encoding.ASCII.GetString(r.ReadBytes(8)) != Mark) throw new InvalidDataException(cut);
            long end = s.Length - 16;
            if (first <= 0 || first >= end) throw new InvalidDataException(cut);
            s.Position = first;
            Directory.CreateDirectory(dir);
            var buffer = new byte[1 << 20];
            while (s.Position < end)
            {
                int count = r.ReadInt32();
                if (count <= 0 || count > 260 || s.Position + count > end) throw new InvalidDataException(cut);
                string name = Encoding.UTF8.GetString(r.ReadBytes(count));
                // (a plain file name only: nothing may land outside the folder)
                if (name != Path.GetFileName(name) || name.StartsWith(".")) throw new InvalidDataException(cut);
                long left = r.ReadInt64();
                if (left < 0 || s.Position + left > end) throw new InvalidDataException(cut);
                using (var o = new FileStream(Path.Combine(dir, name), FileMode.CreateNew, FileAccess.Write))
                {
                    while (left > 0)
                    {
                        int n = s.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                        if (n <= 0) throw new InvalidDataException(cut);
                        o.Write(buffer, 0, n);
                        left -= n;
                    }
                }
            }
        }
    }
}
