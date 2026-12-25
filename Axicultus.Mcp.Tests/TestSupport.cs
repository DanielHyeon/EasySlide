using System.Reflection;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>A folder of its own under the temp folder, deleted afterwards.</summary>
public sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "axicultus-mcp-tests", Guid.NewGuid().ToString("N"));

    public TempFolder() => Directory.CreateDirectory(Path);

    public string File(string relative, string? text = null)
    {
        string path = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        if (text is not null) System.IO.File.WriteAllText(path, text);
        return path;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

/// <summary>A test on this PC's real files (read only), named by the fields of <see cref="Real"/>; skipped where they are not.
///
/// Categories, to leave tests out: "RealChurchFiles" opens a file of the church (<see cref="Real"/>; every such test has it, with this attribute or
/// another one; no attribute, test data or static field opens such a file, because they run before the filter), "Slow" works on decks of real size (<see cref="LargeDeckSlowTests"/>).
/// dotnet test --filter "Category!=RealChurchFiles&amp;Category!=Slow"
/// The tests that drive PowerPoint are told by their classes (…PowerPoint…Tests); they work on a kept copy of a sermon deck
/// (<see cref="PowerPointTests.RealSermon"/>), which is no file of the church's folder.</summary>
public sealed class RealFilesFactAttribute : FactAttribute
{
    public RealFilesFactAttribute(params string[] realFields)
    {
        var paths = realFields.Select(Real.Get).ToList();
        if (!paths.All(p => System.IO.File.Exists(p) || Directory.Exists(p))) Skip = "The real files are not on this PC: " + string.Join(", ", paths);
    }
}

/// <summary>Tests that set a process-wide environment variable; they run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessEnvironmentCollection
{
    public const string Name = "process environment";
}

public static class Real
{
    public static readonly string Root = @"C:\Axicultuss";
    public static readonly string RootBibles = System.IO.Path.Combine(Root, @"Admin\Database\EsBiblesList.db");
    public static readonly string SundayList = System.IO.Path.Combine(Root, @"Admin\WorshipLists\Json\01.주일예배.json");
    public static readonly string Lists = System.IO.Path.Combine(Root, @"Admin\WorshipLists\Json");
    public static readonly string JulyBulletin = @"D:\예배자료\찬송가\복음성가-wide\7월 14일 주보.hwp";
    public static readonly string OldSermon = @"D:\예배자료\이미지\썸네일\설교 자막.hwp";
    public static readonly string SundayDecks = @"D:\예배자료\주일예배";

    /// <summary>The sample bulletin and sermon file the operator sent: AXICULTUS_MCP_SAMPLES, else the user's Downloads.</summary>
    public static readonly string Samples = Environment.GetEnvironmentVariable("AXICULTUS_MCP_SAMPLES") is { Length: > 0 } samples
        ? samples
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    public static readonly string DecemberBulletin = System.IO.Path.Combine(Samples, "12월 13일 주보.hwp");
    public static readonly string Sermon = System.IO.Path.Combine(Samples, "예배말씀찬송.hwp");

    public static string Get(string field) =>
        (string)(typeof(Real).GetField(field, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ?? throw new ArgumentException($"No Real.{field}."));
}
