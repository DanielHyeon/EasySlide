using System.Data.SQLite;
using Axicultus.Wpf.Library;
using Xunit;

namespace Axicultus.Mcp.Tests;

internal static class Sqlite
{
    public static void Run(string path, params string[] statements)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var connection = new SQLiteConnection($"Data Source={path};Version=3");
        connection.Open();
        foreach (string sql in statements)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }
}

public class LibraryTests
{
    private static (TempFolder Folder, DataRoot Root) Library()
    {
        var folder = new TempFolder();
        foreach (string file in new[]
                 {
                     @"lib\새찬송가-wide\201~300\268장_죄에서 자유를 얻게 함은_새찬송가악보_PPTX.pptx",
                     @"lib\새찬송가-wide\401~500\438장_내_영혼이_은총입어_새찬송가악보_PPTX.pptx",
                     @"lib\새찬송가-wide\1268장_다른 곡.pptx",
                     @"lib\새찬송가-wide\~$268장_잠금.pptx",
                     @"lib\복음성가-wide\268 다른 노래.pptx",
                     @"lib\복음성가-wide\하나님의 부르심.pptx",
                     @"lib\복음성가-wide\내 영혼이 은총 입어(편곡).ppt",
                     @"lib\새찬송가-wide\1~100\21장_다 찬양하여라.pptx",
                     @"lib\새찬송가-wide\101~200\121장_우리 구주 나신 날.pptx",
                     @"lib\새찬송가-wide\201~300\221장_주 믿는 형제들.pptx",
                     @"lib\새찬송가-wide\601~645\621장_찬양하라 내 영혼아.pptx",
                     @"lib\복음성가-wide\21 주님의 사랑.pptx",
                 })
            folder.File(file, "");
        folder.File(@"Admin\Mcp\service-prep.json",
            $$"""{ "HymnFolder": "{{(folder.Path + @"\lib\새찬송가-wide").Replace(@"\", @"\\")}}", "songFolder": "{{(folder.Path + @"\lib\복음성가-wide").Replace(@"\", @"\\")}}" }""");
        Sqlite.Run(Path.Combine(folder.Path, @"Admin\Database\AxicultusDb.db"),
            "create table FOLDER (FolderNo integer primary key, Name text)",
            "create table SONG (SONGID integer primary key, TITLE_1 text, LYRICS text, FOLDERNO integer, SONG_NUMBER integer)",
            "insert into FOLDER values (1, '찬송가'), (2, '복음성가')",
            "insert into SONG values (10245, '우리교회말씀', '[1]\n교회가 평안하여', 2, 0), (268, '죄에서 자유를 얻게 함은', '', 1, 268), (9, '숨은 곡', '', 0, 268), (6023, '주님의 임재 앞에서8999', '', 2, 0), (21, '다 찬양하여라', '', 1, 21), (1121, '우리 구주 나신 날', '', 1, 121)");
        return (folder, new DataRoot(folder.Path));
    }

    [Fact]
    public void AHymnNumberMatchesOnlyThatNumberInTheHymnFolder()
    {
        var (folder, root) = Library();
        using (folder)
        {
            var result = Mcp.Library.Find(root, "268");
            var file = Assert.Single(result.Files);
            Assert.Equal(("hymn", 268), (file.Folder, file.HymnNumber));
            Assert.EndsWith("268장_죄에서 자유를 얻게 함은_새찬송가악보_PPTX.pptx", file.Path);
            Assert.Equal(268, Assert.Single(result.Songs).SongId);
            Assert.Empty(result.Missing);
        }
    }

    [Fact]
    public void ATitleIsFoundInBothFoldersIgnoringSpacesAndUnderscores()
    {
        var (folder, root) = Library();
        using (folder)
        {
            var result = Mcp.Library.Find(root, "내 영혼이 은총입어");
            Assert.Equal(["hymn", "song"], result.Files.Select(f => f.Folder));
            Assert.Equal("song", Assert.Single(Mcp.Library.Find(root, "하나님의부르심").Files).Folder);
            Assert.Equal(("우리교회말씀", "복음성가"), (Assert.Single(Mcp.Library.Find(root, "우리교회").Songs).Title, Mcp.Library.Find(root, "우리교회").Songs[0].Folder));
        }
    }

    [Theory]
    [InlineData("21")]
    [InlineData("21장")]
    [InlineData(" 21 장 ")]
    [InlineData("새찬송가 21장")]
    [InlineData("새찬송가21장")]
    [InlineData("찬송가 21장")]
    [InlineData("찬송 21")]
    [InlineData("찬 21")]
    public void AHymnNumberAsTheBulletinWritesItIsThatNumberOnly(string query)
    {
        var (folder, root) = Library();
        using (folder)
        {
            var result = Mcp.Library.Find(root, query);
            var file = Assert.Single(result.Files);
            Assert.Equal(("hymn", 21), (file.Folder, file.HymnNumber));
            Assert.Equal(21, Assert.Single(result.Songs).SongId);
        }
    }

