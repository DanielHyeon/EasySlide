using System.Text.Json;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>service_list_get and service_list_save with the same list in the other app (a132). Both working folders, the settings
/// file of the WPF app and the on-air mark are the test's own; the profiles of this PC are never looked at.</summary>
public sealed class BothAppsListTests : IDisposable
{
    private const string Name = "01.주일예배", Relative = @"Admin\WorshipLists\Json\01.주일예배.json";
    private readonly TempFolder _folder = new();
    private readonly string _mark = @"Local\Axicultus.ShowOnAir.test-" + Guid.NewGuid().ToString("N");
    private readonly string _a, _b, _c;

    public BothAppsListTests()
    {
        (_a, _b, _c) = (_folder.File(@"자료\가.pptx", "x"), _folder.File(@"자료\나.pptx", "x"), _folder.File(@"자료\다.pptx", "x"));
        foreach (string app in new[] { DataRoot.WinForms, DataRoot.Wpf })
        {
            _folder.File(app + @"\Admin\Mcp\recipes\01.주일예배.json", """{ "editableFiles": [] }""");
            Directory.CreateDirectory(Path.Combine(_folder.Path, app, @"Admin\WorshipLists\Json"));
        }
        Settings(Path.Combine(_folder.Path, DataRoot.Wpf));
    }

    public void Dispose() => _folder.Dispose();

    private string SettingsFile => Path.Combine(_folder.Path, @"Roaming\Axicultus\settings.json");
    private void Settings(string workingFolder, string? songs = null) => _folder.File(@"Roaming\Axicultus\settings.json",
        JsonSerializer.Serialize(new { SchemaVersion = 1, General = new { WorkingFolder = workingFolder }, Data = new { AdminDatabasePath = songs ?? "" } }));

    private string File_(string app) => Path.Combine(_folder.Path, app, Relative);

    private sealed record Server(DataRoot Root, JobStore Jobs, WriteTools Tools, ReadTools Reader);

    private Server Serve(string app = DataRoot.WinForms, bool machine = true, Func<string?>? winForms = null, int wait = 300)
    {
        var root = new DataRoot(Path.Combine(_folder.Path, app), machine, app)
        {
            WpfSettingsFile = SettingsFile, WinFormsSavedFolder = winForms ?? (() => Path.Combine(_folder.Path, DataRoot.WinForms)),
            Documents = Path.Combine(_folder.Path, "Documents"), Drive = Path.Combine(_folder.Path, "drive")
        };
        var jobs = new JobStore(root, () => OnAirMark.Exists(_mark), TimeSpan.FromMilliseconds(wait));
        return new(root, jobs, new WriteTools(root, jobs, new ShrinkRefitUnavailable()), new ReadTools(root));
    }

    private static ServiceListEntry Deck(string file) => new("P1", file, "", "");
    private static ListRowInput New(string file) => new(Kind: "powerpoint", Path: file);

    // Each app's list with a header of its own, as the background picture's path differs between the two.
    private void Lists(ServiceListEntry[] served, ServiceListEntry[]? other, string app = DataRoot.WinForms)
    {
        foreach (var (name, rows) in new[] { (app, served), (app == DataRoot.Wpf ? DataRoot.WinForms : DataRoot.Wpf, other) })
        {
            File.Delete(File_(name));
            if (rows is not null) new ServiceListDocument(2, "7bc46510be87", $"21=0>51=C:\\{name}\\Images\\bg.jpg>", "notes of " + name, rows).SaveNew(File_(name));
        }
    }

    private static List<ServiceListEntry> Rows(string file) => [.. ServiceListDocument.ReadJson(File.ReadAllText(file)).Items];

    // The file's bytes before its first row's bracket: version, systemId, formatData, notes.
    private static string Head(string file) => File.ReadAllText(file) is var text ? text[..text.IndexOf("\"items\"", StringComparison.Ordinal)] : "";

    private (string, DateTime, string, DateTime) Both() =>
        (Bytes.Sha(File_(DataRoot.WinForms)), File.GetLastWriteTimeUtc(File_(DataRoot.WinForms)), Bytes.Sha(File_(DataRoot.Wpf)), File.GetLastWriteTimeUtc(File_(DataRoot.Wpf)));

