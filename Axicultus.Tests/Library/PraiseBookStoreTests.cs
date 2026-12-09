using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Library;

/// <summary>찬양집 JSON 영속 스토어 검증(FrmMain PraiseBookDir 대응). 임시 폴더 사용.</summary>
public sealed class PraiseBookStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"Axicultus_PB_{Guid.NewGuid():N}");

    [Fact]
    public async Task SameTitleAndNumberPreserveBothSongIds()
    {
        var store = new PraiseBookStore(_dir);
        PraiseBookIndexEntry[] entries = [new("은혜", 7, 101), new("은혜", 7, 202)];
        await store.SaveAsync("중복", entries);
        Assert.Equal(entries, await store.LoadAsync("중복"));
    }

    [Fact]
    public void DocumentsExportOrderedLyricsAndRejectAmbiguousLegacyEntries()
    {
        Axicultus.Wpf.Data.SongSummary[] songs =
        [
            new(10, "same <title>", "", 1, 2, "", "", "first lyrics"),
            new(20, "same <title>", "", 2, 2, "", "", "[1]\nsecond & lyrics\nnext line")
        ];
        PraiseBookIndexEntry[] entries = [new("same <title>", 2, 20), new("same <title>", 2, 10)];
        var html = PraiseBookDocument.Build("Songbook", entries, songs, html: true);
        Assert.Contains("same &lt;title&gt;", html);
        Assert.Contains("second &amp; lyrics\nnext line", html);
        Assert.True(html.IndexOf("next line", StringComparison.Ordinal) < html.IndexOf("first lyrics", StringComparison.Ordinal));
        var rtf = PraiseBookDocument.Build("Songbook", entries, songs, html: false);
        Assert.Contains(@"second & lyrics\par", rtf);
        Assert.Contains("next line", rtf);
        Assert.Throws<InvalidDataException>(() => PraiseBookDocument.Build("old", [new("same <title>", 2)], songs, true));
    }

    // a067: the books live in the shared folder (<working folder>\Admin\PraiseBooks\Json) in Axicultuss's format;
    // the books older builds kept in the profile move there once.
    [Fact]
    public async Task OwnBooksMoveOnceIntoTheSharedFolder_AClashGetsWpfAndTheOriginalIsKept()
    {
        var root = Path.Combine(Path.GetTempPath(), $"Axicultus_PB_Move_{Guid.NewGuid():N}");
        try
        {
            var settings = CreateSettings(root);
            Directory.CreateDirectory(_dir);
            await File.WriteAllTextAsync(Path.Combine(_dir, "old.json"), """[{"Title":"Grace","Number":42}]""");
            await File.WriteAllTextAsync(Path.Combine(_dir, "주일예배.json"), """[{"Title":"은혜","Number":7,"SongId":101}]""");
            await File.WriteAllTextAsync(Path.Combine(_dir, "broken.json"), "{ not json");
            var legacyDir = Path.Combine(root, "Admin", "PraiseBooks");
            Directory.CreateDirectory(legacyDir);
            await File.WriteAllTextAsync(Path.Combine(legacyDir, "주일예배.esp"), SampleLegacyEsp("D123", "은혜로다"));

            var store = new PraiseBookStore(_dir, settings, () => "7bc46510be87");
            store.ListNames().Should().Equal("old", "주일예배", "주일예배 (WPF)");
            (await store.LoadAsync("old")).Should().Equal(new PraiseBookIndexEntry("Grace", 42));
            (await store.LoadAsync("주일예배")).Single().Title.Should().Be("은혜로다", "the book Axicultuss has stays as it is");
            (await store.LoadAsync("주일예배 (WPF)")).Should().Equal(new PraiseBookIndexEntry("은혜", 7, 101));

            var shared = Path.Combine(legacyDir, "Json");
            var copy = Axicultus.Module.ServiceListDocument.ReadJson(await File.ReadAllTextAsync(Path.Combine(shared, "주일예배 (WPF).json")));
            copy.SystemId.Should().Be("7bc46510be87");
            copy.Items.Single().Should().Be(new Axicultus.Module.ServiceListEntry("D101", "은혜", "", "7"));
            File.Exists(Path.Combine(_dir, "Migrated", "주일예배.json")).Should().BeTrue("the original is kept");
            File.Exists(Path.Combine(_dir, "broken.json")).Should().BeTrue("a file that cannot be read stays where it is");

            // Once: the next start (a new store) makes no second copy.
            new PraiseBookStore(_dir, settings, () => null).ListNames().Should().Equal("old", "주일예배", "주일예배 (WPF)");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ASaveKeepsWhatAxicultussWroteAndRefusesABookChangedSinceItWasRead()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "주일.json");
        await File.WriteAllTextAsync(path, """
            { "version": 2, "systemId": "abc", "formatData": { "region1FontSize": 30 }, "notes": "메모",
              "items": [ { "itemId": "D7", "title": "찬송", "folder": "Hymns", "formatData": { "displayNumber": "12" }, "future": 1 } ] }
            """);
        var store = new PraiseBookStore(_dir);
        var book = await store.LoadAsync("주일");
        book.Should().Equal(new PraiseBookIndexEntry("찬송", 12, 7));

        await store.SaveAsync("주일", [.. book, new PraiseBookIndexEntry("새 곡", 3, 8)]);
        var saved = Axicultus.Module.ServiceListDocument.ReadJson(await File.ReadAllTextAsync(path));
        saved.SystemId.Should().Be("abc");
        saved.Notes.Should().Be("메모");
        saved.FormatData.Should().Be("47=30>");
        saved.Items[0].Folder.Should().Be("Hymns");
        saved.Items[0].Extensions!.Should().ContainKey("future");
        saved.Items[1].Should().Be(new Axicultus.Module.ServiceListEntry("D8", "새 곡", "", "3"));

        (saved with { Notes = "Axicultuss" }).Save(path);
        await store.Invoking(s => s.SaveAsync("주일", book)).Should().ThrowAsync<Axicultus.Module.ServiceListChangedException>();
        Axicultus.Module.ServiceListDocument.ReadJson(await File.ReadAllTextAsync(path)).Notes.Should().Be("Axicultuss");
    }

    [Fact]
    public async Task ADamagedBookOpensEmptyAndIsNotWrittenOver()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "깨진.json");
        await File.WriteAllTextAsync(path, "{ \"version\": 2, \"items\": [");
        var store = new PraiseBookStore(_dir);
        (await store.LoadAsync("깨진")).Should().BeEmpty();
        await store.Invoking(s => s.SaveAsync("깨진", [new PraiseBookIndexEntry("곡", 1, 1)])).Should().ThrowAsync<IOException>();
        (await File.ReadAllTextAsync(path)).Should().Be("{ \"version\": 2, \"items\": [");
    }

    [Fact]
    public async Task Save_Then_Load_RoundTripsEntries()
    {
        var store = new PraiseBookStore(_dir);
        var entries = new[]
        {
            new PraiseBookIndexEntry("가나", 1),
            new PraiseBookIndexEntry("하늘", 305),
        };

        await store.SaveAsync("주일오전", entries);
        var loaded = await store.LoadAsync("주일오전");

        loaded.Should().HaveCount(2);
        loaded[0].Title.Should().Be("가나");
        loaded[0].Number.Should().Be(1);
        loaded[1].Title.Should().Be("하늘");
        loaded[1].Number.Should().Be(305);
    }

    [Fact]
    public async Task ListNames_ReturnsSavedNames_Sorted()
    {
        var store = new PraiseBookStore(_dir);
        await store.SaveAsync("Bravo", Array.Empty<PraiseBookIndexEntry>());
        await store.SaveAsync("Alpha", Array.Empty<PraiseBookIndexEntry>());

        store.ListNames().Should().Equal("Alpha", "Bravo");
    }

    [Fact]
    public async Task ListNames_IncludesLegacyEspNames_FromConfiguredWorkingFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), $"Axicultus_PB_Legacy_{Guid.NewGuid():N}");
        try
        {
            var settings = CreateSettings(root);
            var legacyDir = Path.Combine(root, "Admin", "PraiseBooks");
            Directory.CreateDirectory(legacyDir);
            await File.WriteAllTextAsync(Path.Combine(legacyDir, "주일예배.esp"), SampleLegacyEsp("D123", "은혜로다"));
            await File.WriteAllTextAsync(Path.Combine(legacyDir, "저녁예배.esp"), SampleLegacyEsp("D456", "찬양합니다"));
            var store = new PraiseBookStore(_dir, settings);

            store.ListNames().Should().Equal("저녁예배", "주일예배");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task LoadAsync_LegacyEsp_ReadsTitleAndSongId()
    {
        var root = Path.Combine(Path.GetTempPath(), $"Axicultus_PB_Legacy_{Guid.NewGuid():N}");
        try
        {
            var settings = CreateSettings(root);
            var legacyDir = Path.Combine(root, "Admin", "PraiseBooks");
            Directory.CreateDirectory(legacyDir);
            await File.WriteAllTextAsync(Path.Combine(legacyDir, "주일예배.esp"),
                SampleLegacyEsp("D123", "은혜로다", ("D0", "■예배찬송 <Error - Item Not Found>"))
                    .Replace("<FormatData>0</FormatData>", "<FormatData>305</FormatData>", StringComparison.Ordinal));
            var store = new PraiseBookStore(_dir, settings);

            var loaded = await store.LoadAsync("주일예배");

            loaded.Should().HaveCount(2);
            loaded[0].Title.Should().Be("은혜로다");
            loaded[0].SongId.Should().Be(123);
            loaded[0].Number.Should().Be(305, "찬양집에 저장한 곡 번호와 DB 식별자는 서로 독립적이다");
            loaded[1].Title.Should().Be("■예배찬송 <Error - Item Not Found>");
            loaded[1].SongId.Should().Be(0);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task LoadAsync_WhenJsonAndLegacyShareName_UsesJson()
    {
        var root = Path.Combine(Path.GetTempPath(), $"Axicultus_PB_Legacy_{Guid.NewGuid():N}");
        try
        {
            var settings = CreateSettings(root);
            var legacyDir = Path.Combine(root, "Admin", "PraiseBooks");
            Directory.CreateDirectory(legacyDir);
            await File.WriteAllTextAsync(Path.Combine(legacyDir, "주일예배.esp"), SampleLegacyEsp("D123", "Legacy"));
            var store = new PraiseBookStore(_dir, settings);
            await store.SaveAsync("주일예배", new[] { new PraiseBookIndexEntry("Json", 7, SongId: 9) });

            var loaded = await store.LoadAsync("주일예배");

            loaded.Should().ContainSingle();
            loaded[0].Title.Should().Be("Json");
            loaded[0].Number.Should().Be(7);
            loaded[0].SongId.Should().Be(9, "the JSON entry takes precedence and must retain its own song identity");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task Delete_RemovesSavedBook()
    {
        var store = new PraiseBookStore(_dir);
        await store.SaveAsync("Temp", Array.Empty<PraiseBookIndexEntry>());

        store.Delete("Temp");

        store.ListNames().Should().NotContain("Temp");
    }

    [Fact]
    public async Task Load_MissingName_ReturnsEmpty()
    {
        var store = new PraiseBookStore(_dir);

        var loaded = await store.LoadAsync("없음");

        loaded.Should().BeEmpty();
    }

    [Fact]
    public async Task Save_OverwritesExisting()
    {
        var store = new PraiseBookStore(_dir);
        await store.SaveAsync("책", new[] { new PraiseBookIndexEntry("첫번째", 1) });
        await store.SaveAsync("책", new[] { new PraiseBookIndexEntry("두번째", 2) });

        var loaded = await store.LoadAsync("책");

        loaded.Should().ContainSingle();
        loaded[0].Title.Should().Be("두번째");
    }

    [Fact]
    public async Task Rename_MovesBook()
    {
        var store = new PraiseBookStore(_dir);
        await store.SaveAsync("옛이름", new[] { new PraiseBookIndexEntry("곡", 1) });

        store.Rename("옛이름", "새이름");

        store.ListNames().Should().Equal("새이름");
        (await store.LoadAsync("새이름")).Should().ContainSingle();
    }

    [Fact]
    public async Task Rename_ToExistingName_Throws()
    {
        var store = new PraiseBookStore(_dir);
        await store.SaveAsync("A", Array.Empty<PraiseBookIndexEntry>());
        await store.SaveAsync("B", Array.Empty<PraiseBookIndexEntry>());

        var act = () => store.Rename("A", "B");

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("..\\escape")]
    [InlineData("sub/dir")]
    [InlineData("CON")]
    [InlineData("")]
    public async Task Save_RejectsUnsafeNames(string name)
    {
        var store = new PraiseBookStore(_dir);

        var act = async () => await store.SaveAsync(name, Array.Empty<PraiseBookIndexEntry>());

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Load_CorruptFile_ReturnsEmpty()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "깨진.json"), "{ not json");
        var store = new PraiseBookStore(_dir);

        var loaded = await store.LoadAsync("깨진");

        loaded.Should().BeEmpty();
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static SettingsService CreateSettings(string workingFolder)
    {
        Directory.CreateDirectory(workingFolder);
        var settings = new SettingsService(new SettingsServiceOptions(
            Path.Combine(workingFolder, "settings.json"),
            Path.Combine(workingFolder, "Backups")));
        settings.Set(AxicultusSettingKeys.WorkingFolder, workingFolder).Succeeded.Should().BeTrue();
        return settings;
    }

    private static string SampleLegacyEsp(string itemId, string title, params (string ItemId, string Title)[] additionalItems)
    {
        var items = new[] { (ItemId: itemId, Title: title) }.Concat(additionalItems);
        var itemXml = string.Join(Environment.NewLine, items.Select(item => $"""
            <Item>
              <ItemID>{System.Security.SecurityElement.Escape(item.ItemId)}</ItemID>
              <Title1>{System.Security.SecurityElement.Escape(item.Title)}</Title1>
              <Folder />
              <FormatData>0</FormatData>
            </Item>
            """));

        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Axicultus>
              <ListItem>
                <ListHeader>
                  <SystemID>test</SystemID>
                  <FormatData />
                  <Notes />
                </ListHeader>
            {itemXml}
              </ListItem>
            </Axicultus>
            """;
    }
}