    // The old unified hymnal numbers its hymns differently, so its number is not looked up: no files, no songs, and the
    // reason. File names are not affected: a file named with that hymnal still has its number and sort place.
    [Fact]
    public void AnOldHymnalNumberIsNotSearched()
    {
        var (folder, root) = Library();
        using (folder)
        {
            var result = Mcp.Library.Find(root, "통일찬송가 21장");
            Assert.Empty(result.Files);
            Assert.Empty(result.Songs);
            Assert.Contains("only numbers of the new hymnal (새찬송가) are searched", result.Note);
            Assert.Null(Mcp.Library.Find(root, "21장").Note);
        }
        Assert.Equal(21, Axicultus.Module.PowerPointSourceFiles.HymnNumber(@"C:\a\통일찬송가 21장 다 찬양하여라.pptx"));
        Assert.Equal(["통일찬송가 21장.pptx", "통일찬송가 268장.pptx"],
            Axicultus.Module.PowerPointSourceFiles.Sort(["통일찬송가 268장.pptx", "통일찬송가 21장.pptx"], f => f, Axicultus.Module.PowerPointSortOrder.HymnNumber));
    }

    // A song database whose number columns are declared INT and SMALLINT (System.Data.SQLite gives Int32 and Int16).
    [Fact]
    public void SongsAreFoundWhenTheirColumnsAreDeclaredInt()
    {
        using var folder = new TempFolder();
        string hymns = folder.File(@"lib\새찬송가-wide\x"), songs = folder.File(@"lib\복음성가-wide\x");
        folder.File(@"Admin\Mcp\service-prep.json",
            $$"""{ "hymnFolder": "{{Path.GetDirectoryName(hymns)!.Replace(@"\", @"\\")}}", "songFolder": "{{Path.GetDirectoryName(songs)!.Replace(@"\", @"\\")}}" }""");
        Sqlite.Run(Path.Combine(folder.Path, @"Admin\Database\AxicultusDb.db"),
            "create table FOLDER (FolderNo INT, Name text)",
            "create table SONG (SONGID INT, TITLE_1 text, LYRICS text, FOLDERNO SMALLINT, SONG_NUMBER SMALLINT)",
            "insert into FOLDER values (1, '찬송가')",
            "insert into SONG values (268, '죄에서 자유를 얻게 함은', '', 1, 268), (7, '다른 곡', '', 1, NULL)");
        var root = new DataRoot(folder.Path);
        var song = Assert.Single(Mcp.Library.Find(root, "268").Songs);
        Assert.Equal((268, 268, "찬송가"), (song.SongId, song.Number ?? 0, song.Folder));
        Assert.Equal(7, Assert.Single(Mcp.Library.Find(root, "다른 곡").Songs).SongId);
    }

    // A folder that cannot be listed is named in Missing with the reason; the rest of the library is still searched.
    [Fact]
    public void AFolderThatCannotBeListedIsNamed()
    {
        if (!OperatingSystem.IsWindows()) return; // folder permissions as Windows sets them
        var (folder, root) = Library();
        using (folder)
        {
            var locked = new DirectoryInfo(Path.Combine(folder.Path, @"lib\새찬송가-wide\401~500"));
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
            var deny = new System.Security.AccessControl.FileSystemAccessRule(user, System.Security.AccessControl.FileSystemRights.ListDirectory,
                System.Security.AccessControl.AccessControlType.Deny);
            var acl = locked.GetAccessControl();
            acl.AddAccessRule(deny);
            locked.SetAccessControl(acl);
            try
            {
                var result = Mcp.Library.Find(root, "268");
                Assert.Equal("hymn", Assert.Single(result.Files).Folder);
                Assert.Contains(result.Missing, m => m.Contains("cannot be read", StringComparison.Ordinal) && m.Contains(locked.FullName, StringComparison.Ordinal));
            }
            finally
            {
                acl = locked.GetAccessControl();
                acl.RemoveAccessRule(deny);
                locked.SetAccessControl(acl);
            }
        }
    }

