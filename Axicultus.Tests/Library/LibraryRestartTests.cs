using System;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Library;

/// <summary>Each edit of the song library is made as the operator makes it and read back by new objects, which find the
/// database from the working folder alone, as the app does at its start.</summary>
public sealed class LibraryRestartTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"Axicultus_LibraryRestart_{Guid.NewGuid():N}");
    private readonly string _database;

    public LibraryRestartTests()
    {
        _database = Path.Combine(_root, "Admin", "Database", "AxicultusDb.db");
        Directory.CreateDirectory(Path.GetDirectoryName(_database)!);
        using var connection = new SQLiteConnection($"Data Source={_database};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA user_version = 4;
            CREATE TABLE FOLDER (FolderNo INTEGER PRIMARY KEY, Name TEXT, Use TEXT);
            CREATE TABLE LICENCE (ADMINISTRATOR TEXT, REF TEXT);
            CREATE TABLE SONG (SONGID INTEGER PRIMARY KEY, TITLE_1 TEXT, TITLE_2 TEXT, WRITER TEXT, COPYRIGHT TEXT, CJK_WordCount TEXT,
                CJK_StrokeCount TEXT, LYRICS TEXT, SEQUENCE TEXT, KEY TEXT, CAPO INTEGER, TIMING TEXT, MSC TEXT, CATEGORY TEXT, FOLDERNO INTEGER,
                SONG_NUMBER INTEGER, LICENCE_ADMIN1 TEXT, LICENCE_ADMIN2 TEXT, BOOK_REFERENCE TEXT, USER_REFERENCE TEXT, SETTINGS TEXT,
                FORMATDATA TEXT, LastModified TEXT, OldFolder INTEGER DEFAULT 0);
            INSERT INTO FOLDER VALUES (1, 'Hymns', '1'), (2, 'Praise', '1');
            INSERT INTO SONG (SONGID, TITLE_1, TITLE_2, LYRICS, FOLDERNO, SONG_NUMBER, FORMATDATA) VALUES (10, 'Old', '', 'old words', 1, 5, '52=34>99=future>');
            """;
        command.ExecuteNonQuery();
        var settings = Settings();
        settings.Set(AxicultusSettingKeys.WorkingFolder, _root);
    }

    private SettingsService Settings()
        => new(new SettingsServiceOptions(Path.Combine(_root, "settings.json"), Path.Combine(_root, "SettingsBackups")));

    private async Task<LibraryViewModel> StartAsync(int folder = 1)
    {
        var library = new LibraryViewModel(Settings(), new AdminDatabaseRepository());
        await library.LoadAsync();
        library.DatabasePath.Should().Be(_database);
        library.SelectedFolder = library.Folders.First(item => item.FolderNo == folder);
        await library.LoadSongsForSelectedFolderAsync();
        return library;
    }

    [Fact]
    public async Task EveryFieldOfTheSongEditor_IsThereAfterARestart()
    {
        var library = await StartAsync();
        var editor = new SongEditorViewModel(Settings(), new AdminDatabaseRepository());
        await editor.LoadAsync(library.DatabasePath, library.SelectedFolder!, library.Songs.Single());
        editor.Title = "New title";
        editor.AlternateTitle = "Second title";
        editor.SongNumber = 7;
        editor.LyricsRegion1 = "[1]\nfirst line\n[chorus]\nchorus line";
        editor.LyricsRegion2 = "[1]\nsecond language";
        editor.InsertChord(1, 4, "G");
        editor.Sequence = "1,c,1";
        editor.Writer = "Writer";
        editor.Copyright = "Copyright";
        editor.Capo = 2;
        editor.Timing = "4/4";
        editor.Key = "D";
        editor.Category = "Opening";
        editor.LicenceAdmin1 = "Admin 1";
        editor.LicenceAdmin2 = "Admin 2";
        editor.BookReference = "Book";
        editor.UserReference = "User";
        editor.Region1Bold = true;
        editor.Region2ColorHex = "#FF112233";
        await editor.SaveAsync();
        editor.StatusMessage.Should().Be("저장되었습니다.");

        var after = await StartAsync();
        var reopened = new SongEditorViewModel(Settings(), new AdminDatabaseRepository());
        await reopened.LoadAsync(after.DatabasePath, after.SelectedFolder!, after.Songs.Single());

        after.Songs.Single().Title.Should().Be("New title");
        reopened.Should().BeEquivalentTo(new
        {
            editor.Title, editor.AlternateTitle, editor.SongNumber, editor.LyricsRegion1, editor.LyricsRegion2, editor.Notations, editor.Sequence,
            editor.Writer, editor.Copyright, editor.Capo, editor.Timing, editor.Key, editor.Category, editor.LicenceAdmin1, editor.LicenceAdmin2,
            editor.BookReference, editor.UserReference, editor.Region1Bold, editor.Region2ColorHex,
        });
        reopened.FormatData.Should().Contain("52=34").And.Contain("99=future", "the inspector does not know these fields");
    }

    [Fact]
    public async Task SongMediaAndBackground_FolderNameAndOrder_AndMaintenance_AreThereAfterARestart()
    {
        var library = await StartAsync();
        (await library.SaveSongMediaAsync(library.Songs.Single(), "clip.mp4", new ItemMediaOptions(2, "clip.mp4", Volume: 40))).Should().BeTrue();
        (await library.SaveSongBackgroundAsync(10, "Images\\sky.jpg")).Should().BeTrue();
        var folder = new FolderEditorViewModel(Settings(), new AdminDatabaseRepository());
        folder.Load(library.DatabasePath, library.SelectedFolder!, [.. library.Folders]);
        folder.Name = "Hymn book";
        await folder.SaveAsync();

        var after = await StartAsync();
        after.Folders.Single(item => item.FolderNo == 1).Name.Should().Be("Hymn book");
        var format = after.Songs.Single().FormatData;
        ItemMediaOptions.Read(format).Should().BeEquivalentTo(new { Mode = 2, FileName = "clip.mp4", Volume = 40 });
        SongFormatData.Parse(format)!.BackgroundImagePath.Should().Be("Images\\sky.jpg");

        await after.MoveSelectedFolderDownAsync();
        (await StartAsync(2)).Songs.Single().SongId.Should().Be(10, "the songs move with their folder");
    }

    [Fact]
    public async Task ImportedMovedDeletedAndRecoveredSongs_AreThereAfterARestart()
    {
        var repository = new AdminDatabaseRepository();
        var library = await StartAsync();
        var service = new ImportExportService(repository, repository);
        string file = Path.Combine(_root, "songs.json"), backups = Path.Combine(_root, "Backups");
        (await service.ExportAsync(new ExportRequest(_database, file, ExportFormat.Json, [10], [1]))).Succeeded.Should().BeTrue();
        (await service.ImportAsync(new ImportRequest(_database, backups, file, 2, [], ImportDuplicatePolicy.KeepExisting))).Succeeded.Should().BeTrue();
        (await StartAsync(2)).Songs.Single().Title.Should().Be("Old");

        var move = new SongMoveViewModel(Settings(), repository);
        move.Load(library.DatabasePath, [library.Songs.Single()], [.. library.Folders]);
        await move.MoveAsync();
        (await StartAsync(2)).Songs.Should().HaveCount(2);

        library = await StartAsync(2);
        var delete = new SongDeleteViewModel(Settings(), repository);
        delete.Load(library.DatabasePath, [library.Songs.Single(song => song.SongId == 10)], [.. library.Folders]);
        await delete.DeleteAsync();
        (await StartAsync(2)).Songs.Should().NotContain(song => song.SongId == 10);

        var recovery = new SongRecoveryViewModel(Settings(), new AdminDatabaseRepository());
        recovery.Load(library.DatabasePath);
        await recovery.LoadAsync();
        recovery.DeletedSongs.Single().IsSelected = true;
        await recovery.RecoverAsync();
        (await StartAsync(2)).Songs.Should().Contain(song => song.SongId == 10);
    }

    public void Dispose()
    {
        SQLiteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }
}
