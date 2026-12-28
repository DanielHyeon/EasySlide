using System.Text;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

public class ReadToolsTests
{
    private static (TempFolder Folder, ReadTools Tools, string ListPath) WithList()
    {
        var folder = new TempFolder();
        string text = folder.File(@"files\■예배찬송.txt", "『찬송』");
        string list = folder.File(@"Admin\WorshipLists\Json\01.주일예배.json");
        new ServiceListDocument(2, "id", "fmt", "notes",
        [
            new("D10245", "우리교회말씀", "복음성가", ""),
            new("T1", text, "", ""),
            new("P1", folder.Path + @"\files\없는.pptx", "", ""),
            new("B0;개역개정-20131025.db;;52;5;8;5;11;", "데살로니가전서 5:8-11 (개역개정)", "", ""),
        ]).SaveNew(list);
        folder.File(@"Admin\WorshipLists\Json\깨진.json", "{ not json");
        return (folder, new ReadTools(new DataRoot(folder.Path)), list);
    }

    [Fact]
    public void ServiceListGetGivesKindsPathsExistenceAndTheStampSaveIfUnchangedExpects()
    {
        var (folder, tools, list) = WithList();
        using (folder)
        {
            var view = tools.ServiceListGet("01.주일예배");
            Assert.Equal(ServiceListDocument.Stamp(list), view.Stamp);
            Assert.Equal(["song", "text", "powerpoint", "bible"], view.Rows.Select(r => r.Kind));
            Assert.Equal(10245, view.Rows[0].SongId);
            Assert.True(view.Rows[1].Exists);
            Assert.False(view.Rows[2].Exists);
            Assert.Equal("B0;개역개정-20131025.db;;52;5;8;5;11;", view.Rows[3].ItemId);
            Assert.Null(view.Rows[3].Path);
        }
    }

    [Fact]
    public void ServiceListsGivesRowCountsAndSaysWhichFileIsDamaged()
    {
        var (folder, tools, _) = WithList();
        using (folder)
        {
            var lists = tools.ServiceLists();
            Assert.Equal(4, lists.Single(l => l.Name == "01.주일예배").Rows);
            Assert.NotNull(lists.Single(l => l.Name == "깨진").Error);
        }
    }

    [Theory]
    [InlineData("없는목록")]
    [InlineData(@"..\Json\01.주일예배")]
    [InlineData("")]
    public void AnUnknownOrClimbingListNameIsRefused(string name)
    {
        var (folder, tools, _) = WithList();
        using (folder) Assert.Throws<McpException>(() => tools.ServiceListGet(name));
    }

    [Fact]
    public void RecipeGetSaysWhatIsMissingAndReadsWhatIsThere()
    {
        using var folder = new TempFolder();
        var tools = new ReadTools(new DataRoot(folder.Path));
        Assert.Contains("no recipe", Assert.Throws<McpException>(() => tools.RecipeGet("01.주일예배")).Message);

        folder.File(@"Admin\Mcp\recipes\01.주일예배.md", "# 주일예배");
        var recipe = tools.RecipeGet("01.주일예배");
        Assert.Equal("# 주일예배", recipe.Markdown);
        Assert.Null(recipe.Settings);
        Assert.Contains(recipe.Missing, m => m.Contains("01.주일예배.json"));

        folder.File(@"Admin\Mcp\recipes\01.주일예배.json", """{ "files": ["D:\\a.txt"] }""");
        Assert.Equal(@"D:\a.txt", tools.RecipeGet("01.주일예배").Settings!.Value.GetProperty("files")[0].GetString());
        folder.File(@"Admin\Mcp\recipes\01.주일예배.json", "{ broken");
        Assert.Contains("not valid JSON", Assert.Throws<McpException>(() => tools.RecipeGet("01.주일예배")).Message);
    }

    [Fact]
    public void TextReadGivesTheTextAndItsEncoding()
    {
        using var folder = new TempFolder();
        var tools = new ReadTools(new DataRoot(folder.Path));
        string bom = folder.File("bom.txt");
        File.WriteAllText(bom, "『찬송』\r\n새찬송가 546장", new UTF8Encoding(true));
        Assert.Equal(("utf-8-bom", "『찬송』\r\n새찬송가 546장"), (tools.TextRead(bom).Encoding, tools.TextRead(bom).Text));

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string ansi = folder.File("ansi.txt");
        File.WriteAllBytes(ansi, Encoding.GetEncoding(949).GetBytes("성경봉독"));
        Assert.Equal(("cp949", "성경봉독"), (tools.TextRead(ansi).Encoding, tools.TextRead(ansi).Text));

        Assert.Throws<McpException>(() => tools.TextRead(folder.File("a.pptx", "x")));
        Assert.Throws<McpException>(() => tools.TextRead("relative.txt"));
    }

