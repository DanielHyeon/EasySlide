using System.Text.Json;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

public class ServiceListSaveTests
{
    // Rows as the apps write them, with an optional field, a switched-off format and a field of a newer version.
    private static (WriteRoot Root, string List, string Hymn268, string Hymn365) Sunday()
    {
        var root = new WriteRoot();
        string heading = root.Folder.File(@"주일예배\■예배찬송.txt", "『찬송』");
        string hymn268 = root.Folder.File(@"lib\새찬송가-wide\268장_죄에서 자유를 얻게 함은.pptx", "x");
        string hymn365 = root.Folder.File(@"lib\새찬송가-wide\365장_마음속에 근심 있는 사람.pptx", "x");
        using var future = JsonDocument.Parse("""{ "level": 3, "tags": ["a", "b"] }""");
        string list = root.List(
            new("D10245", "우리교회말씀", "복음성가", "") { Extensions = new() { ["futureField"] = future.RootElement.Clone() } },
            new("T1", heading, "", "") { Text = "안내" },
            new("P1", hymn268, "", "") { DisabledFormatData = "21=1>" },
            new("B0;개역개정-20131025.db;;52;5;8;5;11;", "데살로니가전서 5:8-11 (개역개정)", "", "47=40>"));
        root.Recipe();
        return (root, list, hymn268, hymn365);
    }

    private static JsonElement Items(string path) => JsonDocument.Parse(File.ReadAllBytes(path)).RootElement.GetProperty("items");

    private static string Header(string path) => string.Join("\n", JsonDocument.Parse(File.ReadAllBytes(path)).RootElement.EnumerateObject()
        .Where(p => p.Name is not "items").Select(p => p.Name + "=" + p.Value.GetRawText()));

    [Fact]
    public void KeptRowsAndTheHeaderStayByteForByteAndANewRowTakesItsPlace()
    {
        var (root, list, _, hymn365) = Sunday();
        using (root)
        {
            var before = Items(list).EnumerateArray().Select(i => i.GetRawText()).ToList();
            string header = Header(list);
            var view = root.Reader.ServiceListGet("01.주일예배");
            var result = root.Tools.ServiceListSave("01.주일예배", view.Stamp,
                [new(Keep: 0), new(Keep: 1), new(Kind: "powerpoint", Path: hymn365), new(Keep: 3)]);

            var after = Items(list).EnumerateArray().Select(i => i.GetRawText()).ToList();
            Assert.Equal(4, after.Count);
            Assert.Equal([before[0], before[1], before[3]], [after[0], after[1], after[3]]);
            Assert.Contains("futureField", after[0]);
            Assert.Equal(header, Header(list));
            var row = Items(list)[2];
            Assert.Equal(("P1", hymn365, ""), (row.GetProperty("itemId").GetString(), row.GetProperty("title").GetString(), row.GetProperty("folder").GetString()));
            Assert.Equal(ServiceListDocument.Stamp(list), result.Stamp);
            Assert.Matches("^[0-9a-f]{8}$", result.Job);
            Assert.Null(result.MissingFiles);
            // The apps' reader takes it.
            Assert.Equal(4, ServiceListDocument.ReadJson(File.ReadAllText(list)).Items.Count);
        }
    }

    // The app changed the list after the agent read it: the save is refused and the app's change stays.
    [Fact]
    public void AStaleStampIsRefusedAndTheAppsChangeStays()
    {
        var (root, list, _, hymn365) = Sunday();
        using (root)
        {
            string stamp = root.Reader.ServiceListGet("01.주일예배").Stamp;
            var app = ServiceListDocument.ReadJson(File.ReadAllText(list));
            (app with { Items = app.Items.Skip(1).ToList() }).SaveIfUnchanged(list, stamp);
            string appVersion = Bytes.Sha(list);

            var refused = Assert.Throws<McpException>(() => root.Tools.ServiceListSave("01.주일예배", stamp, [new(Keep: 0), new(Kind: "powerpoint", Path: hymn365)]));
            Assert.Contains("Read the list again", refused.Message);
            Assert.Equal(appVersion, Bytes.Sha(list));
            Assert.False(Directory.Exists(root.Mcp + @"\backup"));
        }
    }

