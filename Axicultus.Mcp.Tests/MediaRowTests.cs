using System.Text.Encodings.Web;
using System.Text.Json;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>A media row of service_list_save (a122). The rows are given as the agent sends them (JSON). MediaRows.json is
/// the list the server must save; Axicultus.Tests (MainViewModelTests.MediaRowOfTheServer) and Axicultuss.Tests
/// (WorshipListDropTests) hold the same file against the writer and the reader of each app.</summary>
public sealed class MediaRowTests : IDisposable
{
    private const string Name = "01.주일예배";
    private readonly WriteRoot _root = new();
    private readonly string _clip, _sound, _heading, _list;

    public MediaRowTests()
    {
        _clip = _root.Folder.File(@"영상\새해 영상.mp4", "x");
        _sound = _root.Folder.File(@"영상\종소리.mp3", "x");
        _heading = _root.Folder.File(@"송구영신\■찬송.txt", "『찬송』");
        _list = List(@"52=70>53=20>54=4>56=\\.\DISPLAY3>");
        _root.Recipe();
    }

    public void Dispose() => _root.Dispose();

    // The header of the list: 52 volume, 53 balance, 54 flags (1 mute, 2 repeat, 4 widescreen), 56 monitor.
    private string List(string header)
    {
        string path = _root.Folder.File(@"Admin\WorshipLists\Json\" + Name + ".json");
        File.Delete(path);
        new ServiceListDocument(2, "7bc46510be87", header, "", [new("T1", _heading, "", "")]).SaveNew(path);
        return path;
    }

    private ListSaveResult Save(string rows, WriteTools? tools = null) => (tools ?? _root.Tools).ServiceListSave(Name, _root.Reader.ServiceListGet(Name).Stamp,
        JsonSerializer.Deserialize<ListRowInput[]>(rows, ReadTools.Json)!);

    private static string Media(string path, string options = "") => $$"""{ "kind": "media", "path": {{JsonSerializer.Serialize(path)}}{{options}} }""";

    private ServiceListEntry Row(int index) => ServiceListDocument.ReadJson(File.ReadAllText(_list)).Items[index];

    private string Refused(string rows)
    {
        string sha = Bytes.Sha(_list);
        string message = Assert.Throws<McpException>(() => Save(rows)).Message;
        Assert.Equal(sha, Bytes.Sha(_list));
        Assert.False(Directory.Exists(_root.Mcp + @"\backup"));
        return message;
    }

    [Fact]
    public void TheSavedListIsTheOneTheAppsAreTestedWith()
    {
        Save($$"""[{ "keep": 0 }, {{Media(_clip)}}, {{Media(_clip, ", \"volume\": 60, \"repeat\": true")}}, {{Media(_sound, ", \"mute\": true")}}]""");
        string folder = JsonSerializer.Serialize(_root.Path, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Trim('"');
        string expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "MediaRows.json")).Replace("{folder}", folder);
        Assert.Equal(expected.ReplaceLineEndings("\n").TrimEnd('\n'), File.ReadAllText(_list).ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("", "", "")]
    [InlineData("", ", \"volume\": 0", "52=0>")]
    [InlineData("", ", \"volume\": 100, \"repeat\": true, \"mute\": true", "52=100>54=3>")]
    [InlineData("", ", \"repeat\": true", "54=2>")]
    [InlineData("", ", \"repeat\": false", "54=0>")]
    [InlineData("54=7>", ", \"mute\": false", "54=6>")] // the list's own repeat and widescreen stay
    [InlineData("54=7>", ", \"repeat\": false", "54=5>")]
    [InlineData("54=7>", ", \"volume\": 30", "52=30>54=7>")] // the list's flags go into the row: an Axicultus from before a123 takes none of the list's for a row with an option
    [InlineData("50=2>51=C:\\a.mp4>55=2>61=b.jpg>54=4>", ", \"volume\": 30", "52=30>54=4>")] // nothing else of the list
    public void TheGivenOptionsAreLaidOverTheListsMediaSettings(string header, string options, string format)
    {
        List(header);
        Save($"[{Media(_clip, options)}]");
        Assert.Equal(new ServiceListEntry("M1", _clip, "", format), Row(0));
    }

    // The same cases are played by the reader of each app (Axicultus.Tests, Axicultuss.Tests); app: the app that is served.
    [Fact]
    public void ARowWithOptionsCarriesWhatEachAppPlays()
    {
        using var cases = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "MediaRowCases.json")));
        foreach (var c in cases.RootElement.EnumerateArray())
            foreach (string app in c.TryGetProperty("app", out var one) ? [one.GetString()!] : new[] { DataRoot.WinForms, DataRoot.Wpf })
            {
                List(c.GetProperty("header").GetString()!);
                string options = c.GetProperty("options").GetRawText().Trim('{', '}', ' ');
                Save($"[{Media(_clip, options == "" ? "" : ", " + options)}]", new WriteTools(new DataRoot(_root.Path, app: app), _root.Jobs, _root.Refit));
                Assert.Equal((c.GetProperty("case").GetString(), app, c.GetProperty("format").GetString()), (c.GetProperty("case").GetString(), app, Row(0).FormatData));
            }
    }

    // What an old row plays with is in the answer: a new row in its place would not have it.
    [Fact]
    public void ServiceListGetGivesTheOptionsOfAMediaRow()
    {
        File.Delete(_list);
        new ServiceListDocument(2, "x", @"52=70>53=20>54=4>56=\\.\DISPLAY3>", "", [
            new("M1", _clip, "", "52=15>54=7>"), new("M1", _clip, "", ""), new("M1", _clip, "", @"52=15>53=-5>54=0>56=\\.\DISPLAY2>"),
            new("M1", _clip, "", @"53=20>54=4>56=\\.\DISPLAY3>"), new("T1", _heading, "", "52=15>54=3>")]).SaveNew(_list);
        var rows = JsonSerializer.SerializeToElement(_root.Reader.ServiceListGet(Name), ReadTools.Json).GetProperty("rows");
        string Options(int row) => string.Join(" ", new[] { "volume", "repeat", "mute", "otherMedia" }
            .Where(n => rows[row].TryGetProperty(n, out _)).Select(n => n + "=" + rows[row].GetProperty(n).GetRawText()));
        Assert.Equal("volume=15 repeat=true mute=true", Options(0));
        Assert.Equal("", Options(1));
        Assert.Equal("""volume=15 repeat=false mute=false otherMedia=["balance","monitor","widescreen"]""", Options(2));
        Assert.Equal("repeat=false mute=false", Options(3)); // as the list's: a new row has them too
        Assert.Equal("", Options(4));
    }

    [Fact]
    public void TheRowIsReadBackAsAMediaRowAndKeptAsItIs()
    {
        Save($$"""[{ "keep": 0 }, {{Media(_clip, ", \"volume\": 60")}}]""");
        var row = _root.Reader.ServiceListGet(Name).Rows[1];
        Assert.Equal(("media", _clip, true), (row.Kind, row.Path, row.Exists));
        string raw = Items()[1].GetRawText();
        Save("""[{ "keep": 1 }, { "keep": 0 }]""");
        Assert.Equal(raw, Items()[0].GetRawText());
    }

    private JsonElement Items() => JsonDocument.Parse(File.ReadAllBytes(_list)).RootElement.GetProperty("items");

    [Fact]
    public void AWrongFileIsRefusedAndTheListStays()
    {
        Assert.Contains("there is no file", Refused($"[{Media(_root.Path + @"\없는.mp4")}]"));
        foreach (string file in new[] { @"그림.jpg", @"그림.heic" })
        {
            string picture = Refused($"[{Media(_root.Folder.File(file, "x"))}]");
            Assert.Contains("one-slide PowerPoint file", picture);
            Assert.Contains(".mp4", picture);
        }
        string text = Refused($"[{Media(_heading)}]");
        Assert.Contains(".mp3", text);
        Assert.Contains(".mp4", text);
        Assert.Contains("server's own folder", Refused($"[{Media(_root.Folder.File(@"Admin\Mcp\downloads\0001\받은.mp4", "x"))}]"));
        Assert.Contains("server's own folder", Refused($"[{Media(_root.Folder.File(@"다른 작업 폴더\Admin\Mcp\backup\받은.mp4", "x"))}]"));
        Assert.Contains("is empty", Refused($"[{Media(_root.Folder.File(@"영상\끊긴 파일.mp4", ""))}]"));
        Assert.Contains("network", Refused("""[{ "kind": "media", "path": "\\\\server\\share\\a.mp4" }]"""));
        Assert.Contains("needs path", Refused("""[{ "kind": "media" }]"""));
    }

    [Fact]
    public void AFileReachedThroughALinkIntoAServersFolderIsRefused()
    {
        _root.Folder.File(@"Admin\Mcp\downloads\0001\받은.mp4", "x");
        Junction(Path.Combine(_root.Path, "링크"), Path.Combine(_root.Path, @"Admin\Mcp\downloads"));
        Assert.Contains("server's own folder", Refused($"[{Media(Path.Combine(_root.Path, @"링크\0001\받은.mp4"))}]"));
        // Also when the link's own target is reached through another link.
        Junction(Path.Combine(_root.Path, "링크 둘"), Path.Combine(_root.Path, "Admin"));
        Junction(Path.Combine(_root.Path, "링크 셋"), Path.Combine(_root.Path, @"링크 둘\Mcp"));
        Assert.Contains("server's own folder", Refused($"[{Media(Path.Combine(_root.Path, @"링크 셋\downloads\0001\받은.mp4"))}]"));
        // A link to another place is the operator's own way to keep files.
        Junction(Path.Combine(_root.Path, "바로가기"), Path.Combine(_root.Path, "영상"));
        string through = Path.Combine(_root.Path, @"바로가기\새해 영상.mp4");
        Save($"[{Media(through)}]");
        Assert.Equal(through, Row(0).Title);
    }

    private static void Junction(string link, string to)
    {
        var made = System.Diagnostics.Process.RunAndCaptureText(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, to]) { RedirectStandardOutput = true, RedirectStandardError = true });
        Assert.True(made.ExitStatus.ExitCode == 0, made.StandardError);
    }

    [Theory]
    [InlineData("forward")]
    [InlineData("dots")]
    [InlineData("trailing dot")]
    public void TheTitleIsTheFullPathHoweverThePathIsSpelled(string spelling)
    {
        string given = spelling switch { "forward" => _clip.Replace('\\', '/'), "dots" => Path.Combine(_root.Path, @"송구영신\..\영상\새해 영상.mp4"), _ => _clip + "." };
        Save($"[{Media(given)}]");
        Assert.Equal(_clip, Row(0).Title);
    }

    [Fact]
    public void ARefusalInTheLastRowLeavesTheList() =>
        Assert.Contains("0 to 100", Refused($"[{Media(_clip)}, {Media(_sound)}, {Media(_clip, ", \"volume\": 101")}]"));

    [Fact]
    public void AnOptionThatCannotBeWrittenIsRefused()
    {
        Assert.Contains("0 to 100", Refused($"[{Media(_clip, ", \"volume\": 101")}]"));
        Assert.Contains("0 to 100", Refused($"[{Media(_clip, ", \"volume\": -1")}]"));
        Assert.Contains("only for a media row", Refused($$"""[{ "kind": "text", "path": {{JsonSerializer.Serialize(_heading)}}, "repeat": true }]"""));
        Assert.Contains("not both", Refused("""[{ "keep": 0, "volume": 50 }]"""));
    }

    // The extensions are the operator's own lists in the served app's working folder, where there are any.
    [Fact]
    public void TheServedAppsExtensionListsDecide()
    {
        _root.Folder.File(@"Admin\Database\VideoExtensions.txt", "abc\r\n.def\r\n");
        Assert.Contains(".abc", Refused($"[{Media(_clip)}]"));
        string own = _root.Folder.File(@"영상\새것.ABC", "x");
        Save($"[{Media(own)}]");
        Assert.Equal(own, Row(0).Title);
    }

    // Without them, the lists the build ships (the WPF app ships the same two files).
    [Fact]
    public void TheShippedExtensionListsAreBesideTheServer()
    {
        foreach (string file in new[] { "AudioExtensions.txt", "VideoExtensions.txt" })
            Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(typeof(ReadTools).Assembly.Location)!, "Sys", file)), file);
    }
}