    // Where the line is drawn: the whole query must be a number in one of the bulletin's forms. A title that starts with
    // digits and goes on is a title, searched in both folders by its text.
    [Fact]
    public void ATitleThatStartsWithDigitsIsATitle()
    {
        var (folder, root) = Library();
        using (folder)
        {
            var result = Mcp.Library.Find(root, "21 주님의 사랑");
            Assert.Equal("song", Assert.Single(result.Files).Folder);
            Assert.Empty(Mcp.Library.Find(root, "21장 다른 곡").Files);
            Assert.Single(Mcp.Library.Find(root, "21장 다 찬양하여라").Files); // the file's own name, as a title
        }
    }

    [Fact]
    public void AnUnknownHymnGivesNothing()
    {
        var (folder, root) = Library();
        using (folder)
        {
            var result = Mcp.Library.Find(root, "999");
            Assert.Empty(result.Files);
            Assert.Empty(result.Songs);
        }
    }

    [Fact]
    public void AConfiguredFolderThatIsNotThereIsNamed()
    {
        using var folder = new TempFolder();
        folder.File(@"Admin\Mcp\service-prep.json", """{ "hymnFolder": "Z:\\없음", "songFolder": "Z:\\없음2" }""");
        var result = Mcp.Library.Find(new DataRoot(folder.Path), "부르심");
        Assert.Equal(2, result.Missing.Count);
        Assert.Contains("Z:\\없음", result.Missing[0]);
    }
}

public class BibleLookupTests
{
    // A Bible version catalog and a small Bible: book names at book 0, chapter 10; a few verses of 1 Thessalonians 5 and Psalm 23.
    private static (TempFolder Folder, DataRoot Root) Bible(string? settings = null, bool nameOf52 = true)
    {
        var folder = new TempFolder();
        WriteBible(folder, nameOf52);
        if (settings is not null) File.WriteAllText(folder.File(@"Admin\Mcp\service-prep.json"), settings, new System.Text.UTF8Encoding(true)); // with a BOM, as Notepad may
        return (folder, new DataRoot(folder.Path));
    }

    internal static void WriteBible(TempFolder folder, bool nameOf52 = true)
    {
        Sqlite.Run(Path.Combine(folder.Path, @"Admin\Database\EsBiblesList.db"),
            "create table Biblefolder (NAME text, FILENAME text, DESCRIPTION text, COPYRIGHT text, SONGFOLDER integer, SIZE integer, DISPLAYORDER integer)",
            "insert into Biblefolder values ('개역개정', '개역개정-20131025.db', '', '', 1, 80, 0), ('다른역', 'other.db', '', '', 1, 80, 1)");
        var names = Enumerable.Range(1, 66).Select(n => n switch { 19 => "시편", 52 => "데살로니가전서", 47 => "고린도후서", 54 => "디모데전서", _ => "책" + n }).ToList();
        var verses = new List<string>();
        verses.AddRange(names.Select((name, i) => $"(0, 10, {i + 1}, '{name}')").Where((_, i) => nameOf52 || i + 1 != 52));
        verses.AddRange(Enumerable.Range(1, 28).Select(v => $"(52, 5, {v}, '구절 5:{v}')"));
        verses.AddRange(Enumerable.Range(1, 6).Select(v => $"(19, 23, {v}, '시 23:{v}')"));
        verses.AddRange(Enumerable.Range(1, 3).Select(v => $"(19, 24, {v}, '시 24:{v}')"));
        verses.AddRange(Enumerable.Range(1, 3).Select(v => $"(54, 1, {v}, '딤전 1:{v}')"));
        Sqlite.Run(Path.Combine(folder.Path, @"HolyBibles\개역개정-20131025.db"),
            "create table Bible (book integer, chapter integer, verse integer, bibletext text)",
            "insert into Bible values " + string.Join(", ", verses));
    }

    [Fact]
    public void ABookWithoutItsNameInTheFileIsNotFoundWithAReason()
    {
        var (folder, root) = Bible(nameOf52: false);
        using (folder)
        {
            var result = new ReadTools(root).BibleLookup("살전 5:8-11");
            Assert.False(result.Found);
            Assert.Contains("no name for book 52", result.Reason);
        }
    }

    // A book's full name is found by the book's number, not by its place among the names the file has: without a name
    // for book 52, a later book is still that book.
    [Fact]
    public void ALaterBookIsFoundWhenAnEarlierBookHasNoName()
    {
        var (folder, root) = Bible(nameOf52: false);
        using (folder)
        {
            var result = BibleLookup.Find(root, "디모데전서 1:1-3");
            Assert.True(result.Found, result.Reason);
            Assert.Equal(("B0;개역개정-20131025.db;;54;1;1;1;3;", "디모데전서 1:1-3 (개역개정)"), (result.ItemId, result.Title));
        }
    }