    [Fact]
    public void ANewRowWhoseFileIsMissingOrInTheServersFolderIsRefused()
    {
        var (root, list, _, _) = Sunday();
        using (root)
        {
            string stamp = root.Reader.ServiceListGet("01.주일예배").Stamp;
            string sha = Bytes.Sha(list);
            Assert.Contains("there is no file", Assert.Throws<McpException>(() =>
                root.Tools.ServiceListSave("01.주일예배", stamp, [new(Keep: 0), new(Kind: "powerpoint", Path: root.Path + @"\없는.pptx")])).Message);
            string quarantined = root.Folder.File(@"Admin\Mcp\downloads\0001\받은.pptx", "x");
            Assert.Contains("server's own folder", Assert.Throws<McpException>(() =>
                root.Tools.ServiceListSave("01.주일예배", stamp, [new(Kind: "powerpoint", Path: quarantined)])).Message);
            Assert.Contains("not a .ppt or .pptx", Assert.Throws<McpException>(() =>
                root.Tools.ServiceListSave("01.주일예배", stamp, [new(Kind: "powerpoint", Path: list)])).Message);
            Assert.Contains("keep 9", Assert.Throws<McpException>(() => root.Tools.ServiceListSave("01.주일예배", stamp, [new(Keep: 9)])).Message);
            Assert.Contains("not both", Assert.Throws<McpException>(() => root.Tools.ServiceListSave("01.주일예배", stamp, [new(Keep: 0, Kind: "text")])).Message);
            Assert.Equal(sha, Bytes.Sha(list));
            Assert.False(Directory.Exists(root.Mcp + @"\backup"));
            Assert.False(Directory.Exists(root.Mcp + @"\log"));
        }
    }