    // Every file and folder under the root: relative path, length, SHA-256 and last write time (folders: last write time).
    private static List<string> Snapshot(string root) =>
        Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(path =>
        {
            string relative = Path.GetRelativePath(root, path);
            if (Directory.Exists(path)) return $"{relative}/ {Directory.GetLastWriteTimeUtc(path):O}";
            using var stream = File.OpenRead(path);
            return $"{relative} {stream.Length} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))} {File.GetLastWriteTimeUtc(path):O}";
        }).ToList();

    [Fact]
    public void TheReadingToolsCreateNothingInTheWorkingFolder()
    {
        var (folder, _, _) = WithList();
        using (folder)
        {
            // A song database and a Bible, as the apps keep them; a deck, a bulletin and a text file to read.
            Sqlite.Run(Path.Combine(folder.Path, @"Admin\Database\AxicultusDb.db"),
                "create table FOLDER (FolderNo integer primary key, Name text)",
                "create table SONG (SONGID integer primary key, TITLE_1 text, LYRICS text, FOLDERNO integer, SONG_NUMBER integer)",
                "insert into FOLDER values (1, '찬송가')", "insert into SONG values (268, '죄에서 자유를 얻게 함은', '', 1, 268)");
            BibleLookupTests.WriteBible(folder);
            folder.File(@"lib\새찬송가-wide\268장_죄에서 자유를 얻게 함은.pptx", "");
            folder.File(@"lib\복음성가-wide\부르심.pptx", "");
            string deck = PptxReaderTests.Deck(folder);
            string bulletin = folder.File(@"files\주보.hwp");
            File.WriteAllBytes(bulletin, new SyntheticHwp().Paragraph(0, SyntheticHwp.Control(11)).Table(1, 1, 1).Cell(1, 0, 0).Paragraph(2, "성 경 봉 독").Save());
            string text = Path.Combine(folder.Path, @"files\■예배찬송.txt");
            var tools = new ReadTools(new DataRoot(folder.Path));
            string mcp = Path.Combine(folder.Path, @"Admin\Mcp");

            // Without the server's own folder: nothing creates it.
            var before = Snapshot(folder.Path);
            Assert.NotEmpty(tools.ServiceLists());
            Assert.NotEmpty(tools.ServiceListGet("01.주일예배").Rows);
            Assert.Throws<McpException>(() => tools.RecipeGet("01.주일예배"));
            Assert.Equal(2, tools.LibraryFind("268").Missing.Count);
            Assert.True(tools.BibleLookup("시 23").Found);
            Assert.Equal("『찬송』", tools.TextRead(text).Text);
            Assert.Single(tools.PptxRead(deck).Slides);
            Assert.Single(tools.HwpRead(bulletin, ["성경봉독"]).Blocks);
            Assert.False(Directory.Exists(mcp));
            Assert.Equal(before, Snapshot(folder.Path));

            // With settings and a recipe: every tool answers, and still nothing changes.
            folder.File(@"Admin\Mcp\service-prep.json",
                $$"""{ "hymnFolder": "{{(folder.Path + @"\lib\새찬송가-wide").Replace(@"\", @"\\")}}", "songFolder": "{{(folder.Path + @"\lib\복음성가-wide").Replace(@"\", @"\\")}}", "bibleVersion": "개역개정" }""");
            folder.File(@"Admin\Mcp\recipes\01.주일예배.md", "# 주일예배");
            folder.File(@"Admin\Mcp\recipes\01.주일예배.json", """{ "files": [] }""");
            before = Snapshot(folder.Path);
            Assert.NotEmpty(tools.ServiceLists());
            Assert.NotEmpty(tools.ServiceListGet("01.주일예배").Rows);
            Assert.Empty(tools.RecipeGet("01.주일예배").Missing);
            var found = tools.LibraryFind("268");
            Assert.Equal((1, 1), (found.Files.Count, found.Songs.Count));
            Assert.Single(tools.LibraryFind("부르심").Files);
            Assert.True(tools.BibleLookup("살전 5:8-11").Found);
            Assert.Equal("『찬송』", tools.TextRead(text).Text);
            Assert.Single(tools.PptxRead(deck).Slides);
            Assert.Single(tools.HwpRead(bulletin, ["성경봉독"]).Blocks);
            Assert.Equal(before, Snapshot(folder.Path));
            Assert.DoesNotContain(Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories),
                f => f.EndsWith("-journal", StringComparison.OrdinalIgnoreCase) || f.EndsWith("-wal", StringComparison.OrdinalIgnoreCase) || f.EndsWith("-shm", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Theory]
    [InlineData(@"\\127.0.0.1\c$\Windows\win.ini.txt", "network or device")]
    [InlineData(@"\\192.0.2.1\share\a.txt", "network or device")]
    [InlineData(@"//192.0.2.1/share/a.txt", "network or device")]
    [InlineData(@"\\?\C:\a.txt", "network or device")]
    [InlineData(@"\\.\C:\a.txt", "network or device")]
    [InlineData(@"\??\C:\a.txt", "not a full path")]
    [InlineData(@"C:a.txt", "not a full path")]
    [InlineData(@"a.txt", "not a full path")]
    [InlineData(@"C:\a.txt:stream", "alternate data stream")]
    public void APathThatIsNotOnALocalDriveIsRefusedBeforeItIsTouched(string path, string reason)
    {
        using var folder = new TempFolder();
        var tools = new ReadTools(new DataRoot(folder.Path));
        // 192.0.2.1 is a documentation address nothing answers: touching it would take many seconds, not milliseconds.
        string As(string extension) => path.EndsWith(".txt", StringComparison.Ordinal) ? path[..^4] + extension : path + extension;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Contains(reason, Assert.Throws<McpException>(() => tools.TextRead(path)).Message);
        Assert.Contains(reason, Assert.Throws<McpException>(() => tools.PptxRead(As(".pptx"))).Message);
        Assert.Contains(reason, Assert.Throws<McpException>(() => tools.HwpRead(As(".hwp"), ["찬송"])).Message);
        Assert.True(clock.ElapsedMilliseconds < 2000, $"{clock.ElapsedMilliseconds} ms");
        Assert.Contains(reason, DataRoot.LocalPathProblem(path));
    }

    [Fact]
    public void AListRowOnANetworkPathIsNotLookedAt()
    {
        using var folder = new TempFolder();
        new ServiceListDocument(2, "id", "fmt", "notes", [new("P1", @"\\192.0.2.1\share\설교.pptx", "", "")])
            .SaveNew(folder.File(@"Admin\WorshipLists\Json\a.json"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var row = new ReadTools(new DataRoot(folder.Path)).ServiceListGet("a").Rows.Single();
        Assert.Equal(("powerpoint", (bool?)null), (row.Kind, row.Exists));
        Assert.True(clock.ElapsedMilliseconds < 2000, $"{clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void AFileOnANetworkDriveIsRefused()
    {
        var network = DriveInfo.GetDrives().FirstOrDefault(d => d.DriveType == DriveType.Network);
        if (network is null) return; // no network drive on this PC: the syntactic cases above still hold
        Assert.Contains("network drive", DataRoot.LocalPathProblem(Path.Combine(network.Name, "a.txt")));
    }
    // Only a file or database error is said to make something unreadable; a fault of the server is named as one.
    [Fact]
    public void AnErrorIsNamedForWhatItIs()
    {
        static string Message(Exception ex) => Assert.Throws<McpException>(() => ReadTools.Answer<int>("The Bible reference 'x'", () => throw ex)).Message;
        Assert.Equal("The Bible reference 'x' cannot be read: gone", Message(new FileNotFoundException("gone")));
        Assert.StartsWith("The Bible reference 'x': a database cannot be read: ", Message(new System.Data.SQLite.SQLiteException("locked")));
        string unexpected = Message(new InvalidOperationException("boom"));
        Assert.Contains("unexpected error in the server (InvalidOperationException): boom", unexpected);
        Assert.DoesNotContain("database", unexpected);
        Assert.DoesNotContain("cannot be read", unexpected);
    }

    // The lists change every week, so only what holds for any of them is checked: every list reads, its stamp is the
    // hash of its bytes, and PowerPoint's lock files (~$….pptx) beside the decks are not rows.
    [RealFilesFact(nameof(Real.SundayList))]
    [Trait("Category", "RealChurchFiles")]
    public void TheRealListsRead()
    {
        var root = new DataRoot(Real.Root);
        var tools = new ReadTools(root);
        var lists = tools.ServiceLists();
        Assert.Contains(lists, l => l.Name == "01.주일예배");
        foreach (var list in lists)
        {
            Assert.Null(list.Error);
            var view = tools.ServiceListGet(list.Name);
            Assert.Equal(list.Rows, view.Rows.Count);
            Assert.Equal(ServiceListDocument.Stamp(DataRoot.ReadShared(view.Path)), view.Stamp);
            Assert.DoesNotContain(view.Rows, r => Path.GetFileName(r.Path ?? "").StartsWith("~$", StringComparison.Ordinal));
        }
    }
}
