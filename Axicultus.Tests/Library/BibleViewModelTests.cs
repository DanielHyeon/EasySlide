using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Library;

public class BibleViewModelTests
{
    [Fact]
    public async Task EnterStartsNewSearchWhilePreviousReaderIsFinishing()
    {
        using var fixture = TempBibleSettings.Create();
        using var release = new System.Threading.ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv], Books = [new BibleBook(1, "Genesis")],
            SearchOverride = text =>
            {
                if (text == "old")
                {
                    entered.SetResult();
                    if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                }
                return new BiblePassageResult(text, [], false, false);
            }
        };
        var view = new BibleViewModel(fixture.Settings, repository);
        await view.LoadAsync();
        view.SearchText = "old";
        var previous = view.SearchCommand.ExecuteAsync(null);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            view.SearchText = "new";
            view.SearchCommand.CanExecute(null).Should().BeTrue();
            await view.SearchCommand.ExecuteAsync(null);
        }
        finally { release.Set(); await previous; }
        view.PassageText.Should().Be("new");
        view.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task StartupAndTabSelectionShareThePendingCatalogReadAndUseLatestVerseDisplay()
    {
        using var fixture = TempBibleSettings.Create();
        using var release = new System.Threading.ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv], Books = [new BibleBook(1, "Genesis")],
            BeforeGetVersions = () =>
            {
                entered.SetResult();
                if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            },
        };
        var view = new BibleViewModel(fixture.Settings, repository);
        var startup = view.LoadAsync();
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            view.LoadAsync().Should().BeSameAs(startup);
            view.ShowVerses = false;
        }
        finally
        {
            release.Set();
            await startup;
        }

        repository.LoadBookCallCount.Should().Be(1);
        repository.LastLoadedShowVerses.Should().BeFalse();
        view.SelectedBook!.Number.Should().Be(1);
        view.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task LoadAsync_DerivesWorkingFolderAndLoadsFirstVersionBooks()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
        };
        var sut = new BibleViewModel(fixture.Settings, repository);

        await sut.LoadAsync();

        sut.WorkingFolder.Should().Be(Path.GetFullPath(fixture.WorkingFolder));
        sut.Versions.Should().ContainSingle().Which.Name.Should().Be("KJV");
        sut.Books.Should().ContainSingle().Which.Name.Should().Be("Genesis");
        sut.SelectedVersion.Should().Be(fixture.Kjv);
        sut.SelectedBook.Should().Be(new BibleBook(1, "Genesis"));
    }

    [Fact]
    public async Task LoadAsync_UsesRuntimeLegacyWorkingFolderFallback()
    {
        var root = Path.Combine(Path.GetTempPath(), $"Axicultus_BibleFallback_{Guid.NewGuid():N}");
        try
        {
            var legacyRoot = Path.Combine(root, "LegacyRoot");
            Directory.CreateDirectory(legacyRoot);
            var settings = new SettingsService(new SettingsServiceOptions(
                Path.Combine(root, "settings.json"),
                Path.Combine(root, "Backups"),
                legacyRoot));
            var version = new BibleVersion(
                0,
                "KJV",
                "King James",
                "Public domain",
                "kjv.db",
                Path.Combine(legacyRoot, "HolyBibles", "kjv.db"),
                1,
                80,
                SupportsPartialWordSearch: false);
            var repository = new FakeBibleRepository
            {
                Versions = [version],
                Books = [new BibleBook(1, "Genesis")],
            };
            var sut = new BibleViewModel(settings, repository);

            await sut.LoadAsync();

            sut.WorkingFolder.Should().Be(Path.GetFullPath(legacyRoot));
            sut.SelectedVersion.Should().Be(version);
            sut.Books.Should().ContainSingle().Which.Name.Should().Be("Genesis");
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
    public async Task LoadAsync_LoadsCurrentBookTextLikeFrmMainBibleTab()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 20)],
                IsSequential: true,
                WasLimited: false),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);

        await sut.LoadAsync();

        sut.PassageText.Should().Be("1:1 In the beginning");
        repository.LastLoadedBookNumber.Should().Be(1);
        repository.LastLoadedShowVerses.Should().BeTrue();
    }

    [Fact]
    public async Task ChangingSelectedBook_LoadsBookTextImmediatelyLikeBookLookupChanged()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var exodus = new BibleBook(2, "Exodus");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis"), exodus],
            LoadedBook = new BiblePassageResult(
                "2:1 Now these are the names",
                [new BibleVerseLocation(0, 2, 1, 1, 0, 27)],
                IsSequential: true,
                WasLimited: false),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        repository.ResetLoadBookTracking();

        sut.SelectedBook = exodus;

        sut.PassageText.Should().Be("2:1 Now these are the names");
        repository.LastLoadedBookNumber.Should().Be(2);
        repository.LoadBookCallCount.Should().Be(1);
    }

    [Fact]
    public async Task SwitchingVersionKeepsTheBookAndLoadsItsTextEvenWhenBookNamesMatch()
    {
        using var fixture = TempBibleSettings.Create();
        var exodus = new BibleBook(2, "Exodus");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv, fixture.Niv],
            Books = [new BibleBook(1, "Genesis"), exodus],
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        sut.SelectedBrowserBook = exodus;
        repository.ResetLoadBookTracking();
        repository.LoadedBook = new("second translation", [], true, false);

        sut.SelectedVersion = fixture.Niv;

        sut.SelectedBrowserBook.Should().Be(exodus);
        repository.LastLoadedBookNumber.Should().Be(2);
        repository.LoadBookCallCount.Should().Be(1);
        sut.PassageText.Should().Be("second translation");
        sut.SelectedSelection.IdString.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangingShowVerses_ReloadsCurrentBookLikeBiblesShowVerses()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 16)],
                IsSequential: true,
                WasLimited: false),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        repository.ResetLoadBookTracking();

        sut.ShowVerses = false;

        repository.LastLoadedBookNumber.Should().Be(1);
        repository.LastLoadedShowVerses.Should().BeFalse();
        repository.LoadBookCallCount.Should().Be(1);
    }

    [Fact]
    public async Task LoadAsync_WhenRepositoryFails_ReportsValidationAndClearsState()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            GetVersionsException = new InvalidOperationException("broken bible database"),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);

        await sut.LoadAsync();

        sut.Versions.Should().BeEmpty();
        sut.Books.Should().BeEmpty();
        sut.SelectedVersion.Should().BeNull();
        sut.SelectedBook.Should().BeNull();
        sut.PassageText.Should().BeEmpty();
        sut.SelectedSelection.IdString.Should().BeEmpty();
        sut.ValidationMessage.Should().Contain("성경 데이터를 불러오지 못했습니다")
            .And.Contain("broken bible database");
        sut.IsBusy.Should().BeFalse();
        sut.LoadSelectedBookCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task ExpandSelectionBody_DelegatesToRepositoryWithWorkingFolder_WhateverTheShowVersesTick()
    {
        // The browse pane's "show verses" tick has no part in the projected text: the repository is not told about it.
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            ExpandedBody = "1:1 In the beginning",
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        sut.ShowVerses = false;

        var body = sut.ExpandSelectionBody("0;kjv.db;;1;1;1;1;1;");

        body.Should().Be("1:1 In the beginning");
        repository.LastExpandWorkingFolder.Should().Be(Path.GetFullPath(fixture.WorkingFolder));
        repository.LastExpandIdString.Should().Be("0;kjv.db;;1;1;1;1;1;");
    }

    [Fact]
    public void ExpandSelectionBody_EmptyId_ReturnsEmptyWithoutCallingRepository()
    {
        using var fixture = TempBibleSettings.Create();
        var repository = new FakeBibleRepository { ExpandedBody = "돌려주면 안 되는 본문" };
        var sut = new BibleViewModel(fixture.Settings, repository);

        sut.ExpandSelectionBody("   ").Should().BeEmpty();
        repository.LastExpandIdString.Should().BeNull(); // 빈 IdString 은 저장소 호출 전에 차단.
    }

    [Fact]
    public async Task SearchAsync_UsesSelectedVersionAndShowsResultSummary()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            SearchResult = new BiblePassageResult(
                "Genesis 1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 28)],
                IsSequential: false,
                WasLimited: false),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        sut.SearchText = "beginning";

        await sut.SearchAsync();

        repository.LastSearchText.Should().Be("beginning");
        repository.LastSearchBook.Should().BeNull();
        sut.SearchSelectedBookOnly = true;
        await sut.SearchAsync();
        repository.LastSearchBook.Should().Be(1);
        await sut.QuickFindAsync("the light");
        repository.LastSearchText.Should().Be("the light");
        repository.LastSearchMode.Should().Be(BibleSearchMatchMode.ExactPhrase);
        repository.LastSearchBook.Should().BeNull();
        sut.SearchSelectedBookOnly.Should().BeTrue();
        sut.SearchText.Should().Be("beginning");
        sut.PassageText.Should().Be("Genesis 1:1 In the beginning");
        sut.StatusMessage.Should().Be("1개 구절을 찾았습니다.");
        sut.SelectedBrowserBook!.Name.Should().Be("검색 결과:");
        sut.SelectedBrowserBook = sut.Books[0];
        sut.BrowserBooks.Should().Equal(sut.Books);
        sut.SelectedBrowserBook.Should().Be(sut.Books[0]);
    }

    [Fact]
    public async Task BuildSelection_UsesCurrentTextSelectionAndRaisesSelectedEvent()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var selection = new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1 (KJV)");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 20)],
                IsSequential: true,
                WasLimited: false),
            Selection = selection,
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        BibleSelectionChangedEventArgs? raised = null;
        sut.SelectionChanged += (_, args) => raised = args;
        await sut.LoadAsync();
        await sut.LoadSelectedBookAsync();

        var selected = sut.BuildSelection(selectionStart: 3, selectionLength: 8);

        selected.Should().Be(selection);
        sut.SelectedPassageTitle.Should().Be("Genesis 1:1 (KJV)");
        sut.SelectedPassageId.Should().Be("0;kjv.db;;1;1;1;1;1;");
        raised.Should().NotBeNull();
        raised!.Selection.Should().Be(selection);
    }

    [Fact]
    public async Task TrySelectVerseAtOffset_ClicksSingleVerseAndSnapsTextSelection()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var text = "1:1 In the beginning\r\n1:2 And the earth\r\n1:3 Then God said";
        var verse1Start = text.IndexOf("1:1", StringComparison.Ordinal);
        var verse2Start = text.IndexOf("1:2", StringComparison.Ordinal);
        var verse3Start = text.IndexOf("1:3", StringComparison.Ordinal);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                text,
                [
                    new BibleVerseLocation(0, 1, 1, 1, verse1Start, verse2Start - verse1Start),
                    new BibleVerseLocation(0, 1, 1, 2, verse2Start, verse3Start - verse2Start),
                    new BibleVerseLocation(0, 1, 1, 3, verse3Start, text.Length - verse3Start),
                ],
                IsSequential: true,
                WasLimited: false),
            Selection = new BibleSelection("0;kjv.db;;1;1;2;1;2;", "Genesis 1:2 (KJV)"),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        await sut.LoadSelectedBookAsync();

        var clicked = sut.TrySelectVerseAtOffset(
            text.IndexOf("earth", StringComparison.Ordinal),
            extendSelection: false,
            out var selectionStart,
            out var selectionLength);

        clicked.Should().BeTrue();
        selectionStart.Should().Be(verse2Start);
        selectionLength.Should().Be("1:2 And the earth".Length);
        repository.LastBuildStart.Should().Be(selectionStart);
        repository.LastBuildLength.Should().Be(selectionLength);
        sut.SelectedPassageTitle.Should().Be("Genesis 1:2 (KJV)");
    }

    [Fact]
    public async Task TrySelectVerseAtOffset_ShiftClickExtendsFromAnchorToClickedVerse()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var text = "1:1 In the beginning\r\n1:2 And the earth\r\n1:3 Then God said";
        var verse1Start = text.IndexOf("1:1", StringComparison.Ordinal);
        var verse2Start = text.IndexOf("1:2", StringComparison.Ordinal);
        var verse3Start = text.IndexOf("1:3", StringComparison.Ordinal);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                text,
                [
                    new BibleVerseLocation(0, 1, 1, 1, verse1Start, verse2Start - verse1Start),
                    new BibleVerseLocation(0, 1, 1, 2, verse2Start, verse3Start - verse2Start),
                    new BibleVerseLocation(0, 1, 1, 3, verse3Start, text.Length - verse3Start),
                ],
                IsSequential: true,
                WasLimited: false),
            Selection = new BibleSelection("0;kjv.db;;1;1;1;1;3;", "Genesis 1:1-3 (KJV)"),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        await sut.LoadSelectedBookAsync();

        sut.TrySelectVerseAtOffset(
            text.IndexOf("beginning", StringComparison.Ordinal),
            extendSelection: false,
            out _,
            out _).Should().BeTrue();

        var clicked = sut.TrySelectVerseAtOffset(
            text.IndexOf("said", StringComparison.Ordinal),
            extendSelection: true,
            out var selectionStart,
            out var selectionLength);

        clicked.Should().BeTrue();
        selectionStart.Should().Be(verse1Start);
        selectionLength.Should().Be(text.Length);
        repository.LastBuildStart.Should().Be(selectionStart);
        repository.LastBuildLength.Should().Be(selectionLength);
        sut.SelectedPassageTitle.Should().Be("Genesis 1:1-3 (KJV)");
    }

    [Fact]
    public async Task MainShellBibleAdd_WithTextRange_BuildsRangeSelection()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var selection = new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1 (KJV)");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 20)],
                IsSequential: true,
                WasLimited: false),
            Selection = selection,
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        await sut.LoadSelectedBookAsync();

        var selected = Axicultus.Wpf.MainWindow.ResolveBibleSelectionForAdd(
            sut,
            selectionStart: 3,
            selectionLength: 8);

        selected.Should().Be(selection);
        repository.LastBuildStart.Should().Be(3);
        repository.LastBuildLength.Should().Be(8);
    }

    [Fact]
    public async Task MainShellBibleAdd_WithoutTextRange_UsesCurrentSelection()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var selection = new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1 (KJV)");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 20)],
                IsSequential: true,
                WasLimited: false),
            Selection = selection,
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        await sut.LoadSelectedBookAsync();
        var current = sut.BuildSelection(selectionStart: 3, selectionLength: 8);

        var selected = Axicultus.Wpf.MainWindow.ResolveBibleSelectionForAdd(
            sut,
            selectionStart: 0,
            selectionLength: 0);

        selected.Should().Be(current);
        repository.LastBuildStart.Should().Be(3);
        repository.LastBuildLength.Should().Be(8);
    }

    [Theory]
    [InlineData("steadfast love")]
    [InlineData("Mars 1:1")]
    [InlineData("요한")]
    public void MainShellBibleLookupFallback_DetectsTextSearchLikeFrmMain(string text)
        => Axicultus.Wpf.MainWindow.ShouldFallbackTypedBibleLookupToSearch(text).Should().BeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1:1-2")]
    [InlineData("12 34")]
    public void MainShellBibleLookupFallback_DoesNotSearchBlankOrNumberOnlyInput(string text)
        => Axicultus.Wpf.MainWindow.ShouldFallbackTypedBibleLookupToSearch(text).Should().BeFalse();

    [Fact]
    public async Task BuildSelection_WhenRegionTwoPreviewEnabled_UpdatesPreviewSelectionAndRaisesPreview()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var baseSelection = new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1 (KJV)");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv, fixture.Niv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 20)],
                IsSequential: true,
                WasLimited: false),
            Selection = baseSelection,
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        BibleSelectionChangedEventArgs? raised = null;
        sut.SelectionChanged += (_, args) => raised = args;
        await sut.LoadAsync();
        await sut.LoadSelectedBookAsync();
        sut.UseRegion2Preview = true;

        var selected = sut.BuildSelection(selectionStart: 3, selectionLength: 8);

        repository.LastRegion1.Should().Be(fixture.Kjv);
        repository.LastRegion2.Should().Be(fixture.Niv);
        selected.IdString.Should().Be("0;kjv.db;niv.db;1;1;1;1;1;");
        selected.Title.Should().Be("Genesis 1:1 (KJV/NIV)");
        sut.SelectedSelection.Should().Be(selected);
        sut.PreviewPassageId.Should().Be(selected.IdString);
        sut.PreviewPassageTitle.Should().Be(selected.Title);
        sut.SelectedPassageId.Should().Be(selected.IdString);
        sut.SelectedPassageTitle.Should().Be(selected.Title);
        sut.PreviewRegionSummary.Should().Be("KJV / NIV");
        raised.Should().NotBeNull();
        raised!.Selection.Should().Be(selected);
    }

    [Fact]
    public async Task BuildSelectionWithRegion2_CombinesPrimaryAndChosenSecondaryVersion()
    {
        // 우클릭 "Region 2와 함께 추가" — 드래그 선택 구절을 주 버전(KJV) + 고른 보조 버전(NIV) 이중 언어로 만든다.
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var baseSelection = new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1 (KJV)");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv, fixture.Niv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 20)],
                IsSequential: true,
                WasLimited: false),
            Selection = baseSelection,
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        await sut.LoadSelectedBookAsync();

        var dual = sut.BuildSelectionWithRegion2(selectionStart: 3, selectionLength: 8, fixture.Niv);

        dual.IdString.Should().Be("0;kjv.db;niv.db;1;1;1;1;1;");
        dual.Title.Should().Be("Genesis 1:1 (KJV/NIV)");
        sut.StatusMessage.Should().Contain("KJV / NIV");
    }

    [Fact]
    public async Task BuildSelectionWithRegion2_CanUseTheSameTranslationInBothRegions()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var baseSelection = new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1 (KJV)");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, 0, 20)],
                IsSequential: true,
                WasLimited: false),
            Selection = baseSelection,
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        await sut.LoadSelectedBookAsync();

        var dual = sut.BuildSelectionWithRegion2(selectionStart: 3, selectionLength: 8, fixture.Kjv);

        dual.IdString.Should().Be("0;kjv.db;kjv.db;1;1;1;1;1;");
        sut.SelectedSelection.Should().Be(dual);
        dual.Title.Should().Be("Genesis 1:1 (KJV/KJV)");
    }

    [Fact]
    public async Task Region2VersionOptions_ListEveryInstalledTranslation()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv, fixture.Niv],
            Books = [new BibleBook(1, "Genesis")],
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        sut.Region2VersionOptions.Should().Equal(fixture.Kjv, fixture.Niv);
        sut.SelectedVersion = fixture.Niv;
        sut.Region2VersionOptions.Should().Equal(fixture.Kjv, fixture.Niv);
    }

    [Fact]
    public async Task JumpToReference_ValidRange_SelectsVerseSpanAndRaisesEvent()
    {
        // typed-reference: "Genesis 1:1-2" 를 입력하면 책을 풀고 그 절 범위를 선택해 추가용 BibleSelection 을 돌려준다.
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var selection = new BibleSelection("0;kjv.db;;1;1;1;1;2;", "Genesis 1:1-2 (KJV)");
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis"), new BibleBook(2, "Exodus")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning\n1:2 And the earth",
                [
                    new BibleVerseLocation(0, 1, 1, 1, Start: 0, Length: 20),
                    new BibleVerseLocation(0, 1, 1, 2, Start: 21, Length: 16),
                ],
                IsSequential: true,
                WasLimited: false),
            Selection = selection,
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        BibleSelectionChangedEventArgs? raised = null;
        sut.SelectionChanged += (_, args) => raised = args;
        await sut.LoadAsync();
        sut.TypedReference = "Genesis 1:1-2";

        var result = sut.JumpToReference();

        result.Should().Be(selection);
        sut.SelectedBook.Should().Be(new BibleBook(1, "Genesis"), "참조의 책으로 선택을 옮긴다");
        repository.LastBuildStart.Should().Be(0, "시작 절(1:1)의 본문 시작 오프셋");
        repository.LastBuildLength.Should().Be(35, "up to the end of 1:2 (21+16) without the blank line that closes it, so the next verse is not selected");
        sut.LastReferenceStart.Should().Be(0);
        sut.LastReferenceLength.Should().Be(35);
        raised.Should().NotBeNull();
        raised!.Selection.Should().Be(selection);
    }

    [Fact]
    public async Task JumpToReference_AWholeChapter_SelectsItsFirstToLastVerse()
    {
        // a065: "Genesis 1" takes the whole chapter, as FrmMain BibleUserLookup does (the unified search's "시 23").
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning\n1:2 And the earth\n2:1 Thus",
                [
                    new BibleVerseLocation(0, 1, 1, 1, Start: 0, Length: 20),
                    new BibleVerseLocation(0, 1, 1, 2, Start: 21, Length: 16),
                    new BibleVerseLocation(0, 1, 2, 1, Start: 38, Length: 8),
                ],
                IsSequential: true,
                WasLimited: false),
            Selection = new BibleSelection("0;kjv.db;;1;1;1;1;2;", "Genesis 1 (KJV)"),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        sut.TypedReference = "Genesis 1";

        sut.JumpToReference().IdString.Should().NotBeEmpty();

        repository.LastBuildStart.Should().Be(0, "from 1:1");
        repository.LastBuildLength.Should().Be(35, "to the end of 1:2, the chapter's last verse; 2:1 is not taken");
    }

    [Fact]
    public async Task JumpToReference_InvalidFormat_SetsValidationAndReturnsEmpty()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv], Books = [new BibleBook(1, "Genesis")] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        sut.TypedReference = "이건구절이아님";

        var result = sut.JumpToReference();

        result.IdString.Should().BeEmpty();
        sut.ValidationMessage.Should().Contain("형식");
    }

    [Fact]
    public async Task JumpToReference_UnknownBook_SetsValidationAndReturnsEmpty()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv], Books = [new BibleBook(1, "Genesis")] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        sut.TypedReference = "Mars 1:1";

        var result = sut.JumpToReference();

        result.IdString.Should().BeEmpty();
        sut.ValidationMessage.Should().Contain("책을 찾을 수 없습니다");
    }

    // A number too big for an int threw OverflowException out of the command (a crash without a show running).
    [Fact]
    public async Task JumpToReference_ANumberTooBig_SetsValidationAndReturnsEmpty()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv], Books = [new BibleBook(1, "Genesis")] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        sut.TypedReference = "Genesis 1:99999999999";

        var result = sut.JumpToReference();

        result.IdString.Should().BeEmpty();
        sut.ValidationMessage.Should().Contain("형식");
    }

    [Fact]
    public async Task JumpToReference_VerseNotInBook_SetsValidationAndReturnsEmpty()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new BibleBook(1, "Genesis")],
            LoadedBook = new BiblePassageResult(
                "1:1 In the beginning",
                [new BibleVerseLocation(0, 1, 1, 1, Start: 0, Length: 20)],
                IsSequential: true,
                WasLimited: false),
        };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();
        sut.TypedReference = "Genesis 9:9"; // 본문에 없는 절.

        var result = sut.JumpToReference();

        result.IdString.Should().BeEmpty();
        sut.ValidationMessage.Should().Contain("구절을 찾을 수 없습니다");
    }

    [Fact]
    public void JumpToReference_NoVersionSelected_SetsValidationAndReturnsEmpty()
    {
        using var fixture = TempBibleSettings.Create();
        var repository = new FakeBibleRepository(); // LoadAsync 안 함 → SelectedVersion null.
        var sut = new BibleViewModel(fixture.Settings, repository);
        sut.TypedReference = "Genesis 1:1";

        var result = sut.JumpToReference();

        result.IdString.Should().BeEmpty();
        sut.ValidationMessage.Should().Contain("버전을 선택");
    }

    [Fact]
    public async Task RenameVersion_RenamesAndReloads_PreservingSelection()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv, fixture.Niv] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        var ok = sut.RenameVersion(fixture.Kjv, "개역개정");

        ok.Should().BeTrue();
        repository.LastRenamedFileName.Should().Be("kjv.db");
        repository.LastRenamedNewName.Should().Be("개역개정");
        sut.Versions.Should().Contain(v => v.Name == "개역개정").And.NotContain(v => v.Name == "KJV");
        sut.SelectedVersion!.FileName.Should().Be("kjv.db", "이름 변경 후 같은 버전 선택 유지");
    }

    [Fact]
    public async Task RenameVersion_DuplicateName_IsRejected_NoRepoCall()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv, fixture.Niv] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        var ok = sut.RenameVersion(fixture.Kjv, "NIV");

        ok.Should().BeFalse("이미 있는 버전 이름으로는 거부");
        repository.LastRenamedFileName.Should().BeNull("중복이면 저장소 호출 안 함");
        sut.Versions.Should().Contain(v => v.Name == "KJV");
    }

    [Fact]
    public async Task RenameVersion_UnchangedName_IsNoOpSuccess()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        var ok = sut.RenameVersion(fixture.Kjv, "KJV");

        ok.Should().BeTrue("이름이 같으면 변경 없이 성공으로 처리");
        repository.LastRenamedFileName.Should().BeNull("변경 없으면 저장소 호출 안 함");
    }

    [Fact]
    public async Task MoveVersionDown_ReordersAndPreservesSelection()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv, fixture.Niv] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        var ok = sut.MoveVersionDown(fixture.Kjv);

        ok.Should().BeTrue();
        sut.Versions.Select(v => v.FileName).Should().Equal("niv.db", "kjv.db");
        sut.SelectedVersion!.FileName.Should().Be("kjv.db", "이동 후 같은 버전 선택 유지");
    }

    [Fact]
    public async Task MoveVersionUp_AtTop_ReturnsFalse_NoChange()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv, fixture.Niv] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        var ok = sut.MoveVersionUp(fixture.Kjv);

        ok.Should().BeFalse("맨 위에서는 더 올릴 수 없음");
        sut.Versions.Select(v => v.FileName).Should().Equal("kjv.db", "niv.db");
    }

    [Fact]
    public async Task DeleteVersion_RemovesAndSelectsNeighbor()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv, fixture.Niv] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        var ok = sut.DeleteVersion(fixture.Kjv);

        ok.Should().BeTrue();
        sut.Versions.Select(v => v.Name).Should().Equal("NIV");
        sut.SelectedVersion!.FileName.Should().Be("niv.db", "삭제 후 인접 버전 선택");
    }

    [Fact]
    public async Task AddVersion_AddsAndSelectsNewVersion()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv] };
        repository.Addable.Add(new BibleAddableVersion("niv.db", "NIV", IsHidden: false));
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        var ok = sut.AddVersion("niv.db", "NIV");

        ok.Should().BeTrue();
        sut.Versions.Select(v => v.Name).Should().Equal("KJV", "NIV");
        sut.SelectedVersion!.FileName.Should().Be("niv.db", "추가 후 새 버전 선택");
    }

    [Fact]
    public async Task AddVersion_DuplicateName_IsRejected()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv] };
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        var ok = sut.AddVersion("kjv2.db", "KJV");

        ok.Should().BeFalse("보이는 버전과 이름이 겹치면 거부");
        sut.Versions.Should().ContainSingle();
    }

    [Fact]
    public async Task GetAddableVersions_ReturnsRepositoryCandidates()
    {
        using var fixture = TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new FakeBibleRepository { Versions = [fixture.Kjv] };
        repository.Addable.Add(new BibleAddableVersion("niv.db", "NIV", IsHidden: false));
        repository.Addable.Add(new BibleAddableVersion("hidden.db", "임시", IsHidden: true));
        var sut = new BibleViewModel(fixture.Settings, repository);
        await sut.LoadAsync();

        sut.GetAddableVersions().Select(a => a.FileName).Should().BeEquivalentTo("niv.db", "hidden.db");
    }

    internal sealed class FakeBibleRepository : IBibleRepository // (also the main view model's tests)
    {
        public IReadOnlyList<BibleVersion> Versions { get; init; } = [];

        public IReadOnlyList<BibleBook> Books { get; init; } = [];

        public Action? BeforeGetVersions { get; init; }
        public Exception? GetVersionsException { get; init; }

        public BiblePassageResult LoadedBook { get; set; } = new("", [], IsSequential: true, WasLimited: false);

        public Func<string, BiblePassageResult>? SearchOverride { get; init; }

        public BiblePassageResult SearchResult { get; init; } = new("", [], IsSequential: false, WasLimited: false);

        public BibleSelection Selection { get; init; } = new("", "");

        public int LoadBookCallCount { get; private set; }

        public int LastLoadedBookNumber { get; private set; } = -1;

        public bool LastLoadedShowVerses { get; private set; }

        public string LastSearchText { get; private set; } = "";
        public int? LastSearchBook { get; private set; }
        public BibleSearchMatchMode LastSearchMode { get; private set; }

        public BibleVersion? LastRegion1 { get; private set; }

        public BibleVersion? LastRegion2 { get; private set; }

        // typed-reference 점프가 계산해 넘긴 본문 선택 범위(검증용).
        public int LastBuildStart { get; private set; } = -1;

        public int LastBuildLength { get; private set; } = -1;

        public string? LastRenamedFileName { get; private set; }

        public string? LastRenamedNewName { get; private set; }

        // 이름 변경이 재로드에 반영되도록 가변 작업 목록을 둔다(실제 저장소처럼).
        private List<BibleVersion>? _live;

        public IReadOnlyList<BibleVersion> GetVersions(string workingFolder)
        {
            BeforeGetVersions?.Invoke();
            if (GetVersionsException is not null)
            {
                throw GetVersionsException;
            }

            return _live ??= Versions.ToList();
        }

        public IReadOnlyList<BibleBook> GetBooks(BibleVersion version)
            => Books;

        public BiblePassageResult LoadBook(BibleVersion version, int bookNumber, bool showVerses)
        {
            LoadBookCallCount++;
            LastLoadedBookNumber = bookNumber;
            LastLoadedShowVerses = showVerses;
            return LoadedBook;
        }

        public void ResetLoadBookTracking()
        {
            LoadBookCallCount = 0;
            LastLoadedBookNumber = -1;
            LastLoadedShowVerses = false;
        }

        public BiblePassageResult Search(
            BibleVersion version,
            IReadOnlyList<BibleBook> books,
            string searchText,
            BibleSearchMatchMode matchMode,
            bool showVerses,
            int maxResults = 3000,
            int? bookNumber = null, System.Threading.CancellationToken cancellationToken = default)
        {
            LastSearchText = searchText;
            LastSearchBook = bookNumber;
            LastSearchMode = matchMode;
            return SearchOverride?.Invoke(searchText) ?? SearchResult;
        }

        public BiblePassageResult RefreshSearchVerses(BibleVersion version, IReadOnlyList<BibleBook> books, BiblePassageResult original,
            bool showVerses, System.Threading.CancellationToken cancellationToken) => original;

        public BibleSelection BuildSelection(
            BibleVersion version,
            IReadOnlyList<BibleBook> books,
            BiblePassageResult result,
            int selectionStart,
            int selectionLength,
            int maxSequentialSelection = 100,
            int maxAdHocSelection = 100)
        {
            LastBuildStart = selectionStart;
            LastBuildLength = selectionLength;
            return Selection;
        }

        public BibleSelection ChangeSelectionVersions(
            string currentTitle,
            string currentIdString,
            BibleVersion region1,
            BibleVersion? region2)
        {
            LastRegion1 = region1;
            LastRegion2 = region2;
            if (string.IsNullOrWhiteSpace(currentIdString))
            {
                return new BibleSelection("", "");
            }

            var parts = currentIdString.Split(';');
            var tail = string.Join(';', parts[3..]);
            var baseTitle = currentTitle.Split(" (", StringSplitOptions.None)[0];
            var suffix = region2 is null ? region1.Name : $"{region1.Name}/{region2.Name}";
            return new BibleSelection(
                $"{parts[0]};{region1.FileName};{region2?.FileName ?? ""};{tail}",
                $"{baseTitle} ({suffix})");
        }

        // 성경 본문 확장(ExpandSelection) 위임 검증용 — 넘겨받은 인자를 기록하고 미리 정한 본문을 돌려준다.
        public string ExpandedBody { get; init; } = "";

        public string? LastExpandWorkingFolder { get; private set; }

        public string? LastExpandIdString { get; private set; }

        public string ExpandSelection(string workingFolder, string idString)
        {
            LastExpandWorkingFolder = workingFolder;
            LastExpandIdString = idString;
            return ExpandedBody;
        }

        public bool RenameVersion(string workingFolder, string fileName, string newName)
        {
            LastRenamedFileName = fileName;
            LastRenamedNewName = newName;
            _live ??= Versions.ToList();
            var index = _live.FindIndex(v => v.FileName == fileName);
            if (index < 0 || string.IsNullOrWhiteSpace(newName))
            {
                return false;
            }

            _live[index] = _live[index] with { Name = newName.Trim() };
            return true;
        }

        // 추가 후보(관리 UI 가 GetAddableVersions 로 받는 목록) — 테스트에서 설정.
        public List<BibleAddableVersion> Addable { get; } = new();

        public bool ReorderVersions(string workingFolder, IReadOnlyList<string> orderedFileNames)
        {
            _live ??= Versions.ToList();
            if (orderedFileNames is null || orderedFileNames.Count == 0)
            {
                return false;
            }

            // 주어진 파일 순서대로 보이는 버전을 재배열(매칭 안 되는 파일은 무시).
            var reordered = orderedFileNames
                .Select(file => _live.FirstOrDefault(v => v.FileName == file))
                .Where(v => v is not null)
                .Select(v => v!)
                .ToList();
            if (reordered.Count == 0)
            {
                return false;
            }

            // 순서에 없던 보이는 버전은 뒤에 그대로 붙인다.
            reordered.AddRange(_live.Where(v => !reordered.Contains(v)));
            _live.Clear();
            _live.AddRange(reordered);
            return true;
        }

        public bool DeleteVersion(string workingFolder, string fileName)
        {
            _live ??= Versions.ToList();
            var index = _live.FindIndex(v => v.FileName == fileName);
            if (index < 0)
            {
                return false;
            }

            _live.RemoveAt(index);
            return true;
        }

        public IReadOnlyList<BibleAddableVersion> GetAddableVersions(string workingFolder)
            => Addable;

        public bool AddVersion(string workingFolder, string fileName, string name)
        {
            if (string.IsNullOrWhiteSpace(fileName) || string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            _live ??= Versions.ToList();
            _live.Add(new BibleVersion(_live.Count, name.Trim(), "", "", fileName, fileName, 1, 80, SupportsPartialWordSearch: false));
            Addable.RemoveAll(a => a.FileName == fileName);
            return true;
        }
    }

    internal sealed class TempBibleSettings : IDisposable
    {
        private TempBibleSettings(string root)
        {
            Root = root;
            WorkingFolder = Path.Combine(root, "Work");
            Directory.CreateDirectory(WorkingFolder);
            Settings = new SettingsService(new SettingsServiceOptions(
                Path.Combine(root, "settings.json"),
                Path.Combine(root, "SettingsBackups")));
            Kjv = new BibleVersion(0, "KJV", "King James", "Public domain", "kjv.db", Path.Combine(WorkingFolder, "HolyBibles", "kjv.db"), 1, 80, SupportsPartialWordSearch: false);
            Niv = new BibleVersion(1, "NIV", "New International", "Licensed", "niv.db", Path.Combine(WorkingFolder, "HolyBibles", "niv.db"), 2, 80, SupportsPartialWordSearch: true);
        }

        public string Root { get; }

        public string WorkingFolder { get; }

        public ISettingsService Settings { get; }

        public BibleVersion Kjv { get; }

        public BibleVersion Niv { get; }

        public static TempBibleSettings Create()
            => new(Path.Combine(Path.GetTempPath(), $"Axicultus_BibleVm_{Guid.NewGuid():N}"));

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch
            {
            }
        }
    }
}