    [Fact]
    public void ANumberTooBigIsNotFoundWithAReason()
    {
        var (folder, root) = Bible();
        using (folder)
        {
            var result = new ReadTools(root).BibleLookup("시 23:99999999999");
            Assert.False(result.Found);
            Assert.Contains("cannot be read", result.Reason);
        }
    }

    [Theory]
    [InlineData("데살로니가전서 5:8-11")]
    [InlineData("살전5:8-11")]
    [InlineData("살전 5.8 - 11")]
    public void AReferenceGivesTheRowTheAppsWrite(string reference)
    {
        var (folder, root) = Bible("""{ "bibleVersion": "개역개정" }""");
        using (folder)
        {
            var result = BibleLookup.Find(root, reference);
            Assert.True(result.Found, result.Reason);
            Assert.Equal("B0;개역개정-20131025.db;;52;5;8;5;11;", result.ItemId);
            Assert.Equal("데살로니가전서 5:8-11 (개역개정)", result.Title);
            Assert.Equal("5:8 구절 5:8\n9 구절 5:9\n10 구절 5:10\n11 구절 5:11", result.Text);
            Assert.Null(result.Note);
        }
    }

    [Fact]
    public void WholeChaptersAndChapterRangesFollowTheBibleTab()
    {
        var (folder, root) = Bible();
        using (folder)
        {
            var chapter = BibleLookup.Find(root, "시 23");
            Assert.Equal(("B0;개역개정-20131025.db;;19;23;1;23;6;", "시편 23:1-6 (개역개정)"), (chapter.ItemId, chapter.Title));
            Assert.Contains("used the first version, 개역개정", chapter.Note);
            var range = BibleLookup.Find(root, "시편 23:5-24:2");
            Assert.Equal(("B0;개역개정-20131025.db;;19;23;5;23;6;19;24;1;24;2;", "시편 23:5 - 24:2 (개역개정)"), (range.ItemId, range.Title));
        }
    }

    [Theory]
    [InlineData("데살로니가전서 5:80")]
    [InlineData("데살로니가전서 5:8-40")]
    [InlineData("호호 1:1")]
    [InlineData("데살로니가전서")]
    [InlineData("고 1:1")]
    public void WhatIsNotThereIsNotFoundWithAReason(string reference)
    {
        var (folder, root) = Bible();
        using (folder)
        {
            var result = BibleLookup.Find(root, reference);
            Assert.False(result.Found);
            Assert.Null(result.ItemId);
            Assert.False(string.IsNullOrEmpty(result.Reason));
        }
    }

    [Fact]
    public void AnUnknownVersionInTheSettingsIsNamed()
    {
        var (folder, root) = Bible("""{ "bibleVersion": "없는역" }""");
        using (folder) Assert.Contains("없는역", BibleLookup.Find(root, "시 23").Reason);
    }

    // The Bible rows of every real list (most written by WinForms) come back character for character, when the row is one
    // passage of one version, this PC has that version and it is the one the server uses. The lists change every week: no row is named.
    [RealFilesFact(nameof(Real.RootBibles))]
    [Trait("Category", "RealChurchFiles")]
    public void TheBibleRowsOfTheRealListsRoundTrip()
    {
        var root = new DataRoot(Real.Root);
        var tools = new ReadTools(root);
        var repository = new BibleRepository();
        var rows = tools.ServiceLists().Where(l => l.Error is null).SelectMany(l => tools.ServiceListGet(l.Name).Rows).Where(r => r.Kind == "bible").ToList();
        int compared = 0;
        foreach (var row in rows)
        {
            Assert.True(BibleSelectionId.TryParse(row.ItemId[1..], out var id), row.ItemId);
            if (!id.IsSequential || id.HasRegion2 || id.Ranges.Select(r => r.Book).Distinct().Count() != 1) continue;
            // A row of a version this PC no longer has cannot be looked up in it.
            if (repository.GetVersions(Real.Root).FirstOrDefault(v => v.FileName == id.Region1FileName) is not { } version) continue;
            var (first, last) = (id.Ranges[0], id.Ranges[^1]);
            string book = repository.GetBooks(version).Single(b => b.Number == first.Book).Name;
            string end = last.EndChapter == first.StartChapter ? $"{last.EndVerse}" : $"{last.EndChapter}:{last.EndVerse}";
            var result = BibleLookup.Find(root, $"{book} {first.StartChapter}:{first.StartVerse}-{end}");
            if (result.Version != version.Name) continue;
            Assert.Equal((row.ItemId, row.Title), (result.ItemId, result.Title));
            compared++;
        }
        Assert.True(compared > 0, $"none of the {rows.Count} Bible rows could be compared");
    }
}
