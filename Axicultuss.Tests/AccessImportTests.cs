using System;
using System.Data;
using System.Data.SQLite;
using System.IO;
using Axicultus.Module;
using Axicultus.SQLite;
using Xunit;

namespace Axicultus.Tests;

public class AccessImportTests
{
    [Fact]
    public void ColumnsPickedInTheHelperFillTheSongAndUnpickedOnesStayEmpty()
    {
        using var table = new DataTable();
        table.Columns.Add("Title");
        table.Columns.Add("Verse");
        table.Columns.Add("Chorus");
        table.Columns.Add("Writer");
        DataRow row = table.Rows.Add("Amazing Grace", "verse text\n", "chorus text", "John Newton");
        var columns = new AccessImportColumns
        {
            Table = "Songs",
            Title = "Title",
            Lyrics = ["Verse", "Chorus"],
            Writer = "Writer", // no number, key or copyright column picked
        };
        var song = new SongSettings();

        Assert.True(FrmImport.LoadExternalAccessDatabaseToItem(song, row, columns));
        Assert.Equal("Amazing Grace", song.Title);
        Assert.Equal("verse text\n\nchorus text", song.CompleteLyrics);
        Assert.Equal("John Newton", song.Writer);
        Assert.Equal(0, song.SongNumber);
        Assert.Equal("", song.MusicKey);
    }

    [Fact]
    public void TheTableIsReadByItsPlainNameNotTheBracketedOneTheHelperUsedToPass()
    {
        string path = Path.Combine(Path.GetTempPath(), "AccessImportTests-" + Guid.NewGuid() + ".mdb");
        try
        {
            using (var db = new SQLiteConnection(DbController.ConnectionStringForFile(path)))
            {
                db.Open();
                using var create = db.CreateCommand();
                create.CommandText = "create table Songs (Title text); insert into Songs values ('Amazing Grace');";
                create.ExecuteNonQuery();
            }
            string connection = DbController.ConnectionStringForFile(path, readOnly: true);

            using DataTable plain = DbController.GetDataTable(connection, "select * from " + DbController.QuoteIdentifier("Songs"));
            Assert.Equal("Amazing Grace", plain.Rows[0]["Title"]);
            Assert.Null(DbController.GetDataTable(connection, "select * from " + DbController.QuoteIdentifier("[Songs]")));
        }
        finally
        {
            SQLiteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
