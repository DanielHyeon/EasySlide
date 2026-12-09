using System.IO;
using System.Linq;
using System.Windows.Forms;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

// a067: Axicultus (WPF) writes the same list files; fields this app does not use survive its save.
public class SharedListFieldsTests
{
    private const string WpfList = """
        {
          "version": 2, "systemId": "abc", "formatData": {}, "notes": "",
          "items": [
            { "itemId": "D7", "title": "찬송", "folder": "Hymns", "formatData": {}, "disabledFormatData": { "region1FontSize": 60 } },
            { "itemId": "T1", "title": "광고", "folder": "", "formatData": {}, "text": "오늘 광고\n둘째 줄", "futureField": [1, 2] },
            { "itemId": "P1", "title": "E:\\a.pptx", "folder": "", "formatData": {} }
          ]
        }
        """;

    [Fact]
    public void SaveKeepsTheFieldsOfRowsReadFromTheFileEvenAfterAMove()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            var directory = Directory.CreateTempSubdirectory();
            var path = Path.Combine(directory.FullName, "list.json");
            using var list = new ListView();
            try
            {
                var read = ServiceListDocument.ReadJson(WpfList).Items;
                // As FrmMain.WriteItemtoWorshipList builds the rows (SubItems: text, id, format, ..., folder).
                list.Items.Add(new ListViewItem(["찬송", "D7", "", "0", "", "", "", "Hymns"]) { Tag = read[0] });
                list.Items.Add(new ListViewItem(["광고", "T광고", "", "0", "", "", "", ""]) { Tag = read[1] });
                list.Items.Add(new ListViewItem(["a", @"PE:\b.pptx", "", "0", "", "", "", ""]) { Tag = read[2] }); // another file now
                var moved = (ListViewItem)list.Items[0].Clone(); // the drag-move of FrmMain.WorshipList
                list.Items.RemoveAt(0);
                list.Items.Add(moved);

                Assert.True(gfFileHelpers.SaveIndexFile(path, list, UsageMode.Worship, true, "", ""));
                var saved = ServiceListDocument.ReadJson(File.ReadAllText(path)).Items;

                Assert.Equal(["T1", "P1", "D7"], saved.Select(e => e.ItemId));
                Assert.Equal("오늘 광고\n둘째 줄", saved[0].Text);
                Assert.True(saved[0].Extensions!.ContainsKey("futureField"));
                Assert.Null(saved[1].Text);
                Assert.Equal(@"E:\b.pptx", saved[1].Title);
                Assert.Equal("47=60>", saved[2].DisabledFormatData);
                Assert.Equal("Hymns", saved[2].Folder);
            }
            finally { directory.Delete(true); }
        });
    }

    [Fact]
    public void AFormatSetHereReplacesTheSwitchedOffFormatAxicultusKept()
    {
        var read = new ServiceListEntry("D7", "찬송", "Hymns", "") { DisabledFormatData = "47=60>" };
        Assert.Equal("47=60>", gfFileHelpers.KeepUnusedFields(read, new("D7", "찬송", "Hymns", "")).DisabledFormatData);
        Assert.Null(gfFileHelpers.KeepUnusedFields(read, new("D7", "찬송", "Hymns", "47=40>")).DisabledFormatData);
    }

    [Fact]
    public void ATextTypedInAxicultusIsTheContentOfItsOwnRowEvenWhenTwoRowsShareTheTitle()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            const string list = """
                {
                  "version": 2, "systemId": "abc", "formatData": {}, "notes": "",
                  "items": [
                    { "itemId": "T1", "title": "공지", "folder": "", "formatData": {}, "text": "첫 공지\r\n둘째 줄" },
                    { "itemId": "T1", "title": "공지", "folder": "", "formatData": {}, "text": "두 번째 공지" }
                  ]
                }
                """;
            var read = ServiceListDocument.ReadJson(list).Items;
            // As FrmMain.WriteItemtoWorshipList builds the rows: same id ("T" + title), each with its own entry.
            var rows = read.Select(e => new ListViewItem(["공지", "T공지", "", "0", "", "", "", ""]) { Tag = e }).ToArray();

            string Content(ListViewItem row, int itemNo, ItemSource source = ItemSource.WorshipList)
            {
                // As FrmMain.WorshipListIndexChanged loads the selected row into the preview.
                var item = new SongSettings { Source = source, CurItemNo = itemNo, ListEntryText = gfFileHelpers.EntryText(row) };
                Gf.LoadIndividualData(item, row.SubItems[1].Text, "", 1);
                return item.CompleteLyrics;
            }

            Assert.Equal("첫 공지\n둘째 줄", Content(rows[0], 1));
            Assert.Equal("두 번째 공지", Content(rows[1], 2));
            Assert.Equal("첫 공지\n둘째 줄", Content(rows[0], 1)); // not the text read last
            Assert.DoesNotContain("공지", Content(rows[1], 2, ItemSource.SongsList)); // only an item from the worship list

            var directory = Directory.CreateTempSubdirectory();
            try
            {
                var file = Path.Combine(directory.FullName, "공지.txt");
                File.WriteAllText(file, "파일 내용");
                var withFile = new ListViewItem(["공지", "T" + file, "", "0", "", "", "", ""]) { Tag = read[0] };
                Assert.Equal("파일 내용", Content(withFile, 1)); // a real file wins
            }
            finally { directory.Delete(true); }
        });
    }

    [Fact]
    public void ADocumentOfTheWorshipListPrintsTheTextOfEachTypedRowsOwnEntry()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            // As FrmMain.PrepareWorshipListLyricsForRTF fills the rows from Gf.WorshipSongs (Text from the row's own entry).
            string Printed(string idString, string text)
            {
                var item = new SongSettings();
                Assert.False(FrmGenerateDoc.LoadItem(item, new Axicultus.Global.DocumentItem { Type = idString[..1], IdString = idString, Title = "공지", Text = text }));
                return item.CompleteLyrics;
            }

            Assert.Contains("first notice", Printed("T공지", "first notice\nsecond line"));
            Assert.Contains("another notice", Printed("T공지", "another notice"));
            Assert.DoesNotContain("first notice", Printed("T공지", "another notice"));
            Assert.Contains("typed in Word", Printed("W공지", "typed in Word"));

            var directory = Directory.CreateTempSubdirectory();
            try
            {
                var file = Path.Combine(directory.FullName, "notice.txt");
                File.WriteAllText(file, "file content");
                var printed = Printed("T" + file, "first notice");
                Assert.Contains("file content", printed); // a real file wins
                Assert.DoesNotContain("first notice", printed);
            }
            finally { directory.Delete(true); }
        });
    }

    [Fact]
    public void APraiseBookSaveKeepsUnusedFieldsAndNoLongerGrowsTheNotFoundSuffix()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            var directory = Directory.CreateTempSubdirectory();
            var path = Path.Combine(directory.FullName, "book.json");
            using var list = new ListView();
            try
            {
                var read = new ServiceListEntry("D7", "찬송", "Hymns", "12") { Extensions = new() { ["future"] = System.Text.Json.JsonDocument.Parse("1").RootElement } };
                // As FrmMain.WriteItemtoPraiseBook builds the rows (SubItems: text, "", title, id, symbol, number).
                list.Items.Add(new ListViewItem(["찬송", "", "찬송", "D7", "ㅊ", "12"]) { Tag = read });
                const string lost = "■예배찬송 <Error - Item Not Found> <Error - Item Not Found>";
                list.Items.Add(new ListViewItem([lost, "", lost, "D0", "■", "0"]));

                Assert.True(gfFileHelpers.SaveIndexFile(path, list, UsageMode.PraiseBook, true, "", ""));
                var saved = ServiceListDocument.ReadJson(File.ReadAllText(path)).Items;

                Assert.Equal("Hymns", saved[0].Folder);
                Assert.True(saved[0].Extensions!.ContainsKey("future"));
                Assert.Equal("12", saved[0].FormatData);
                Assert.Equal("■예배찬송", saved[1].Title);
            }
            finally { directory.Delete(true); }
        });
    }

    [Fact]
    public void SaveIfUnchangedRefusesAFileChangedSinceItWasRead()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "list.json");
            var document = new ServiceListDocument(2, null, null, "", [new ServiceListEntry("D1", "A", "", "")]);
            var stamp = document.Save(path);
            Assert.Equal(stamp, ServiceListDocument.Stamp(path));
            var next = document.SaveIfUnchanged(path, stamp);

            (document with { Notes = "elsewhere" }).Save(path);
            var before = File.ReadAllText(path);
            Assert.Throws<ServiceListChangedException>(() => document.SaveIfUnchanged(path, next));
            Assert.Equal(before, File.ReadAllText(path));
            Assert.Throws<ServiceListChangedException>(() => document.SaveIfUnchanged(path, null)); // it did not exist when read
            Assert.Empty(Directory.GetFiles(directory.FullName, "*.tmp"));
        }
        finally { directory.Delete(true); }
    }
}
