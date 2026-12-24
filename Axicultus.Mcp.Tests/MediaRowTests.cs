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
        _list = List("52=70>54=4>");
        _root.Recipe();
    }

    public void Dispose() => _root.Dispose();

    // The header of the list: its field 54 holds the flags a row takes that has none of its own (4: widescreen).
    private string List(string header)
    {
        string path = _root.Folder.File(@"Admin\WorshipLists\Json\" + Name + ".json");
        File.Delete(path);
        new ServiceListDocument(2, "7bc46510be87", header, "", [new("T1", _heading, "", "")]).SaveNew(path);
        return path;
    }

    private ListSaveResult Save(string rows) => _root.Tools.ServiceListSave(Name, _root.Reader.ServiceListGet(Name).Stamp,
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
    [InlineData("54=7>", ", \"volume\": 30", "52=30>")]
    public void OnlyTheGivenOptionsAreWritten(string header, string options, string format)
    {
        List(header);
        Save($"[{Media(_clip, options)}]");
        Assert.Equal(new ServiceListEntry("M1", _clip, "", format), Row(0));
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
        Assert.Contains("network", Refused("""[{ "kind": "media", "path": "\\\\server\\share\\a.mp4" }]"""));
        Assert.Contains("needs path", Refused("""[{ "kind": "media" }]"""));
    }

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
