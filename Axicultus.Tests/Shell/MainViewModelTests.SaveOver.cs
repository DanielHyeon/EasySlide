using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120, the user's decision of 2026-12-25: a list is saved over another one of its name only after a question.
public partial class MainViewModelTests
{
    private static string SaveOtherList(TempSettingsFolder folder, string name, string format = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ListFile(folder, name))!);
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, format, "", [new("D99", "other", "", "")]).Save(ListFile(folder, name));
        return File.ReadAllText(ListFile(folder, name));
    }

    // The open list under another list's name, and the rows that lost their name with the working folder (the operator is told to
    // save them under one).
    [Theory]
    [InlineData("Advent", false)]
    [InlineData("  advent ", false)]
    [InlineData("ADVENT", true)]
    public async Task AListIsNotSavedOverAnotherOfItsName_WhenTheAnswerIsNo(string typed, bool unnamed)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        string other = SaveOtherList(folder, "Advent"), own = File.ReadAllText(ListFile(folder, "주일"));
        using var app = ListApp(folder);
        if (unnamed) app.AddTextItem("row");
        else await app.LoadWorshipListAsync("주일");
        var (status, name, unsaved) = (app.StatusText, app.CurrentWorshipListName, app.WorshipListHasUnsavedChanges);
        var asked = new List<string>();

        await app.SaveWorshipListAsync(typed, taken => { asked.Add(taken); return false; });

        asked.Should().Equal(["Advent"], "the list is named as it is on the disk");
        File.ReadAllText(ListFile(folder, "Advent")).Should().Be(other);
        File.ReadAllText(ListFile(folder, "주일")).Should().Be(own);
        (app.StatusText, app.CurrentWorshipListName, app.WorshipListHasUnsavedChanges).Should().Be((status, name, unsaved));
        app.HasUnnamedWorshipListChanges.Should().Be(unnamed);

        await app.SaveWorshipListAsync(typed); // nobody to ask: it is not replaced, and that is said
        File.ReadAllText(ListFile(folder, "Advent")).Should().Be(other);
        app.StatusText.Should().Be(UiText.Format("MainViewModel", "NameExists", "Advent"));
    }

    // Yes: the list becomes the one on screen with its look; also one that was opened here before and changed elsewhere since.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AListIsSavedOverAnotherOfItsName_WhenTheAnswerIsYes(bool openedBefore)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "16=13>", new ServiceListEntry("D12", "x", "", ""));
        SaveOtherList(folder, "Advent", "16=21>");
        using var app = ListApp(folder);
        if (openedBefore)
        {
            await app.LoadWorshipListAsync("Advent");
            new ServiceListDocument(ServiceListDocument.CurrentVersion, null, "16=21>", "", [new("D98", "newer", "", "")]).Save(ListFile(folder, "Advent"));
        }
        await app.LoadWorshipListAsync("주일");

        await app.SaveWorshipListAsync("advent", _ => true);

        Directory.GetFiles(Path.GetDirectoryName(ListFile(folder, "x"))!).Select(Path.GetFileName).Should().BeEquivalentTo(["Advent.json", "주일.json"]);
        var saved = ServiceListDocument.Read(File.ReadAllText(ListFile(folder, "Advent")));
        saved.Items.Select(row => row.ItemId).Should().Equal("D12");
        saved.FormatData.Should().Contain("16=13>");
        app.CurrentWorshipListName.Should().Be("Advent");
        app.SavedWorshipListNames.Should().Contain("Advent");
        app.AddTextItem("row");
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        ServiceListDocument.Read(File.ReadAllText(ListFile(folder, "Advent"))).Items.Should().HaveCount(2, "it is the open list now");
    }

    [Theory]
    [InlineData("Sunday")]
    [InlineData(" sunDAY ")]
    public async Task TheOpenListUnderItsOwnName_AndANewName_AreSavedWithoutAQuestion(string own)
    {
        using var folder = TempSettingsFolder.Create();
        SaveOtherList(folder, "Sunday");
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("Sunday");
        app.LoadQueue([new LiveQueueItem("text:1", "row", LiveItemKinds.Notice) { Lyrics = "row" }]);
        Func<string, bool> never = _ => throw new InvalidOperationException("asked");

        await app.SaveWorshipListAsync(own, never);
        ServiceListDocument.Read(File.ReadAllText(ListFile(folder, "Sunday"))).Items.Select(row => row.Title).Should().Equal("row");
        app.CurrentWorshipListName.Should().Be("Sunday");
        await app.SaveWorshipListAsync("New", never);
        app.CurrentWorshipListName.Should().Be("New");
        await app.QuickSaveWorshipListAsync();
        File.Exists(ListFile(folder, "New")).Should().BeTrue();
    }

    // A list that was open here and is deleted elsewhere since leaves its name free: the rows are saved under it, not beside it.
    [Fact]
    public async Task AListUnderTheNameOfOneDeletedElsewhere_IsSavedUnderIt()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        SaveOtherList(folder, "Advent");
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("Advent");
        await app.LoadWorshipListAsync("주일");
        File.Delete(ListFile(folder, "Advent"));

        await app.SaveWorshipListAsync("Advent");

        app.CurrentWorshipListName.Should().Be("Advent");
        ServiceListDocument.Read(File.ReadAllText(ListFile(folder, "Advent"))).Items.Select(row => row.ItemId).Should().Equal("D12");
    }

    // The name of an imported list, and of one just emptied, is on no file until the first save. A list that another program
    // saved under it meanwhile is not that list: the rows go beside it, as when a list was changed there.
    [Theory]
    [InlineData("import")]
    [InlineData("emptied")]
    public async Task AListThatAppearedUnderTheNameOfOneWithoutAFile_IsNotWrittenOver(string how)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        using var app = ListApp(folder);
        if (how == "import")
            await app.OpenLegacySessionAsync("New", File.ReadAllText(ListFile(folder, "주일")), importCopy: true);
        else
        {
            await app.LoadWorshipListAsync("주일");
            app.ArchiveAndClearCurrentWorshipList();
        }
        string name = app.CurrentWorshipListName, other = SaveOtherList(folder, name);

        app.AddTextItem("row");
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();

        File.ReadAllText(ListFile(folder, name)).Should().Be(other);
        app.CurrentWorshipListName.Should().Be(name + " (WPF)");
        ServiceListDocument.Read(File.ReadAllText(ListFile(folder, name + " (WPF)"))).Items.Select(row => row.Title).Should().Contain("row");
    }

    // The copy's name was open here before and its file is deleted elsewhere since: the copy is a new file all the same.
    [Fact]
    public async Task TheCopyOfAListChangedElsewhere_IsWrittenAlsoUnderANameThatWasOpenBefore()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        SaveOtherList(folder, "주일 (WPF)");
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일 (WPF)");
        await app.LoadWorshipListAsync("주일");
        File.Delete(ListFile(folder, "주일 (WPF)"));
        string other = SaveOtherList(folder, "주일");
        app.AddTextItem("mine");

        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue(app.StatusText);

        app.CurrentWorshipListName.Should().Be("주일 (WPF)");
        ServiceListDocument.Read(File.ReadAllText(ListFile(folder, "주일 (WPF)"))).Items.Select(row => row.Title).Should().Contain("mine");
        File.ReadAllText(ListFile(folder, "주일")).Should().Be(other);
    }

    // The rows on screen have no format of their own, or no name: the look on the screen replaces the old list's all the same.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AListSavedOverAnother_TakesTheLookOnTheScreen_AlsoWithoutAFormatOfItsOwn(bool unnamed)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        SaveOtherList(folder, "Advent", "16=21>");
        using var app = ListApp(folder);
        if (unnamed) app.AddTextItem("row");
        else await app.LoadWorshipListAsync("주일");

        await app.SaveWorshipListAsync("Advent", _ => true);

        var saved = ServiceListDocument.Read(File.ReadAllText(ListFile(folder, "Advent")));
        saved.FormatData.Should().NotBe("16=21>").And.NotBeNullOrEmpty();
        saved.Items.Should().ContainSingle().Which.ItemId.Should().NotBe("D99");
    }

    // Yes is the answer for the list the question was about. What another program made of it meanwhile is not replaced.
    [Theory]
    [InlineData("changed")]
    [InlineData("deleted")]
    [InlineData("deleted and made anew")]
    public async Task AListThatChangesWhileTheQuestionIsOpen_IsNotReplaced(string how)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        SaveOtherList(folder, "Advent");
        using var app = ListApp(folder);
        app.AddTextItem("mine");
        string? there = null;

        await app.SaveWorshipListAsync("Advent", _ =>
        {
            if (how != "changed") File.Delete(ListFile(folder, "Advent"));
            if (how == "deleted") return true;
            new ServiceListDocument(ServiceListDocument.CurrentVersion, null, "", "", [new("D98", "newer", "", "")]).Save(ListFile(folder, "Advent"));
            there = File.ReadAllText(ListFile(folder, "Advent"));
            return true;
        });

        Directory.GetFiles(Path.GetDirectoryName(ListFile(folder, "x"))!, "*.json").Select(Path.GetFileNameWithoutExtension)
            .Should().BeEquivalentTo(how == "deleted" ? ["주일"] : ["Advent", "주일"]);
        if (there is not null) File.ReadAllText(ListFile(folder, "Advent")).Should().Be(there);
        app.Queue.Select(row => row.Title).Should().Equal("mine");
        app.CurrentWorshipListName.Should().BeEmpty();
        app.WorshipListHasUnsavedChanges.Should().BeTrue();
        app.HasUnnamedWorshipListChanges.Should().BeTrue();
        app.StatusText.Should().Be(UiText.Format("MainViewModel", "ListChangedMeanwhile", "Advent"));

        if (there is null) return;
        await app.SaveWorshipListAsync("Advent", _ => true); // asked again, about the list as it is now
        ServiceListDocument.Read(File.ReadAllText(ListFile(folder, "Advent"))).Items.Select(row => row.Title).Should().Equal("mine");
    }

    // The list cannot be read when the question comes: what is there is not known, so Yes does not replace it.
    [Fact]
    public async Task AListThatIsHeldWhenTheQuestionComes_IsNotReplaced()
    {
        using var folder = TempSettingsFolder.Create();
        string other = SaveOtherList(folder, "Advent");
        using var app = ListApp(folder);
        app.AddTextItem("mine");
        using (var held = new FileStream(ListFile(folder, "Advent"), FileMode.Open, FileAccess.Read, FileShare.None))
            await app.SaveWorshipListAsync("Advent", _ => { held.Dispose(); return true; });
        File.ReadAllText(ListFile(folder, "Advent")).Should().Be(other);
        app.WorshipListHasUnsavedChanges.Should().BeTrue();
        app.StatusText.Should().Be(UiText.Format("MainViewModel", "ListChangedMeanwhile", "Advent"));
    }

    // Two saves of the open list at once: the second finds nothing left to save, and says nothing. (Nobody asked to replace a list.)
    [Fact]
    public async Task ASaveThatFindsNothingLeftToSave_LeavesTheStatusAsItIs()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일");
        app.AddTextItem("mine");
        string status = app.StatusText;

        (await Task.WhenAll(app.SavePendingWorshipListChangesAsync(), app.SavePendingWorshipListChangesAsync())).Should().Equal(true, true);

        app.HasPendingWorshipListSave.Should().BeFalse();
        app.StatusText.Should().Be(status);
    }

    // The open list turns out changed elsewhere while the question is open: its rows go beside it, and Yes replaces nothing. Both are said.
    [Fact]
    public async Task TheOpenListGoesToACopyWhileTheQuestionIsOpen_AndTheStatusSaysTheOtherWasNotReplaced()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        string advent = SaveOtherList(folder, "Advent");
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일");
        app.AddTextItem("mine");
        SaveOtherList(folder, "주일");
        Task pending = Task.CompletedTask;

        await app.SaveWorshipListAsync("Advent", _ => { pending = app.SavePendingWorshipListChangesAsync(); return true; });
        await pending;

        app.CurrentWorshipListName.Should().Be("주일 (WPF)");
        File.ReadAllText(ListFile(folder, "Advent")).Should().Be(advent);
        app.StatusText.Should().Be(UiText.Format("MainViewModel", "ListChangedElsewhereSavedAsCopy", "주일", "주일 (WPF)")
            + " " + UiText.Format("MainViewModel", "ListNotReplaced", "Advent"));
    }
}