    // Refused with this word, neither list touched, no job begun.
    private void Refused(Server server, string word, Action save)
    {
        var before = Both();
        Assert.Contains(word, Assert.Throws<McpException>(save).Message);
        Assert.Equal(before, Both());
        Assert.False(Directory.Exists(server.Jobs.BackupFolder));
        Assert.Empty(Directory.GetFiles(_folder.Path, "*.tmp", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(DataRoot.WinForms, DataRoot.Wpf)]
    [InlineData(DataRoot.Wpf, DataRoot.WinForms)]
    public void GetTellsOfTheSameListInTheOtherApp(string app, string otherApp)
    {
        Lists([Deck(_a), Deck(_b)], [Deck(_a), Deck(_b)], app);
        var view = Serve(app).Reader.ServiceListGet(Name);
        Assert.Equal((otherApp, File_(otherApp), ServiceListDocument.Stamp(File_(otherApp)), null), (view.OtherApp.App, view.OtherApp.Path, view.OtherApp.Stamp, view.OtherApp.Reason));
        Assert.Empty(view.OtherApp.OnlyInThisList!);
        Assert.Empty(view.OtherApp.OnlyInOtherApp!);
        Assert.Equal([_a, _b], view.Rows.Select(r => r.Path));
    }

    [Fact]
    public void GetNamesTheRowsOnlyInTheOtherAppAndARowAtAnotherPlace()
    {
        var media = Enumerable.Range(1, 3).Select(n => new ServiceListEntry("M1", $@"C:\영상\{n}.mp4", "", "")).ToArray();
        Lists([Deck(_a), Deck(_b)], [Deck(_a), media[0], media[1], Deck(_b), media[2]]);
        var other = Serve().Reader.ServiceListGet(Name).OtherApp;
        Assert.Empty(other.OnlyInThisList!);
        Assert.Equal([(1, "media", media[0].Title), (2, "media", media[1].Title), (4, "media", media[2].Title)], other.OnlyInOtherApp!.Select(r => (r.Index, r.Kind, r.Title)));

        // Another order is a difference, one row on both sides; another format is none.
        Lists([Deck(_a), Deck(_b), Deck(_c)], [Deck(_b), Deck(_a), Deck(_c) with { FormatData = "47=40>" }]);
        other = Serve().Reader.ServiceListGet(Name).OtherApp;
        Assert.Equal(Assert.Single(other.OnlyInThisList!).Path, Assert.Single(other.OnlyInOtherApp!).Path);
    }

    [Fact]
    public void GetGivesTheReasonWhenThereIsNoOtherList()
    {
        void Reason(string word, Server server)
        {
            var view = server.Reader.ServiceListGet(Name);
            Assert.Single(view.Rows);
            Assert.Null(view.OtherApp.Stamp);
            Assert.Null(view.OtherApp.OnlyInOtherApp);
            Assert.Contains(word, view.OtherApp.Reason);
        }
        Lists([Deck(_a)], null);
        Reason("has no list '01.주일예배'", Serve());
        File.WriteAllText(File_(DataRoot.Wpf), "{ cut");
        Reason("cannot be read", Serve());
        Settings(Path.Combine(_folder.Path, "없는 폴더"));
        Reason("does not exist", Serve());
        Settings(@"\\server\share");
        Reason("network", Serve());
        Settings(Path.Combine(_folder.Path, DataRoot.WinForms)); // both apps on one working folder: one list
        Reason("same list folder", Serve());
        File.WriteAllText(SettingsFile, """{ "SchemaVersion": 3 }""");
        Reason("SchemaVersion 3", Serve());
        File.WriteAllText(SettingsFile, "{ cut");
        Reason("is not known", Serve());
        File.Delete(SettingsFile);
        Reason("has not started", Serve());

        // The other way round: Axicultuss saved no folder, and the one its fallback gives is the WPF app's own.
        Directory.CreateDirectory(Path.Combine(_folder.Path, @"drive\Axicultus"));
        Settings(Path.Combine(_folder.Path, DataRoot.Wpf));
        Lists([Deck(_a)], [Deck(_a)], DataRoot.Wpf);
        Reason("is not known", Serve(DataRoot.Wpf, winForms: () => null));
    }

    // With --data-root the other app's folder is not even resolved, and only the one list is saved, as before.
    [Fact]
    public void AServerWithDataRootNeverLooksForTheOtherApp()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        string other = Bytes.Sha(File_(DataRoot.Wpf));
        using (new FileStream(File_(DataRoot.Wpf), FileMode.Open, FileAccess.Read, FileShare.None)) // (reading it would fail, and be told)
        using (new FileStream(SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var server = Serve(machine: false, winForms: () => throw new InvalidOperationException("looked for"));
            var view = server.Reader.ServiceListGet(Name);
            Assert.Null(view.OtherApp.Path);
            Assert.Contains("--data-root", view.OtherApp.Reason);
            var saved = server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)]);
            Assert.False(saved.OtherApp.Saved);
            Assert.Contains("--data-root", saved.OtherApp.Reason);
        }
        Assert.Equal([Deck(_c)], Rows(File_(DataRoot.WinForms)));
        Assert.Equal(other, Bytes.Sha(File_(DataRoot.Wpf)));
    }

    [Theory]
    [InlineData(DataRoot.WinForms, DataRoot.Wpf)]
    [InlineData(DataRoot.Wpf, DataRoot.WinForms)]
    public void SaveWritesTheRowsIntoBothListsAndRestoreBringsBothBack(string app, string otherApp)
    {
        Lists([Deck(_a), Deck(_b)], [Deck(_a), new("M1", @"C:\영상\1.mp4", "", "47=40>")], app);
        string first = Bytes.Sha(File_(app)), second = Bytes.Sha(File_(otherApp)), head = Head(File_(otherApp)), ownHead = Head(File_(app));
        var server = Serve(app);
        var view = server.Reader.ServiceListGet(Name);
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0), New(_c)], otherStamp: view.OtherApp.Stamp);

        Assert.Equal([Deck(_a), Deck(_c)], Rows(File_(app)));
        Assert.Equal([Deck(_a), Deck(_c)], Rows(File_(otherApp)));
        Assert.Equal(head, Head(File_(otherApp)));
        Assert.Contains(otherApp, head); // its own path, not the served list's
        Assert.Equal(ownHead, Head(File_(app)));
        Assert.Equal(ServiceListDocument.Stamp(File_(app)), saved.Stamp);
        Assert.Equal(new OtherAppSave(otherApp, true, File_(otherApp), ServiceListDocument.Stamp(File_(otherApp)), null), saved.OtherApp);

        // The other app was not asked for a job of its own; this one holds both files.
        Assert.False(Directory.Exists(Path.Combine(_folder.Path, otherApp, @"Admin\Mcp\backup")));
        var restored = server.Tools.BackupRestore(saved.Job!);
        Assert.Equal(2, restored.Restored.Count);
        Assert.Null(restored.Note);
        Assert.Equal((first, second), (Bytes.Sha(File_(app)), Bytes.Sha(File_(otherApp))));
    }

    private static List<string> RawRows(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        return [.. document.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetRawText())];
    }

    // Each app's list has its own format for a row: the other list's row stays its own, byte for byte, at whatever place it was.
    [Fact]
    public void ARowTheOtherListHasKeepsItsOwnFormatWhereverItStands()
    {
        using var future = JsonDocument.Parse("{ \"level\": 3 }");
        var song = new ServiceListEntry("D5", "부르심", "복음성가", "");
        var formatted = song with { FormatData = "47=40>48=30>21=1>", DisabledFormatData = "22=1>", Extensions = new() { ["futureField"] = future.RootElement.Clone() } };
        // (no song database anywhere: the song is that list's own row, so nothing is looked up)
        Lists([song with { FormatData = "47=99>" }, Deck(_a) with { FormatData = "47=11>" }, Deck(_b)], [Deck(_b) with { FormatData = "47=22>" }, formatted]);
        var before = RawRows(File_(DataRoot.Wpf));
        string head = Head(File_(DataRoot.Wpf));
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0), new(Keep: 1), New(_b), New(_c)], otherStamp: view.OtherApp.Stamp);

        var after = RawRows(File_(DataRoot.Wpf));
        Assert.Equal([before[1], before[0]], [after[0], after[2]]);
        Assert.Contains("futureField", after[0]);
        Assert.Equal(head, Head(File_(DataRoot.Wpf)));
        Assert.Null(saved.OtherApp.Note);
        // New there: as the server writes a new row, without the format the row has in the served list.
        Assert.Equal([Deck(_a), Deck(_c)], new[] { 1, 3 }.Select(i => Rows(File_(DataRoot.Wpf))[i]));
        Assert.Equal(["47=99>", "47=11>", "", ""], Rows(File_(DataRoot.WinForms)).Select(r => r.FormatData));
    }

    [Fact]
    public void TwoEqualRowsAreTakenOneToOne()
    {
        ServiceListEntry first = Deck(_a) with { FormatData = "47=1>" }, second = Deck(_a) with { FormatData = "47=2>" };
        Lists([Deck(_b)], [first, Deck(_c), second]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        server.Tools.ServiceListSave(Name, view.Stamp, [New(_a), New(_a), New(_a)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal([first, second, Deck(_a)], Rows(File_(DataRoot.Wpf)));
    }

    // A media row's given options go into both lists; the text of a typed notice too, which is in no file.
    [Fact]
    public void ANewMediaRowsOptionsAndATypedNoticesTextGoIntoBothLists()
    {
        string clip = _folder.File(@"자료\영상.mp4", "x");
        var notice = new ServiceListEntry("T", "안내", "", "47=40>") { Text = "예배 후 모임" };
        Lists([notice], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0), new(Kind: "media", Path: clip, Volume: 30)], otherStamp: view.OtherApp.Stamp);
        var rows = Rows(File_(DataRoot.Wpf));
        Assert.Equal(notice with { FormatData = "" }, rows[0]);
        Assert.NotEqual("", rows[1].FormatData);
        Assert.Equal(Rows(File_(DataRoot.WinForms))[1], rows[1]);
    }

    // One list in the older file format beside one in the current form, both ways round: no file is mixed, every row keeps its values.
    [Theory]
    [InlineData(DataRoot.WinForms, DataRoot.Wpf)]
    [InlineData(DataRoot.Wpf, DataRoot.WinForms)]
    public void AnOlderListBesideACurrentOneIsWrittenInTheCurrentForm(string current, string older)
    {
        Lists([Deck(_a), Deck(_b) with { FormatData = "47=7>" }], [Deck(_a), Deck(_b) with { FormatData = "47=7>" }]);
        File.WriteAllText(File_(older), JsonSerializer.Serialize(new { version = 1, systemId = "x", formatData = "21=0>47=40>", notes = "n",
            items = new[] { new { itemId = "P1", title = _a, folder = "", formatData = "47=40>48=30>" }, new { itemId = "P1", title = _b, folder = "", formatData = "47=5" } } }));
        foreach (string served in new[] { current, older })
        {
            string text = File.ReadAllText(File_(older)), beside = File.ReadAllText(File_(current));
            var server = Serve(served);
            var view = server.Reader.ServiceListGet(Name);
            Assert.Empty(view.OtherApp.OnlyInOtherApp!);
            var saved = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0), New(_c)], otherStamp: view.OtherApp.Stamp);
            Assert.Contains("version 1", served == older ? saved.Note : saved.OtherApp.Note);
            Assert.DoesNotContain("version 1", (served == older ? saved.OtherApp.Note : saved.Note) ?? "");
            var after = ServiceListDocument.ReadJson(File.ReadAllText(File_(older)));
            Assert.Equal((2, "x", "21=0>47=40>", "n"), (after.Version, after.SystemId, after.FormatData, after.Notes));
            Assert.Equal([Deck(_a) with { FormatData = "47=40>48=30>" }, Deck(_c)], after.Items);
            Assert.Equal([Deck(_a), Deck(_c)], Rows(File_(current)));
            File.WriteAllText(File_(older), text);
            File.WriteAllText(File_(current), beside);
        }
    }

    // What the operator met on 2026-12-27: the served list is right already and the other app still has last week's.
    [Fact]
    public void ASaveThatChangesOnlyTheOtherListWritesOnlyThatOne()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        var served = (Bytes.Sha(File_(DataRoot.WinForms)), File.GetLastWriteTimeUtc(File_(DataRoot.WinForms)));
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal(served, (Bytes.Sha(File_(DataRoot.WinForms)), File.GetLastWriteTimeUtc(File_(DataRoot.WinForms))));
        Assert.Equal((view.Stamp, true), (saved.Stamp, saved.OtherApp.Saved));
        Assert.Contains("only Axicultus was behind", saved.Note);
        Assert.Equal([Deck(_a)], Rows(File_(DataRoot.Wpf)));
        Assert.Equal([File_(DataRoot.Wpf)], server.Tools.BackupRestore(saved.Job!).Restored);
        Assert.Equal([Deck(_b)], Rows(File_(DataRoot.Wpf)));

        // Both are like this: nothing is written.
        Lists([Deck(_a)], [Deck(_a)]);
        view = server.Reader.ServiceListGet(Name);
        var before = Both();
        saved = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal((null, false, view.OtherApp.Stamp), (saved.Job, saved.OtherApp.Saved, saved.OtherApp.Stamp));
        Assert.Contains("already like this", saved.OtherApp.Reason);
        Assert.Equal(before, Both());
    }

    [Fact]
    public void AListTheOtherAppDoesNotHaveIsNotMade()
    {
        Lists([Deck(_a)], null);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        // A stamp of a list that is gone: something changed since it was read.
        Assert.Contains("no such list now", Assert.Throws<McpException>(() => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.Stamp)).Message);
        Assert.Equal([Deck(_a)], Rows(File_(DataRoot.WinForms)));

        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)]);
        Assert.Equal([Deck(_c)], Rows(File_(DataRoot.WinForms)));
        Assert.False(saved.OtherApp.Saved);
        Assert.Contains("has no list", saved.OtherApp.Reason);
        Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(File_(DataRoot.Wpf))!));
    }

    [Fact]
    public void WithoutTheStampOfTheOtherListAsItIsNowNothingIsWritten()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        Refused(server, "give otherStamp", () => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)]));
        Refused(server, "give otherStamp", () => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: " "));
        Refused(server, "otherStamp differs", () => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.Stamp));
        Refused(server, "takes only", () => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp, otherApp: "Axicultus"));

        // The operator saved the list in the other app after it was read.
        new ServiceListDocument(2, "7bc46510be87", null, null, [Deck(_b), Deck(_a)]).Save(File_(DataRoot.Wpf));
        Refused(server, "otherStamp differs", () => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp));

        // A list that is there and cannot be read is not passed over as one that is not there.
        File.WriteAllText(File_(DataRoot.Wpf), "{ cut");
        Refused(server, "cannot be read", () => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)]));
    }

    [Fact]
    public void SkipSavesTheServedListOnly()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        string other = Bytes.Sha(File_(DataRoot.Wpf));
        var server = Serve();
        var saved = server.Tools.ServiceListSave(Name, server.Reader.ServiceListGet(Name).Stamp, [New(_c)], otherApp: "skip");
        Assert.Equal([Deck(_c)], Rows(File_(DataRoot.WinForms)));
        Assert.Equal(other, Bytes.Sha(File_(DataRoot.Wpf)));
        Assert.Equal((DataRoot.Wpf, false), (saved.OtherApp.App, saved.OtherApp.Saved));
        Assert.Contains("Skipped", saved.OtherApp.Reason);
    }

    [Fact]
    public void OnAirNeitherListIsWritten()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        using (OnAirMark.Hold(_mark))
            Refused(server, "on air", () => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp));
    }

    private void Songs(string relative, params string[] songs) => Sqlite.Run(Path.Combine(_folder.Path, relative),
        ["create table FOLDER (FolderNo integer primary key, Name text)", "create table SONG (SONGID integer primary key, TITLE_1 text, LYRICS text, FOLDERNO integer, SONG_NUMBER integer)",
            "insert into FOLDER values (1, '찬송가'), (2, '복음성가')", .. songs.Select(s => $"insert into SONG values ({s})")]);

    // Kept rows count too: the other list gets every row.
    [Fact]
    public void ASongThatIsAnotherOneInTheOtherAppIsRefused()
    {
        var song = new ServiceListEntry("D5", "부르심", "복음성가", "");
        Lists([song, Deck(_a)], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        void Save(params ListRowInput[] rows) => server.Tools.ServiceListSave(Name, view.Stamp, rows, otherStamp: view.OtherApp.Stamp);
        Refused(server, "no song 5", () => Save(new(Keep: 0), New(_c))); // no database there
        Songs(@"Axicultuss\Admin\Database\AxicultusDb.db", "5, '부르심', '', 2, 0", "6, '다른 폴더', '', 1, 0", "7, '여기만', '', 1, 0");
        Songs(@"Axicultus\Admin\Database\AxicultusDb.db", "5, '다른 곡', '', 2, 0", "6, '다른 폴더', '', 2, 0");
        Refused(server, "Row 1 ('부르심'): song 5 is '부르심' (복음성가) here and '다른 곡' (복음성가)", () => Save(New(_c), new(Keep: 0)));
        Refused(server, "'다른 폴더' (찬송가) here and '다른 폴더' (복음성가)", () => Save(new ListRowInput(Kind: "song", SongId: 6)));
        Refused(server, "no song 7", () => Save(new ListRowInput(Kind: "song", SongId: 7)));

        // A song this app lacks is held against the row's own title.
        Lists([new("D8", "없는 곡", "찬송가", ""), Deck(_a)], [Deck(_b)]);
        Sqlite.Run(Path.Combine(_folder.Path, @"Axicultus\Admin\Database\AxicultusDb.db"), "insert into SONG values (8, '다른 곡', '', 1, 0)");
        view = server.Reader.ServiceListGet(Name);
        Refused(server, "song 8 is '없는 곡' (찬송가) here and '다른 곡' (찬송가)", () => Save(new ListRowInput(Keep: 0)));
        Lists([song, Deck(_a)], [Deck(_b)]);
        view = server.Reader.ServiceListGet(Name);

        // The database the other app uses is the one of its settings; the same file, and the same song in another file, are fine.
        Songs(@"다른 곳\Songs.db", "5, '부르심', '', 2, 0");
        Settings(Path.Combine(_folder.Path, DataRoot.Wpf), Path.Combine(_folder.Path, @"다른 곳\Songs.db"));
        Save(new(Keep: 0), New(_c));
        Assert.Equal([song, Deck(_c)], Rows(File_(DataRoot.Wpf)));
    }

    [Fact]
    public void APassageThatIsNotTheSameInTheOtherAppIsRefused()
    {
        const string passage = "B0;개역개정-20131025.db;;52;5;8;5;11;";
        void Bible(string app, string? sql = null)
        {
            using var made = new TempFolder();
            BibleLookupTests.WriteBible(made);
            foreach (string file in new[] { @"Admin\Database\EsBiblesList.db", @"HolyBibles\개역개정-20131025.db" })
            {
                string to = _folder.File(Path.Combine(app, file));
                System.Data.SQLite.SQLiteConnection.ClearAllPools();
                File.Copy(Path.Combine(made.Path, file), to, overwrite: true);
            }
            if (sql is not null) Sqlite.Run(Path.Combine(_folder.Path, app, sql.Contains("Biblefolder") ? @"Admin\Database\EsBiblesList.db" : @"HolyBibles\개역개정-20131025.db"), sql);
        }
        Bible(DataRoot.WinForms);
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        void Save() => server.Tools.ServiceListSave(Name, view.Stamp, [new(Kind: "bible", Reference: "살전 5:8-11")], otherStamp: view.OtherApp.Stamp);
        Refused(server, "Row 0 ('데살로니가전서 5:8-11 (개역개정)'): the Bible 개역개정-20131025.db is not among", Save);
        Bible(DataRoot.Wpf, "update Biblefolder set DISPLAYORDER = -1 where FILENAME like '개역%'"); // removed in that app
        Refused(server, "is not among", Save);
        Bible(DataRoot.Wpf, "update Bible set bibletext = '다른 글' where book = 52 and verse = 9");
        Refused(server, "verses are not the same", Save);
        Bible(DataRoot.Wpf);
        // The second Bible of a passage shown in two.
        Lists([new("B0;개역개정-20131025.db;둘째.db;52;5;8;5;11;", "두 성경", "", "")], [Deck(_b)]);
        view = server.Reader.ServiceListGet(Name);
        Refused(server, "the Bible 둘째.db is not among", () => server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0)], otherStamp: view.OtherApp.Stamp));

        Lists([Deck(_a)], [Deck(_b)]);
        view = server.Reader.ServiceListGet(Name);
        Save();
        Assert.Equal(passage, Assert.Single(Rows(File_(DataRoot.Wpf))).ItemId);
    }

    // As the served list's own: an older file is written in the current form with the same values, a field that would be lost is refused.
    [Fact]
    public void AnOlderListOfTheOtherAppIsWrittenInTheCurrentFormAndAnUnknownFieldIsRefused()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        File.WriteAllText(File_(DataRoot.Wpf), """{"version":2,"systemId":"x","formatData":{},"notes":null,"items":[],"futureHeader":{"a":1}}""");
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        Refused(server, "'futureHeader'", () => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp));

        File.WriteAllText(File_(DataRoot.Wpf), """{"version":1,"systemId":"x","formatData":"21=0>47=40>","notes":"n","items":[]}""");
        view = server.Reader.ServiceListGet(Name);
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp);
        Assert.Contains("version 1", saved.OtherApp.Note);
        var after = ServiceListDocument.ReadJson(File.ReadAllText(File_(DataRoot.Wpf)));
        Assert.Equal((2, "x", "21=0>47=40>", "n"), (after.Version, after.SystemId, after.FormatData, after.Notes));
        Assert.Equal([Deck(_c)], after.Items);
    }

    [Fact]
    public void AnOtherListThatIsHeldOpenOrReadOnlyRefusesBoth()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        void Save() => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp);
        using (new FileStream(File_(DataRoot.Wpf), FileMode.Open, FileAccess.Read, FileShare.Read)) Refused(server, "open in another program", Save);
        File.SetAttributes(File_(DataRoot.Wpf), FileAttributes.ReadOnly);
        try { Refused(server, "cannot be written", Save); }
        finally { File.SetAttributes(File_(DataRoot.Wpf), FileAttributes.Normal); }

        // The other app's own server is changing the file.
        var its = Serve(DataRoot.Wpf);
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var thread = new Thread(() => its.Jobs.Run("service_list_save", null, Name, () => { its.Jobs.HoldFile(File_(DataRoot.Wpf)); held.Set(); release.Wait(); return 0; }));
        thread.Start();
        try
        {
            held.Wait();
            Refused(server, "Another Axicultus.Mcp server", Save);
        }
        finally { release.Set(); thread.Join(); }
    }

    // Between the check and the write: the served list is saved, the other stays as the operator left it, and the answer says so.
    [Fact]
    public void AnOtherListChangedDuringTheSaveIsLeftAndTold()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        string changed = "";
        server.Jobs.BeforeReplace = path =>
        {
            if (path != File_(DataRoot.Wpf)) return;
            new ServiceListDocument(2, "x", null, null, [Deck(_b), Deck(_a)]).Save(path);
            changed = Bytes.Sha(path);
        };
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal([Deck(_c)], Rows(File_(DataRoot.WinForms)));
        Assert.Equal((false, null), (saved.OtherApp.Saved, saved.OtherApp.Stamp));
        Assert.Contains("changed by another program", saved.OtherApp.Reason);
        Assert.Equal(changed, Bytes.Sha(File_(DataRoot.Wpf)));
        Assert.Equal([File_(DataRoot.WinForms)], server.Tools.Backups().First().Files.Select(f => f.Path));

        // A served list that cannot be written ends the save before the other one is touched.
        server.Jobs.BeforeReplace = null;
        view = server.Reader.ServiceListGet(Name);
        using (new FileStream(File_(DataRoot.WinForms), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<McpException>(() => server.Tools.ServiceListSave(Name, view.Stamp, [New(_a)], otherStamp: view.OtherApp.Stamp));
        Assert.Equal(changed, Bytes.Sha(File_(DataRoot.Wpf)));
    }

    // The apps title a typed notice by its first line, so last week's has the same title: other words are another row.
    [Fact]
    public void ANoticeWithOtherWordsIsAnotherRow()
    {
        ServiceListEntry Notice(string text, string format = "") => new("T1", "공지사항", "", format) { Text = text };
        Lists([Notice("공지사항\n이번 주")], [Notice("공지사항\n지난 주", "47=40>")]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        Assert.Equal("공지사항\n이번 주", Assert.Single(view.OtherApp.OnlyInThisList!).Text);
        Assert.Equal("공지사항\n지난 주", Assert.Single(view.OtherApp.OnlyInOtherApp!).Text);
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0)], otherStamp: view.OtherApp.Stamp);
        Assert.True(saved.OtherApp.Saved);
        Assert.Equal([Notice("공지사항\n이번 주")], Rows(File_(DataRoot.Wpf)));

        // The same words are the same row, whatever its format and however its lines end.
        Lists([Notice("공지사항\n이번 주")], [Notice("공지사항\r\n이번 주", "47=40>")]);
        view = server.Reader.ServiceListGet(Name);
        Assert.Empty(view.OtherApp.OnlyInOtherApp!);
        Assert.Contains("already like this", server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0)], otherStamp: view.OtherApp.Stamp).OtherApp.Reason);
    }

    private void Header(string app, string format)
    {
        var list = ServiceListDocument.ReadJson(File.ReadAllText(File_(app)));
        (list with { FormatData = format }).Save(File_(app));
    }

    private static IEnumerable<string> Told(IReadOnlyList<MediaRowDifference>? media) => (media ?? []).Select(m => $"{m.Index}/{m.OtherIndex} {string.Join("; ", m.Differs)}");

    // Written for the other list: its own settings below the row's options, never the served list's.
    [Fact]
    public void AMediaRowThatIsNewThereCarriesItsOwnOptionsOverThatListsSettings()
    {
        string clip = _folder.File(@"자료\영상.mp4", "x"), sound = _folder.File(@"자료\소리.mp3", "x"), plain = _folder.File(@"자료\그냥.mp4", "x");
        Lists([new("M1", clip, "", "47=40>54=1>")], [Deck(_b)]);
        Header(DataRoot.WinForms, "52=70>54=2>");
        Header(DataRoot.Wpf, @"52=40>53=10>54=5>56=\\.\DISPLAY3>");
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        Assert.Null(view.OtherApp.MediaDiffers);
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0), new(Kind: "media", Path: sound, Volume: 30), new(Kind: "media", Path: plain)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal(["47=40>54=1>", "52=30>54=2>", ""], Rows(File_(DataRoot.WinForms)).Select(r => r.FormatData));
        Assert.Equal([@"52=40>53=10>54=5>56=\\.\DISPLAY3>", @"52=30>53=10>54=5>56=\\.\DISPLAY3>", ""], Rows(File_(DataRoot.Wpf)).Select(r => r.FormatData));
        // What the two lists' own settings still make different is told, by the save and by the next reading.
        string[] told = ["0/0 volume 70 here, 40 in Axicultus", "1/1 repeat true here, false in Axicultus; mute false here, true in Axicultus",
            "2/2 volume 70 here, 40 in Axicultus; repeat true here, false in Axicultus; mute false here, true in Axicultus"];
        Assert.Equal(told, Told(saved.OtherApp.MediaDiffers));
        Assert.Equal(told, Told(server.Reader.ServiceListGet(Name).OtherApp.MediaDiffers));
    }

    [Fact]
    public void GivenMediaOptionsAreLaidOnTheRowTheOtherListHas()
    {
        string clip = _folder.File(@"자료\영상.mp4", "x");
        using var future = JsonDocument.Parse("3");
        var own = new ServiceListEntry("M1", clip, "", "47=40>52=20>53=5>54=6>") { Extensions = new() { ["futureField"] = future.RootElement.Clone() } };
        Lists([Deck(_a)], [Deck(_a), own]);
        string head = Head(File_(DataRoot.Wpf));
        var server = Serve();
        ListSaveResult Save(params ListRowInput[] rows)
        {
            var view = server.Reader.ServiceListGet(Name);
            return server.Tools.ServiceListSave(Name, view.Stamp, rows, otherStamp: view.OtherApp.Stamp);
        }
        var saved = Save(new(Keep: 0), new(Kind: "media", Path: clip, Volume: 20, Mute: true));
        Assert.True(saved.OtherApp.Saved);
        var row = Rows(File_(DataRoot.Wpf))[1];
        Assert.Equal(("47=40>52=20>53=5>54=7>", 3), (row.FormatData, row.Extensions!["futureField"].GetInt32()));
        Assert.Equal(head, Head(File_(DataRoot.Wpf)));
        Assert.Equal(["1/1 repeat false here, true in Axicultus"], Told(saved.OtherApp.MediaDiffers)); // (not given: its own stays)

        // The same options once more: that row has them, nothing is written there.
        string before = Bytes.Sha(File_(DataRoot.Wpf));
        saved = Save(new(Keep: 0), new(Kind: "media", Path: clip, Volume: 20, Mute: true));
        Assert.False(saved.OtherApp.Saved);
        Assert.Equal(before, Bytes.Sha(File_(DataRoot.Wpf)));

        // A row there without options of its own: below the given one it has that list's settings, as a new row has.
        Lists([Deck(_a)], [new("M1", clip, "", "47=40>")]);
        Header(DataRoot.Wpf, "52=40>54=6>");
        saved = Save(new ListRowInput(Kind: "media", Path: clip, Mute: true));
        Assert.Equal("47=40>52=40>54=7>", Assert.Single(Rows(File_(DataRoot.Wpf))).FormatData);

        // A row there with a volume only: the flags it does not have are that list's below the given one (Axicultus since a123).
        Lists([Deck(_a)], [new("M1", clip, "", "52=60>")]);
        Header(DataRoot.Wpf, "54=5>");
        saved = Save(new ListRowInput(Kind: "media", Path: clip, Repeat: true));
        Assert.Equal("52=60>54=7>", Assert.Single(Rows(File_(DataRoot.Wpf))).FormatData);

        // Axicultuss takes what a row does not have from the list, whatever else the row has.
        Lists([Deck(_a)], [new("M1", clip, "", "52=20>")], DataRoot.Wpf);
        Header(DataRoot.WinForms, "52=40>54=2>");
        server = Serve(DataRoot.Wpf);
        Save(new ListRowInput(Kind: "media", Path: clip, Mute: true));
        Assert.Equal("52=20>54=3>", Assert.Single(Rows(File_(DataRoot.WinForms))).FormatData);
    }

    [Fact]
    public void AMediaRowWithOtherOptionsThereIsToldAndNeverCalledTheSame()
    {
        var clip = new ServiceListEntry("M1", @"C:\영상\1.mp4", "", "");
        Lists([Deck(_a), clip with { FormatData = "54=1>" }], [clip with { FormatData = "52=15>54=4>" }, Deck(_a)]);
        var server = Serve();
        string[] differs = ["volume 50 here, 15 in Axicultus; mute true here, false in Axicultus"];
        Assert.Equal(["1/0 " + differs[0]], Told(server.Reader.ServiceListGet(Name).OtherApp.MediaDiffers));

        Lists([Deck(_a), clip with { FormatData = "54=1>" }], [Deck(_a), clip with { FormatData = "52=15>54=4>" }]);
        var view = server.Reader.ServiceListGet(Name);
        var before = Both();
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0), new(Keep: 1)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal(["1/1 " + differs[0]], Told(saved.OtherApp.MediaDiffers));
        Assert.DoesNotContain("already like this", saved.OtherApp.Reason);
        Assert.Equal(before, Both());

        // An option of the row where the other app goes by a setting of its own the server does not read: told too.
        Lists([clip with { FormatData = "52=30>" }], [clip]);
        Assert.Equal(["0/0 volume 30 here, the app's own setting in Axicultus"], Told(server.Reader.ServiceListGet(Name).OtherApp.MediaDiffers));
        // Axicultus takes the flags a row does not have from its list (a123): rows that play the same are not told,
        Lists([clip with { FormatData = "54=1>" }], [clip with { FormatData = "52=50>" }]);
        Header(DataRoot.Wpf, "54=5>");
        Assert.Null(server.Reader.ServiceListGet(Name).OtherApp.MediaDiffers);
        // and a flag of that list that makes them play differently is.
        Header(DataRoot.Wpf, "54=6>");
        Assert.Equal(["0/0 repeat false here, true in Axicultus; mute true here, false in Axicultus"],
            Told(server.Reader.ServiceListGet(Name).OtherApp.MediaDiffers));
        // The same row in two lists whose own flags differ plays differently too.
        Lists([clip with { FormatData = "52=60>" }], [clip with { FormatData = "52=60>" }]);
        Header(DataRoot.Wpf, "54=5>");
        Assert.Equal(["0/0 mute false here, true in Axicultus"], Told(server.Reader.ServiceListGet(Name).OtherApp.MediaDiffers));
        // Neither row nor list says anything there and nothing is the row's own here: no difference is claimed.
        Lists([clip], [clip]);
        Assert.Null(server.Reader.ServiceListGet(Name).OtherApp.MediaDiffers);
    }

    // The path is the same file in any letter case; the other list keeps its row as it spells it.
    [Fact]
    public void TheSameFileInOtherLettersIsTheSameRow()
    {
        var own = Deck(_b.ToUpperInvariant()) with { FormatData = "47=40>" };
        Lists([Deck(_a)], [own, new("D5", "Song", "", "47=1>")]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        server.Tools.ServiceListSave(Name, view.Stamp, [New(_b)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal([own], Rows(File_(DataRoot.Wpf)));
        Assert.Empty(server.Reader.ServiceListGet(Name).OtherApp.OnlyInOtherApp!);

        // Only a file's path: a song of another title is another row.
        Lists([new("D5", "Song", "", "")], [new("D5", "SONG", "", "")]);
        Assert.Single(server.Reader.ServiceListGet(Name).OtherApp.OnlyInOtherApp!);
    }

    // An info screen and a Word document are files as well.
    [Theory]
    [InlineData("I1", @"C:\글\Screen.esi")]
    [InlineData("W1", @"C:\글\Words.docx")]
    public void AnInfoScreenOrWordFileInOtherLettersIsTheSameRow(string itemId, string file)
    {
        var own = new ServiceListEntry(itemId, file.ToUpperInvariant(), "", "47=40>");
        Lists([new(itemId, file, "", "")], [own, Deck(_a)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        Assert.Empty(view.OtherApp.OnlyInThisList!);
        server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal([own], Rows(File_(DataRoot.Wpf)));
    }

    // Neither list has playback flags: each app's own way with widescreen goes into its list (Axicultus on, Axicultuss off).
    [Theory]
    [InlineData(DataRoot.WinForms, "54=1>", "54=5>")]
    [InlineData(DataRoot.Wpf, "54=5>", "54=1>")]
    public void AMutedRowIsWidescreenAsEachAppPlaysIt(string app, string here, string there)
    {
        string clip = _folder.File(@"자료\영상.mp4", "x"), other = app == DataRoot.Wpf ? DataRoot.WinForms : DataRoot.Wpf;
        Lists([Deck(_a)], [Deck(_a)], app);
        var server = Serve(app);
        var view = server.Reader.ServiceListGet(Name);
        server.Tools.ServiceListSave(Name, view.Stamp, [new(Kind: "media", Path: clip, Mute: true)], otherStamp: view.OtherApp.Stamp);
        Assert.Equal((here, there), (Rows(File_(app))[0].FormatData, Rows(File_(other))[0].FormatData));
    }

    // An option switches the row's format on, so the look that was switched off there is not used any more: told.
    [Fact]
    public void AnOptionLaidOnARowWhoseFormatIsSwitchedOffIsTold()
    {
        string clip = _folder.File(@"자료\영상.mp4", "x");
        Lists([Deck(_a)], [new("M1", clip, "", "") { DisabledFormatData = "47=40>52=20>" }]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [New(_a), new(Kind: "media", Path: clip, Mute: true)], otherStamp: view.OtherApp.Stamp);
        Assert.Contains("Row 1: ", saved.OtherApp.Note);
        var row = Rows(File_(DataRoot.Wpf))[1];
        Assert.Equal(("54=5>", "47=40>52=20>"), (row.FormatData, row.DisabledFormatData));
    }

    [Fact]
    public void AFolderOfAnEarlierInstallIsNotTakenForAnAppThatNeverStarted()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        File.Delete(SettingsFile);
        string older = Path.Combine(_folder.Path, @"drive\EasiSlides", Relative);
        Directory.CreateDirectory(Path.GetDirectoryName(older)!);
        new ServiceListDocument(2, "x", null, null, [Deck(_b)]).SaveNew(older);
        var other = Serve(winForms: () => null).Reader.ServiceListGet(Name).OtherApp;
        Assert.Equal((null, null), (other.Path, other.Stamp));
        Assert.Contains("is not known: it has not started", other.Reason);
    }

    // Only more rows at its end, or only another order: the other list follows all the same.
    [Fact]
    public void AnOtherListWithRowsToSpareOrInAnotherOrderIsWritten()
    {
        foreach (var there in new ServiceListEntry[][] { [Deck(_a), Deck(_b), Deck(_c)], [Deck(_b), Deck(_a)] })
        {
            Lists([Deck(_a), Deck(_b)], there);
            var server = Serve();
            var view = server.Reader.ServiceListGet(Name);
            Assert.True(server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0), new(Keep: 1)], otherStamp: view.OtherApp.Stamp).OtherApp.Saved);
            Assert.Equal([Deck(_a), Deck(_b)], Rows(File_(DataRoot.Wpf)));
        }
    }

    // What a job did not write it does not hold: a restore of it would undo somebody else's work.
    [Fact]
    public void AJobHoldsNoListItsSaveDidNotWrite()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        var view = server.Reader.ServiceListGet(Name);
        void Save(string? job = null) => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], job, view.OtherApp.Stamp);
        // Held open before the save: refused before any backup.
        using (new FileStream(File_(DataRoot.WinForms), FileMode.Open, FileAccess.Read, FileShare.Read)) Refused(server, "open in another program", () => Save());

        // Held open only at the write: the backups are taken by then, and go again.
        FileStream? held = null;
        server.Jobs.BeforeReplace = path => { if (path == File_(DataRoot.WinForms)) held = new(path, FileMode.Open, FileAccess.Read, FileShare.Read); };
        var before = Both();
        using (held) Assert.Throws<McpException>(() => Save());
        held!.Dispose();
        Assert.Equal(before, Both());
        Assert.Empty(Directory.GetFileSystemEntries(server.Jobs.BackupFolder));

        // In a job that wrote the served list before: that backup stays as it was, and the other list is not in it.
        server.Jobs.BeforeReplace = null;
        string job = server.Tools.ServiceListSave(Name, view.Stamp, [New(_b)], otherApp: "skip").Job!;
        string[] Kept() => [.. Directory.GetFiles(server.Jobs.BackupFolder, "*", SearchOption.AllDirectories).Order().Select(f => f + Bytes.Sha(f))];
        var kept = Kept();
        view = server.Reader.ServiceListGet(Name);
        server.Jobs.BeforeReplace = path => { if (path == File_(DataRoot.WinForms)) held = new(path, FileMode.Open, FileAccess.Read, FileShare.Read); };
        Assert.Throws<McpException>(() => Save(job));
        held.Dispose();
        server.Jobs.BeforeReplace = null;
        Assert.Equal(kept.Length, Kept().Length);
        Assert.Equal(kept.Where(k => !k.Contains("manifest")), Kept().Where(k => !k.Contains("manifest")));
        new ServiceListDocument(2, "x", null, null, [Deck(_b), Deck(_a)]).Save(File_(DataRoot.Wpf)); // the operator's own work there
        var restored = server.Tools.BackupRestore(job);
        Assert.Equal([File_(DataRoot.WinForms)], restored.Restored);
        Assert.Null(restored.Note);
        Assert.Equal([Deck(_a)], Rows(File_(DataRoot.WinForms)));
        Assert.Equal([Deck(_b), Deck(_a)], Rows(File_(DataRoot.Wpf)));
    }

    // The second write fails with an ordinary error: the first list is saved, so it is told in the answer, and the job holds the first one only.
    [Fact]
    public void AnOtherListThatCannotBeWrittenAtTheEndIsTold()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        FileStream? held = null;
        server.Jobs.BeforeReplace = path => { if (path == File_(DataRoot.Wpf)) held = new(path, FileMode.Open, FileAccess.Read, FileShare.Read); };
        var view = server.Reader.ServiceListGet(Name);
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp);
        held!.Dispose();
        Assert.Equal((false, null), (saved.OtherApp.Saved, saved.OtherApp.Stamp));
        Assert.Contains("could not be written", saved.OtherApp.Reason);
        Assert.Contains("Axicultuss is saved", saved.OtherApp.Reason);
        Assert.Equal([Deck(_b)], Rows(File_(DataRoot.Wpf)));

        // Only the other list was to be written: nothing was, so there is no job.
        view = server.Reader.ServiceListGet(Name);
        var last = server.Tools.ServiceListSave(Name, view.Stamp, [new(Keep: 0)], otherStamp: view.OtherApp.Stamp);
        held!.Dispose();
        Assert.Equal((null, false), (last.Job, last.OtherApp.Saved));
        Assert.Single(Directory.GetDirectories(server.Jobs.BackupFolder));

        server.Jobs.BeforeReplace = null;
        Assert.Equal([File_(DataRoot.WinForms)], server.Tools.BackupRestore(saved.Job!).Restored);
    }

    // The job cannot be put right either: the answer still comes, and a restore names the list and keeps its newer version.
    [Fact]
    public void AnEntryThatCannotBeTakenOutOfTheJobDoesNotLoseTheAnswer()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        var server = Serve();
        FileStream? held = null, manifest = null;
        server.Jobs.BeforeReplace = path =>
        {
            if (path != File_(DataRoot.Wpf)) return;
            held = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            manifest = new(Directory.GetFiles(server.Jobs.BackupFolder, "manifest.json", SearchOption.AllDirectories).Single(), FileMode.Open, FileAccess.Read, FileShare.Read);
        };
        var view = server.Reader.ServiceListGet(Name);
        var saved = server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp);
        held!.Dispose();
        manifest!.Dispose();
        server.Jobs.BeforeReplace = null;
        Assert.False(saved.OtherApp.Saved);
        Assert.Equal([Deck(_c)], Rows(File_(DataRoot.WinForms)));

        new ServiceListDocument(2, "x", null, null, [Deck(_b), Deck(_a)]).Save(File_(DataRoot.Wpf));
        string newer = Bytes.Sha(File_(DataRoot.Wpf));
        var restored = server.Tools.BackupRestore(saved.Job!);
        Assert.Contains("Changed after job", restored.Note);
        Assert.Contains(File_(DataRoot.Wpf), restored.Note);
        Assert.Contains(newer, Directory.GetFiles(server.Jobs.BackupFolder, "*.json", SearchOption.AllDirectories).Select(Bytes.Sha));
        Assert.Equal([Deck(_a)], Rows(File_(DataRoot.WinForms)));
    }

    // The other app's server wrote the list while this one waited for it: looked at again before anything is written.
    [Fact]
    public void AnOtherListItsServerChangedWhileThisOneWaitedIsRefused()
    {
        Lists([Deck(_a)], [Deck(_b)]);
        Server server = Serve(wait: 10_000), its = Serve(DataRoot.Wpf);
        var view = server.Reader.ServiceListGet(Name);
        using var held = new ManualResetEventSlim();
        var thread = new Thread(() => its.Jobs.Run("service_list_save", null, Name, () =>
        {
            its.Jobs.HoldFile(File_(DataRoot.Wpf));
            held.Set();
            Thread.Sleep(500); // the save below has read the list by then and waits
            new ServiceListDocument(2, "x", null, null, [Deck(_b), Deck(_a)]).Save(File_(DataRoot.Wpf));
            return 0;
        }));
        thread.Start();
        held.Wait();
        string served = Bytes.Sha(File_(DataRoot.WinForms));
        var refused = Assert.Throws<McpException>(() => server.Tools.ServiceListSave(Name, view.Stamp, [New(_c)], otherStamp: view.OtherApp.Stamp));
        thread.Join();
        Assert.Contains("otherStamp differs", refused.Message);
        Assert.Equal(served, Bytes.Sha(File_(DataRoot.WinForms)));
    }
}