    // Architect, 2026-12-15: a kept row is saved as it is even when its file is only on the church PC; the answer names it.
    [Fact]
    public void AKeptRowWhoseFileIsNotOnThisPcIsSavedAsItIsAndNamed()
    {
        using var root = new WriteRoot();
        string elsewhere = @"D:\OneDrive - 없는폴더-" + Guid.NewGuid().ToString("N") + @"\설교-수요예배.pptx";
        string heading = root.Folder.File(@"주일예배\■성경봉독.txt", "[오늘의 말씀]");
        string list = root.List(new("T1", heading, "", ""), new("P1", elsewhere, "", ""));
        root.Recipe();
        string kept = Items(list)[1].GetRawText();
        var result = root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, [new(Keep: 1), new(Keep: 0)]);
        Assert.Equal(kept, Items(list)[0].GetRawText());
        Assert.Equal(new MissingFileRow(0, elsewhere), Assert.Single(result.MissingFiles!));
    }

    [Fact]
    public void BibleAndSongRowsAreWrittenAsTheAppsWriteThem()
    {
        var (root, list, _, _) = Sunday();
        using (root)
        {
            BibleLookupTests.WriteBible(root.Folder);
            Sqlite.Run(System.IO.Path.Combine(root.Path, @"Admin\Database\AxicultusDb.db"),
                "create table FOLDER (FolderNo integer primary key, Name text)",
                "create table SONG (SONGID integer primary key, TITLE_1 text, LYRICS text, FOLDERNO integer, SONG_NUMBER integer)",
                "insert into FOLDER values (1, '찬송가')", "insert into SONG values (268, '죄에서 자유를 얻게 함은', '', 1, 268)");
            root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp,
                [new(Kind: "bible", Reference: "살전 5:8-11"), new(Kind: "song", SongId: 268)]);
            var rows = ServiceListDocument.ReadJson(File.ReadAllText(list)).Items;
            Assert.Equal(new ServiceListEntry("B0;개역개정-20131025.db;;52;5;8;5;11;", "데살로니가전서 5:8-11 (개역개정)", "", ""), rows[0]);
            Assert.Equal(new ServiceListEntry("D268", "죄에서 자유를 얻게 함은", "찬송가", ""), rows[1]);

            string stamp = root.Reader.ServiceListGet("01.주일예배").Stamp;
            Assert.Contains("no song 999", Assert.Throws<McpException>(() => root.Tools.ServiceListSave("01.주일예배", stamp, [new(Kind: "song", SongId: 999)])).Message);
            Assert.Throws<McpException>(() => root.Tools.ServiceListSave("01.주일예배", stamp, [new(Kind: "bible", Reference: "없는책 1:1")]));
        }
    }

    [Fact]
    public void AListWithoutARecipeIsNotSaved()
    {
        var (root, list, _, _) = Sunday();
        using (root)
        {
            File.Delete(System.IO.Path.Combine(root.Path, @"Admin\Mcp\recipes\01.주일예배.json"));
            string sha = Bytes.Sha(list);
            Assert.Contains("no recipe", Assert.Throws<McpException>(() =>
                root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, [new(Keep: 0)])).Message);
            Assert.Equal(sha, Bytes.Sha(list));
        }
    }

    // A list file not written by the apps' writer (another spacing): it is saved as the writer spells it, with the same
    // values, and the answer says so.
    [Fact]
    public void AListTheWriterWouldRespellIsSavedWithTheSameValues()
    {
        using var root = new WriteRoot();
        string list = root.Folder.File(@"Admin\WorshipLists\Json\01.주일예배.json",
            """{"version":2,"systemId":"x","formatData":{},"notes":null,"items":[{"itemId":"T1","title":"C:\\a.txt","folder":"","formatData":{}},{"itemId":"P1","title":"C:\\b.pptx","folder":"","formatData":{"headingMode":1}}]}""");
        root.Recipe();
        var before = ServiceListDocument.ReadJson(File.ReadAllText(list));
        var result = root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, [new(Keep: 1), new(Keep: 0)]);
        Assert.Contains("not spelled as the apps' list writer spells it", result.Note);
        var after = ServiceListDocument.ReadJson(File.ReadAllText(list));
        Assert.Equal((before.SystemId, before.Notes, before.FormatData), (after.SystemId, after.Notes, after.FormatData));
        Assert.Equal([before.Items[1], before.Items[0]], after.Items);
        Assert.Equal(ServiceListDocument.ReadJson(File.ReadAllText(list)).ToJson(), File.ReadAllBytes(list));
    }

    // A version 1 list (formats as legacy strings, \u escapes) as the apps still have it: saved in the current format; the
    // kept rows and the header keep their values and their format strings read back the same. A second save on the
    // now version 2 file keeps the kept rows and the header byte for byte.
    [Fact]
    public void AVersionOneListIsSavedInTheCurrentFormatWithTheSameValues()
    {
        using var root = new WriteRoot();
        string heading = root.Folder.File(@"주일예배\■예배찬송.txt", "『찬송』");
        string other = root.Folder.File(@"주일예배\■성경봉독.txt", "[오늘의 말씀]");
        string list = root.Folder.File(@"Admin\WorshipLists\Json\01.주일예배.json", $$"""
            {
              "version": 1,
              "systemId": "7bc46510be87",
              "formatData": "11=-1\u003E17=Microsoft Sans Serif\u003E21=0\u003E23=2\u003E22=2\u003E26=-14457718\u003E43=\ub9d1\uc740 \uace0\ub515\u003E51=\u003E72=None\u003E103=-16777216\u003E",
              "notes": "\uc8fc\uc77c \uc608\ubc30",
              "items": [
                {
                  "itemId": "T1",
                  "title": "{{heading.Replace(@"\", @"\\")}}",
                  "folder": "",
                  "formatData": ""
                },
                {
                  "itemId": "D10245",
                  "title": "\uc6b0\ub9ac\uad50\ud68c\ub9d0\uc500",
                  "folder": "\ubcf5\uc74c\uc131\uac00",
                  "formatData": "47=40\u003E48=30\u003E21=1\u003E21=2\u003E"
                },
                {
                  "itemId": "B0;\uac1c\uc5ed\uac1c\uc815-20131025.db;;52;5;8;5;11;",
                  "title": "\ub370\uc0b4\ub85c\ub2c8\uac00\uc804\uc11c 5:8-11 (\uac1c\uc5ed\uac1c\uc815)",
                  "folder": "",
                  "formatData": "47=40"
                }
              ]
            }
            """);
        root.Recipe();
        var before = ServiceListDocument.ReadJson(File.ReadAllText(list));
        Assert.Equal("11=-1>17=Microsoft Sans Serif>21=0>23=2>22=2>26=-14457718>43=맑은 고딕>51=>72=None>103=-16777216>", before.FormatData);

        var result = root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp,
            [new(Keep: 0), new(Keep: 1), new(Keep: 2), new(Kind: "text", Path: other)]);
        Assert.Contains("older file format (version 1)", result.Note);
        Assert.Equal(2, JsonDocument.Parse(File.ReadAllBytes(list)).RootElement.GetProperty("version").GetInt32());
        var after = ServiceListDocument.ReadJson(File.ReadAllText(list));
        Assert.Equal((before.SystemId, before.Notes, before.FormatData), (after.SystemId, after.Notes, after.FormatData));
        Assert.Equal(before.Items, after.Items.Take(3));
        Assert.Equal(["", "47=40>48=30>21=1>21=2>", "47=40"], after.Items.Take(3).Select(i => i.FormatData));

        var kept = Items(list).EnumerateArray().Take(3).Select(i => i.GetRawText()).ToList();
        string header = Header(list);
        var second = root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp,
            [new(Keep: 0), new(Keep: 1), new(Keep: 2), new(Kind: "text", Path: heading)]);
        Assert.Null(second.Note);
        Assert.Equal(kept, Items(list).EnumerateArray().Take(3).Select(i => i.GetRawText()));
        Assert.Equal(header, Header(list));
    }

    // A top-level field the apps' list writer does not carry would be lost: the list is not saved.
    [Fact]
    public void AListWithAFieldTheWriterDoesNotCarryIsNotSaved()
    {
        using var root = new WriteRoot();
        string list = root.Folder.File(@"Admin\WorshipLists\Json\01.주일예배.json",
            """{"version":2,"systemId":"x","formatData":{},"notes":null,"items":[{"itemId":"T1","title":"C:\\a.txt","folder":"","formatData":{}},{"itemId":"P1","title":"C:\\b.pptx","folder":"","formatData":{}}],"futureHeader":{"a":1}}""");
        root.Recipe();
        string sha = Bytes.Sha(list);
        Assert.Contains("'futureHeader'", Assert.Throws<McpException>(() =>
            root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, [new(Keep: 1), new(Keep: 0)])).Message);
        Assert.Equal(sha, Bytes.Sha(list));
        Assert.False(Directory.Exists(root.Mcp + @"\backup"));
    }

    // Every row kept in its place: nothing is written, no job, no backup, no log line.
    [Fact]
    public void ASaveThatChangesNothingWritesNothing()
    {
        var (root, list, _, _) = Sunday();
        using (root)
        {
            var info = new FileInfo(list);
            (string Sha, DateTime Time) before = (Bytes.Sha(list), info.LastWriteTimeUtc);
            string stamp = root.Reader.ServiceListGet("01.주일예배").Stamp;
            var result = root.Tools.ServiceListSave("01.주일예배", stamp, [new(Keep: 0), new(Keep: 1), new(Keep: 2), new(Keep: 3)]);
            Assert.Equal((null, stamp, 4), (result.Job, result.Stamp, result.Rows));
            Assert.Contains("already like this", result.Note);
            Assert.Equal(before, (Bytes.Sha(list), new FileInfo(list).LastWriteTimeUtc));
            Assert.False(Directory.Exists(root.Mcp + @"\backup"));
            Assert.False(Directory.Exists(root.Mcp + @"\log"));
        }
    }

    [Fact]
    public void NothingIsSavedOnAirAndTheSameCallWorksAfterwards()
    {
        var (root, list, _, hymn365) = Sunday();
        using (root)
        {
            string stamp = root.Reader.ServiceListGet("01.주일예배").Stamp;
            string sha = Bytes.Sha(list);
            using (root.OnAir())
                Assert.Contains("on air", Assert.Throws<McpException>(() => root.Tools.ServiceListSave("01.주일예배", stamp, [new(Kind: "powerpoint", Path: hymn365)])).Message);
            Assert.Equal(sha, Bytes.Sha(list));
            root.Tools.ServiceListSave("01.주일예배", stamp, [new(Kind: "powerpoint", Path: hymn365)]);
            Assert.NotEqual(sha, Bytes.Sha(list));
        }
    }

    // The checks of kept rows and header, each handed a written list that fails it (the list writer makes none): each refuses.
    [Theory]
    [InlineData("unknownField", "'futureHeader'")]
    [InlineData("headerValue", "header (systemId, notes or formatData) would not be saved as it is")]
    [InlineData("rowValue", "Row 0 would not be saved as it is")]
    [InlineData("rowBytes", "Row 0 would not be saved byte for byte")]
    [InlineData("headerBytes", "header would not be saved byte for byte")]
    public void EachCheckOfTheKeptRowsRefusesABadResult(string kind, string reason)
    {
        var document = new ServiceListDocument(2, "7bc46510be87", "21=0>", "hello",
            [new("T1", @"C:\a.txt", "", ""), new("P1", @"C:\b.pptx", "", "")]);
        byte[] original = document.ToJson();
        string written = System.Text.Encoding.UTF8.GetString(original);
        List<(int From, int To)> kept = [(0, 0), (1, 1)];
        Assert.Null(ListSaver.CheckKept(original, document, original, kept)); // the good result passes

        string Once(string text, string from, string to)
        {
            int at = text.IndexOf(from, StringComparison.Ordinal);
            Assert.True(at >= 0, from);
            return text[..at] + to + text[(at + from.Length)..];
        }
        byte[] bad = kind switch
        {
            "headerValue" => (document with { Notes = "other" }).ToJson(),
            "rowValue" => (document with { Items = [new("T1", @"C:\c.txt", "", ""), document.Items[1]] }).ToJson(),
            "rowBytes" => System.Text.Encoding.UTF8.GetBytes(Once(written, "a.txt", @"\u0061.txt")),
            "headerBytes" => System.Text.Encoding.UTF8.GetBytes(Once(written, "\"hello\"", "\"\\u0068ello\"")),
            _ => original
        };
        if (kind == "unknownField") original = System.Text.Encoding.UTF8.GetBytes(Once(written, "\"items\"", "\"futureHeader\": 1, \"items\""));
        Assert.Contains(reason, Assert.Throws<McpException>(() => ListSaver.CheckKept(original, document, bad, kept)).Message);
    }

    [Fact]
    public void TheNoteNamesTheAppsThatRun()
    {
        Assert.Null(ListSaver.RunningNote([]));
        Assert.Equal("Axicultus is running: reopen the list there to see it.", ListSaver.RunningNote(["Axicultus"]));
        Assert.Equal("Axicultuss is running: reopen the list there to see it.", ListSaver.RunningNote(["Axicultuss"]));
        Assert.Equal("Axicultuss and Axicultus are running: reopen the list in each to see it.", ListSaver.RunningNote(["Axicultuss", "Axicultus"]));
    }

    // A copy of the real Sunday list: every row kept but one hymn deck swapped; the other rows and the header stay byte for byte.
    [RealFilesFact(nameof(Real.SundayList))]
    [Trait("Category", "RealChurchFiles")]
    public void TheRealSundayListKeepsItsRowsByteForByte()
    {
        using var root = new WriteRoot();
        string list = root.Folder.File(@"Admin\WorshipLists\Json\01.주일예배.json");
        File.Copy(Real.SundayList, list);
        root.Recipe();
        var view = root.Reader.ServiceListGet("01.주일예배");
        int swap = view.Rows.First(r => r.Kind == "powerpoint").Index;
        string deck = root.Folder.File(@"lib\새찬송가-wide\365장_마음속에 근심 있는 사람.pptx", "x");
        var before = Items(list).EnumerateArray().Select(i => i.GetRawText()).ToList();
        string header = Header(list);
        root.Tools.ServiceListSave("01.주일예배", view.Stamp,
            view.Rows.Select(r => r.Index == swap ? new ListRowInput(Kind: "powerpoint", Path: deck) : new ListRowInput(Keep: r.Index)).ToArray());
        var after = Items(list).EnumerateArray().Select(i => i.GetRawText()).ToList();
        Assert.Equal(before.Count, after.Count);
        for (int i = 0; i < before.Count; i++)
            if (i != swap) Assert.Equal(before[i], after[i]);
        Assert.Equal(header.Replace("version=1", "version=2"), Header(list));
    }

    // Copies of every real list (most are version 1): every row kept and a heading added. The header and the kept rows
    // read back with the same values (format strings exactly as the apps read them from the original).
    [RealFilesFact(nameof(Real.Lists))]
    [Trait("Category", "RealChurchFiles")]
    public void EveryRealListKeepsItsValuesWhenSaved()
    {
        using var root = new WriteRoot();
        string heading = root.Folder.File(@"주일예배\■예배찬송.txt", "『찬송』");
        var lost = new List<string>();
        foreach (string real in Directory.GetFiles(Real.Lists, "*.json"))
        {
            string name = Path.GetFileNameWithoutExtension(real);
            string list = root.Folder.File(@"Admin\WorshipLists\Json\" + name + ".json");
            File.Copy(real, list, overwrite: true);
            root.Folder.File(@"Admin\Mcp\recipes\" + name + ".json", """{ "editableFiles": [] }""");
            var before = ServiceListDocument.ReadJson(File.ReadAllText(list));
            var view = root.Reader.ServiceListGet(name);
            root.Tools.ServiceListSave(name, view.Stamp, [.. view.Rows.Select(r => new ListRowInput(Keep: r.Index)), new(Kind: "text", Path: heading)]);
            var after = ServiceListDocument.ReadJson(File.ReadAllText(list));
            if (after.FormatData != before.FormatData) lost.Add($"{name}: header formatData '{before.FormatData}' -> '{after.FormatData}'");
            if ((after.SystemId, after.Notes, after.LegacyText) != (before.SystemId, before.Notes, before.LegacyText)) lost.Add($"{name}: header");
            for (int i = 0; i < before.Items.Count; i++)
                if (after.Items[i].FormatData != before.Items[i].FormatData || after.Items[i] with { Extensions = null } != before.Items[i] with { Extensions = null })
                    lost.Add($"{name}: row {i} '{before.Items[i].FormatData}' -> '{after.Items[i].FormatData}'");
        }
        Assert.Empty(lost);
    }
}
