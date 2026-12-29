using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Xml.Linq;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>정보 화면(공지) JSON 영속 스토어 검증(레거시 InfoScreen .esi 목록의 첫 슬라이스). 임시 폴더 사용.</summary>
public sealed class InfoScreenStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"Axicultus_IS_{Guid.NewGuid():N}");

    [Fact]
    public async Task NestedInfoScreenEditsAndDeleteAddressTheSameLogicalFile()
    {
        var root = Path.Combine(_dir, "working");
        var settings = new SettingsService(new SettingsServiceOptions(Path.Combine(_dir, "settings.json"), _dir));
        settings.Set(AxicultusSettingKeys.WorkingFolder, root);
        var store = new InfoScreenStore(Path.Combine(_dir, "saved"), settings);
        var name = Path.Combine("A", "안내");
        var legacy = Path.Combine(root, "InfoScreens", name + ".esi");
        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        await File.WriteAllTextAsync(legacy, "원본");
        await store.SaveAsync(name, new InfoScreenDto("편집"));
        Assert.Equal("편집", (await store.LoadAsync(name))!.Text);
        Assert.Contains(name, store.ListNames());
        Assert.True(store.Delete(name));
        Assert.Null(await store.LoadAsync(name));
        Assert.False(File.Exists(legacy));
    }

    private InfoScreenStore StoreInWorkingFolder(out string folder, Func<string, bool>? delete = null)
    {
        var settings = new SettingsService(new SettingsServiceOptions(Path.Combine(_dir, "settings.json"), _dir));
        settings.Set(AxicultusSettingKeys.WorkingFolder, Path.Combine(_dir, "working"));
        folder = Path.Combine(_dir, "working", "InfoScreens");
        Directory.CreateDirectory(folder);
        return new InfoScreenStore(Path.Combine(_dir, "saved"), settings, delete ?? (path => { File.Delete(path); return true; }));
    }

    [Fact]
    public async Task AnEsiFileWithADotInItsName_OpensAndIsDeleted()
    {
        var store = StoreInWorkingFolder(out var folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "12.25 성탄 안내.esi"), "<Axicultus><Item><Contents>본문</Contents></Item></Axicultus>");

        store.ListNames().Should().Equal("12.25 성탄 안내");
        (await store.LoadAsync("12.25 성탄 안내"))!.Text.Should().Be("본문");
        store.Delete("12.25 성탄 안내").Should().BeTrue();
        store.ListNames().Should().BeEmpty();
    }

    // A worship-list row and Axicultuss read the .esi, so an edit kept anywhere else is gone for them.
    [Fact]
    public async Task ASavedEdit_IsInTheEsiFile_InTheFormAxicultussWrites_WithWhatTheEditorDoesNotShow()
    {
        var store = StoreInWorkingFolder(out var folder);
        var file = Path.Combine(folder, "광고.esi");
        await File.WriteAllTextAsync(file, """
            <?xml version="1.0" encoding="utf-8"?>
            <Axicultus><Item><Title1>광고</Title1><Title2>둘째 제목</Title2><Contents>[1]
            옛 문구</Contents><Writer>글쓴이</Writer><FormatData>29=-1>47=50>99=future></FormatData><Image>QUJD</Image></Item></Axicultus>
            """);

        var opened = (await store.LoadAsync("광고"))!;
        await store.SaveAsync("광고", opened with { Text = "새 문구\r\n둘째 줄", FontSize = 60 });

        InfoScreenStore.ReadLegacyFile(file)!.Text.Should().Be("새 문구\n둘째 줄", "a worship-list row reads this file");
        var again = (await StoreInWorkingFolder(out _).LoadAsync("광고"))!;
        (again.Text, again.FontSize, again.ColorArgb).Should().Be(("새 문구\n둘째 줄", 60, -1));
        again.LegacyFormatData.Should().Contain("99=future");
        var bytes = await File.ReadAllBytesAsync(file);
        bytes.AsSpan(0, 3).ToArray().Should().Equal(0xEF, 0xBB, 0xBF);
        var text = await File.ReadAllTextAsync(file);
        text.Should().StartWith("<?xml version=\"1.0\" encoding=\"utf-8\"").And.Contain("<Contents>[1]\r\n새 문구\r\n둘째 줄</Contents>")
            .And.Contain("<Title2>둘째 제목</Title2>").And.Contain("<Writer>글쓴이</Writer>").And.Contain("<Image>QUJD</Image>");
        text.Replace("\r\n", "", StringComparison.Ordinal).Should().NotContain("\n");
        Directory.GetFiles(_dir, "*.json", SearchOption.AllDirectories).Should().NotContain(path => path.Contains("광고"));
        Directory.GetFiles(folder).Should().Equal(file);
    }

    [Theory]
    [InlineData("12.25 성탄 안내", "본문")]
    [InlineData("새 공지", "[공지] 오늘 점심")]
    [InlineData("여백", "\n\n아래쪽 글\n")]
    [InlineData("빈 공지", "")]
    [InlineData("기호", "<A> & \"B\"")]
    public async Task ANewScreen_IsListedAndReadBackAsItWasTyped(string name, string text)
    {
        await StoreInWorkingFolder(out var folder).SaveAsync(name, new InfoScreenDto(text));

        var after = StoreInWorkingFolder(out _);
        File.Exists(Path.Combine(folder, name + ".esi")).Should().BeTrue();
        after.ListNames().Should().Equal(name);
        (await after.LoadAsync(name))!.Text.Should().Be(text);
        after.Delete(name).Should().BeTrue();
        after.ListNames().Should().BeEmpty();
    }

    [Fact]
    public async Task ATextWithAVerticalTab_IsSaved_AndACharacterXmlCannotHold_IsRefusedWithoutTouchingTheFile()
    {
        var store = StoreInWorkingFolder(out _);
        await store.SaveAsync("공지", new InfoScreenDto("첫 줄\v둘째 줄"));

        var save = () => store.SaveAsync("공지", new InfoScreenDto("bad \u0001"));

        await save.Should().ThrowAsync<ArgumentException>();
        (await store.LoadAsync("공지"))!.Text.Should().Be("첫 줄\n둘째 줄");
    }

    // Builds before a120 kept the edits in JSON files of the profile.
    [Theory]
    [InlineData(1, "json")]
    [InlineData(-1, "esi")]
    public async Task OfAnOldJsonFileAndTheEsi_TheLaterOneIsRead_AndASaveEndsThePair(int jsonIsLaterByHours, string expected)
    {
        var store = StoreInWorkingFolder(out var folder);
        string esi = Path.Combine(folder, "공지.esi"), json = Path.Combine(_dir, "saved", "공지.json");
        await File.WriteAllTextAsync(esi, "<Axicultus><Item><Contents>esi</Contents></Item></Axicultus>");
        Directory.CreateDirectory(Path.GetDirectoryName(json)!);
        await File.WriteAllTextAsync(json, "{\"Text\":\"json\"}");
        File.SetLastWriteTimeUtc(json, File.GetLastWriteTimeUtc(esi).AddHours(jsonIsLaterByHours));

        (await store.LoadAsync("공지"))!.Text.Should().Be(expected);
        await store.SaveAsync("공지", new InfoScreenDto("new"));

        File.Exists(json).Should().BeFalse();
        (await store.LoadAsync("공지"))!.Text.Should().Be("new");
    }

    // a120: chords are stored by line and place. Axicultuss' editor shows them over the words and saves them where they stand
    // then; Axicultus does not show them, so an edit of the words is refused and an edit of the look is not.
    [Fact]
    public async Task AScreenWithChords_KeepsItsWords_AndTakesANewLook()
    {
        var store = StoreInWorkingFolder(out var folder);
        var file = Path.Combine(folder, "chords.esi");
        await File.WriteAllTextAsync(file, "<Axicultus><Item><Contents>[1]\r\nwords</Contents><Notations>(1;G;0;)</Notations></Item></Axicultus>");
        var before = await File.ReadAllBytesAsync(file);
        var opened = (await store.LoadAsync("chords"))!;

        var save = () => store.SaveAsync("chords", opened with { Text = "a line more\nwords" });
        await save.Should().ThrowAsync<IOException>();
        (await File.ReadAllBytesAsync(file)).Should().Equal(before);
        Directory.GetFiles(_dir, "*.json", SearchOption.AllDirectories).Should().NotContain(path => path.Contains("chords"), "an edit is not kept where no list row sees it");

        await store.SaveAsync("chords", opened with { FontSize = 60 });
        var item = XDocument.Load(file).Root!.Element("Item")!;
        (item.Element("Contents")!.Value, item.Element("Notations")!.Value).Should().Be(("[1]\nwords", "(1;G;0;)"));
        (await store.LoadAsync("chords"))!.FontSize.Should().Be(60);
    }

    [Theory]
    [InlineData("[\u0001=320*\u0002=title]words")]
    [InlineData("<Axicultus><Item><Contents>cut off")]
    public async Task AFileThatCannotBeWrittenBack_IsLeftAsItIs(string contents)
    {
        var store = StoreInWorkingFolder(out var folder);
        var file = Path.Combine(folder, "old.esi");
        await File.WriteAllTextAsync(file, contents);

        var save = () => store.SaveAsync("old", new InfoScreenDto("new"));

        await save.Should().ThrowAsync<IOException>();
        (await File.ReadAllTextAsync(file)).Should().Be(contents);
        Directory.GetFiles(folder).Should().Equal(file);
    }

    [Fact]
    public void EditingLegacyNoticeMediaKeepsUnknownFieldsAndSecondLanguageFormatting()
    {
        var options = new NoticeOptions(FontSizePt: 32, Bold: true, MediaPath: "new.mp4",
            LegacyFormatData: "41=10>47=28>50=2>51=old.mp4>52=34>999=future>");
        var saved = MainViewModel.BuildNoticeFormatData(options)!;
        saved.Should().Contain("41=9>").And.Contain("47=32>").And.Contain("50=2>51=new.mp4>")
            .And.Contain("52=34>").And.Contain("999=future>").And.NotContain("old.mp4");
    }

    [Fact]
    public async Task Save_Then_Load_RoundTripsTextAndFontSize()
    {
        var store = new InfoScreenStore(_dir);

        await store.SaveAsync("환영 인사", new InfoScreenDto("예배에 오신 것을 환영합니다", 60));
        var loaded = await store.LoadAsync("환영 인사");

        loaded.Should().NotBeNull();
        loaded!.Text.Should().Be("예배에 오신 것을 환영합니다");
        loaded.FontSize.Should().Be(60);
    }

    [Fact]
    public async Task Save_Then_Load_RoundTripsBackgroundColor()
    {
        var store = new InfoScreenStore(_dir);

        await store.SaveAsync("광고", new InfoScreenDto("주보 광고", FontSize: 60, ColorArgb: -1, BackgroundColorArgb: unchecked((int)0xFF202020)));
        var loaded = await store.LoadAsync("광고");

        loaded!.BackgroundColorArgb.Should().Be(unchecked((int)0xFF202020), "배경색도 영속");
        loaded.ColorArgb.Should().Be(-1, "글자색도 함께");
    }

    [Fact]
    public async Task Save_Then_Load_RoundTripsEmphasis()
    {
        var store = new InfoScreenStore(_dir);

        await store.SaveAsync("강조", new InfoScreenDto("중요 공지", Bold: true, Underline: true));
        var loaded = await store.LoadAsync("강조");

        loaded!.Bold.Should().BeTrue("굵게도 영속");
        loaded.Italic.Should().BeFalse("켜지 않은 기울임은 false");
        loaded.Underline.Should().BeTrue("밑줄도 영속");
    }

    [Fact]
    public async Task Save_Then_Load_RoundTripsFontName()
    {
        var store = new InfoScreenStore(_dir);

        await store.SaveAsync("글꼴", new InfoScreenDto("글꼴 공지", FontName: "나눔고딕"));
        var loaded = await store.LoadAsync("글꼴");

        loaded!.FontName.Should().Be("나눔고딕", "글꼴명도 영속");
    }

    [Fact]
    public async Task Load_OldFileWithoutFontNameField_DefaultsToNull()
    {
        // 글꼴명 필드 없는 옛 파일도 역직렬화 시 기본 null(=전역 글꼴)로 안전하게 읽힌다(무회귀).
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "옛글꼴.json");
        await File.WriteAllTextAsync(path, "{\"Text\":\"옛 공지\",\"FontSize\":40}");

        var loaded = await new InfoScreenStore(_dir).LoadAsync("옛글꼴");

        loaded!.Text.Should().Be("옛 공지");
        loaded.FontName.Should().BeNull("필드 없는 옛 파일은 기본 null");
    }

    [Fact]
    public async Task Load_OldFileWithoutEmphasisField_DefaultsToFalse()
    {
        // 강조 필드(Bold/Italic/Underline) 없는 옛 파일도 역직렬화 시 기본 false 로 안전하게 읽힌다(무회귀).
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "옛강조.json");
        await File.WriteAllTextAsync(path, "{\"Text\":\"옛 공지\",\"FontSize\":40,\"BackgroundColorArgb\":-16777216}");

        var loaded = await new InfoScreenStore(_dir).LoadAsync("옛강조");

        loaded!.BackgroundColorArgb.Should().Be(-16777216, "있는 필드는 읽힘");
        loaded.Bold.Should().BeFalse("강조 필드 없는 옛 파일은 기본 false");
        loaded.Italic.Should().BeFalse();
        loaded.Underline.Should().BeFalse();
    }

    [Fact]
    public async Task Load_OldFileWithoutBackgroundField_DefaultsToZero()
    {
        // 옛 저장 파일(BackgroundColorArgb 필드 없음)도 JSON 역직렬화 시 기본 0=출력 기본 배경으로 안전하게 읽힌다(무회귀).
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "옛파일.json");
        await File.WriteAllTextAsync(path, "{\"Text\":\"옛 공지\",\"FontSize\":40,\"Alignment\":1,\"ColorArgb\":-1}");

        var loaded = await new InfoScreenStore(_dir).LoadAsync("옛파일");

        loaded!.Text.Should().Be("옛 공지");
        loaded.ColorArgb.Should().Be(-1);
        loaded.BackgroundColorArgb.Should().Be(0, "필드 없는 옛 파일은 기본 0");
    }

    [Fact]
    public async Task Load_MissingName_ReturnsNull()
    {
        var store = new InfoScreenStore(_dir);
        (await store.LoadAsync("없음")).Should().BeNull();
    }

    [Fact]
    public async Task ListNames_ReturnsSavedSortedByName()
    {
        var store = new InfoScreenStore(_dir);
        await store.SaveAsync("헌금 안내", new InfoScreenDto("헌금 시간입니다"));
        await store.SaveAsync("광고", new InfoScreenDto("이번 주 광고"));

        store.ListNames().Should().BeEquivalentTo(new[] { "광고", "헌금 안내" }, o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task ListNames_IncludesLegacyEsiNames_FromConfiguredWorkingFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), $"Axicultus_LegacyInfo_{Guid.NewGuid():N}");
        try
        {
            var settings = new SettingsService(new SettingsServiceOptions(
                Path.Combine(root, "settings.json"),
                Path.Combine(root, "Backups")));
            settings.Set(AxicultusSettingKeys.WorkingFolder, root);
            var legacyDir = Path.Combine(root, "InfoScreens");
            var childDir = Path.Combine(legacyDir, "A");
            Directory.CreateDirectory(childDir);
            await File.WriteAllTextAsync(
                Path.Combine(legacyDir, "공지.esi"),
                """
                <Axicultus>
                  <Item>
                    <Contents>[1]
                환영합니다</Contents>
                  </Item>
                </Axicultus>
                """);
            await File.WriteAllTextAsync(Path.Combine(childDir, "하위공지.esi"), "[1]\n하위 안내");

            var store = new InfoScreenStore(_dir, settings);
            await store.SaveAsync("WpfJson", new InfoScreenDto("json"));

            store.ListNames().Should().Contain(new[] { "공지", Path.Combine("A", "하위공지"), "WpfJson" });
            (await store.LoadAsync("공지"))!.Text.Should().Be("환영합니다");
            (await store.LoadAsync(Path.Combine("A", "하위공지")))!.Text.Should().Be("하위 안내");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PrepareCopySourceFileAsync_JsonScreen_ExportsLegacyEsi()
    {
        var store = new InfoScreenStore(_dir);
        await store.SaveAsync("JsonNotice", new InfoScreenDto("Line 1\r\nLine 2", FontSize: 44));
        var exportDir = Path.Combine(Path.GetTempPath(), $"Axicultus_IS_Copy_{Guid.NewGuid():N}");

        try
        {
            var path = await store.PrepareCopySourceFileAsync("JsonNotice", exportDir);

            path.Should().NotBeNull();
            File.Exists(path!).Should().BeTrue();
            Path.GetExtension(path!).Should().Be(".esi");

            var document = XDocument.Load(path!);
            var item = document.Root!.Element("Item");
            item.Should().NotBeNull();
            item!.Element("Title1")!.Value.Should().Be("JsonNotice");
            item.Element("Contents")!.Value.Replace("\r\n", "\n", StringComparison.Ordinal).Should().Be("Line 1\nLine 2");
        }
        finally
        {
            if (Directory.Exists(exportDir))
            {
                Directory.Delete(exportDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PrepareCopySourceFileAsync_LegacyScreen_ReturnsExistingEsiFile()
    {
        var root = Path.Combine(Path.GetTempPath(), $"Axicultus_LegacyInfoCopy_{Guid.NewGuid():N}");
        var exportDir = Path.Combine(Path.GetTempPath(), $"Axicultus_IS_Copy_{Guid.NewGuid():N}");
        try
        {
            var settings = new SettingsService(new SettingsServiceOptions(
                Path.Combine(root, "settings.json"),
                Path.Combine(root, "Backups")));
            settings.Set(AxicultusSettingKeys.WorkingFolder, root);
            var legacyPath = Path.Combine(root, "InfoScreens", "A", "Legacy.esi");
            Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
            await File.WriteAllTextAsync(legacyPath, "[1]\nLegacy notice");

            var store = new InfoScreenStore(_dir, settings);

            var path = await store.PrepareCopySourceFileAsync(Path.Combine("A", "Legacy"), exportDir);

            path.Should().Be(legacyPath);
            Directory.Exists(exportDir).Should().BeFalse("legacy files should be passed through without temp export");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }

            if (Directory.Exists(exportDir))
            {
                Directory.Delete(exportDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Load_CorruptFile_ReturnsNull_GracefulDegradation()
    {
        // 손상/비-JSON 파일은 null 로 우아하게 처리(호출자 크래시 방지).
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "깨짐.json"), "{not valid json");
        var store = new InfoScreenStore(_dir);

        (await store.LoadAsync("깨짐")).Should().BeNull();
    }

    [Fact]
    public async Task Delete_RemovesSavedScreen()
    {
        var store = new InfoScreenStore(_dir);
        await store.SaveAsync("임시", new InfoScreenDto("지울 것"));

        store.Delete("임시");

        store.ListNames().Should().NotContain("임시");
        (await store.LoadAsync("임시")).Should().BeNull();
    }

    [Fact]
    public async Task Delete_UsesConfiguredFileDeleteForJsonScreen()
    {
        var deletedPaths = new List<string>();
        var store = new InfoScreenStore(_dir, settings: null, deleteFile: path =>
        {
            deletedPaths.Add(path);
            File.Delete(path);
            return true;
        });
        await store.SaveAsync("JsonDelete", new InfoScreenDto("delete me"));

        var deleted = store.Delete("JsonDelete");

        deleted.Should().BeTrue();
        deletedPaths.Should().ContainSingle(path => path.EndsWith("JsonDelete.json", StringComparison.Ordinal));
        store.ListNames().Should().NotContain("JsonDelete");
    }

    [Fact]
    public async Task Delete_RemovesLegacyEsiFromConfiguredWorkingFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), $"Axicultus_LegacyInfoDelete_{Guid.NewGuid():N}");
        try
        {
            var settings = new SettingsService(new SettingsServiceOptions(
                Path.Combine(root, "settings.json"),
                Path.Combine(root, "Backups")));
            settings.Set(AxicultusSettingKeys.WorkingFolder, root);
            var legacyPath = Path.Combine(root, "InfoScreens", "A", "LegacyDelete.esi");
            Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
            await File.WriteAllTextAsync(legacyPath, "[1]\nLegacy delete");
            var deletedPaths = new List<string>();
            var store = new InfoScreenStore(_dir, settings, path =>
            {
                deletedPaths.Add(path);
                File.Delete(path);
                return true;
            });

            var deleted = store.Delete(Path.Combine("A", "LegacyDelete"));

            deleted.Should().BeTrue();
            deletedPaths.Should().ContainSingle(path => path == legacyPath);
            File.Exists(legacyPath).Should().BeFalse();
            store.ListNames().Should().NotContain(Path.Combine("A", "LegacyDelete"));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
