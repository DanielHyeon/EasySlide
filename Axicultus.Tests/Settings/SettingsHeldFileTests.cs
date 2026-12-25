using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Settings;

/// <summary>
/// a120, the second review: a settings or caption look file that is held, half written or broken at the start gives way
/// neither to the defaults nor to what the program writes by itself; what the operator chose meanwhile stays.
/// </summary>
public sealed class SettingsHeldFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"Axicultus_Held_{Guid.NewGuid():N}");
    private string File_ => Path.Combine(_folder, "settings.json");
    private string Look => Path.Combine(_folder, "caption-style.json");

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private SettingsService Open() => new(new SettingsServiceOptions(File_, Path.Combine(_folder, "Backups")));
    private CaptionSession OpenLook() => new(new LiveSessionService().ForCaptions(), null, Look);
    private string[] Kept(string of = "settings") => Directory.GetFiles(_folder, of + ".invalid-*.json");

    private static FileStream Hold(string file) => new(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    private static FileStream LetReadOnly(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.Read);

    // The church's file, held while the program starts and while held(settings) runs.
    private SettingsService StartHeld(Action<SettingsService>? held = null, Action<SettingsService>? before = null)
    {
        var first = Open();
        first.Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        first.Set(AxicultusSettingKeys.JumpToA, 3).Succeeded.Should().BeTrue();
        first.SetShortcutOverride("live.previous", "Ctrl+J").Succeeded.Should().BeTrue();
        before?.Invoke(first);
        using var hold = Hold(File_);
        var settings = Open();
        settings.LoadProblem.Should().NotBeNull();
        held?.Invoke(settings);
        return settings;
    }

    // The file can be read by then and not replaced: the values go back to those of the start, the defaults.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AResetOrImportThatFailedAfterAHeldStart_DoesNotOpenTheWayForTheDefaults(bool import)
    {
        string export = Path.Combine(_folder, "export.json");
        var settings = StartHeld(before: first => first.ExportAsync(export).GetAwaiter().GetResult());
        using (LetReadOnly(File_))
            (import ? await settings.ImportAsync(export) : settings.RestoreDefaults()).Succeeded.Should().BeFalse();

        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();

        foreach (var service in new[] { settings, Open() })
        {
            service.Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
            service.Get(AxicultusSettingKeys.JumpToA).Should().Be(3);
            service.Get(AxicultusSettingKeys.MediaMuted).Should().BeTrue();
        }
    }

    // A synchronizer deletes the file and puts the new one in its place: at that moment there is none.
    [Fact]
    public void AFileThatWasAwayForAMomentAtTheStart_IsNotReplacedByTheDefaults()
    {
        Open().Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        File.Move(File_, File_ + ".away");
        var settings = Open();
        settings.LoadProblem.Should().BeNull("a first start looks the same");
        File.Move(File_ + ".away", File_);
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        Open().Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
        Open().Get(AxicultusSettingKeys.MediaMuted).Should().BeTrue();
    }

    // Written in place by another program (a restore, a copy) while the program starts.
    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(0, true)] // whole again within the tries: read at once
    [InlineData(2, true)]
    public async Task AFileThatIsBeingWritten_IsHeldAndNotBroken(int part, bool soonDone)
    {
        Open().Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        byte[] whole = File.ReadAllBytes(File_);
        int half = part == 0 ? 0 : whole.Length / part;
        var writer = new FileStream(File_, FileMode.Create, FileAccess.Write, FileShare.Read);
        writer.Write(whole, 0, half);
        writer.Flush();
        void Finish() { writer.Write(whole, half, whole.Length - half); writer.Dispose(); }

        var finish = soonDone ? Task.Run(async () => { await Task.Delay(60); Finish(); }) : Task.CompletedTask;
        var settings = Open();
        await finish;
        if (!soonDone) Finish();

        (settings.LoadProblem is null).Should().Be(soonDone);
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        Open().Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
        Kept().Should().BeEmpty();
    }

    // Edited by hand: a name twice is not settings; the program starts and the file is kept.
    [Theory]
    [InlineData("{\"general\":{\"jumpToA\":7},\"general\":{\"jumpToB\":8}}")]
    [InlineData("{\"general\":{\"jumpToA\":7,\"jumpToA\":8}}")]
    [InlineData("{\"shortcuts\":{\"live.next\":\"Ctrl+K\",\"live.next\":\"Ctrl+J\"}}")]
    public async Task AFileWithANameTwice_IsKeptBesideAndTold_AndTheProgramStarts(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, json);
        var settings = Open();
        settings.LoadProblem.Should().Contain(Kept().Should().ContainSingle().Subject);
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        File.WriteAllText(File_ + ".import", json);
        await settings.Invoking(s => s.ImportAsync(File_ + ".import")).Should().NotThrowAsync();
    }

    [Theory]
    [InlineData("set")]
    [InlineData("set of values")]
    [InlineData("options window")]
    [InlineData("reset of the output looks")] // one draft, all of it equal to what is in use
    [InlineData("reset in the options window")]
    public void ADefaultChosenWhileTheFileIsHeld_IsTheOperatorsChoice(string how)
    {
        var size = AxicultusSettingKeys.LyricsMonitorFontSize;
        var settings = StartHeld(held =>
        {
            if (how == "set") held.Set(size, size.DefaultValue);
            else if (how == "set of values") held.SetValues(new Dictionary<string, object> { [size.Id] = size.DefaultValue });
            else
            {
                var draft = held.BeginEdit();
                if (how == "options window") { draft.Set(size, 60); draft.Set(size, size.DefaultValue); }
                else if (how == "reset of the output looks") LyricsAppearanceTemplate.Defaults.ApplyTo(draft);
                else draft.RestoreDefaults();
                draft.CommitEdit();
            }
        }, before: first => first.Set(size, 90));

        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();

        settings.Get(size).Should().Be(size.DefaultValue);
        Open().Get(size).Should().Be(size.DefaultValue);
        Open().Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
        Open().Get(AxicultusSettingKeys.JumpToA).Should().Be(how == "reset in the options window" ? AxicultusSettingKeys.JumpToA.DefaultValue : 3);
        Open().Current.Shortcuts.ContainsKey("live.previous").Should().Be(how != "reset in the options window");
    }

    // A shortcut of the operator's that the file has and the defaults do not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShortcutTakenAwayWhileTheFileIsHeld_StaysAway(bool options)
    {
        var settings = StartHeld(held =>
        {
            var target = options ? held.BeginEdit() : held;
            target.ResetShortcutOverride("live.previous");
            if (options) target.CommitEdit();
        }, before: first => first.SetShortcutOverride("live.next", "Ctrl+N"));
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        Open().Current.Shortcuts.Should().Equal(new Dictionary<string, string> { ["live.next"] = "Ctrl+N" });
    }

    [Fact]
    public void AResetAfterAHeldStart_KeepsWhatTheOperatorChoseMeanwhileOfTheKeptSettings()
    {
        var settings = StartHeld(held => held.Set(AxicultusSettingKeys.CurrentWorshipListName, "Easter"));
        settings.RestoreDefaults().Succeeded.Should().BeTrue();
        Open().Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Easter");
    }

    // The operator asked for the whole change during the show, so nothing of it waits.
    [Fact]
    public void AResetAfterAHeldStartDuringAShow_IsMadeAtOnce()
    {
        var settings = StartHeld();
        settings.ShowRuns = () => true;
        settings.RestoreDefaults().Succeeded.Should().BeTrue();
        settings.Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
    }

    [Fact]
    public async Task AnImportAfterAHeldStart_IsWholeAsAnyOther()
    {
        string export = Path.Combine(_folder, "export.json");
        var settings = StartHeld(before: first =>
        {
            first.ExportAsync(export).GetAwaiter().GetResult();
            first.Set(AxicultusSettingKeys.CurrentWorshipListName, "Easter");
        });
        (await settings.ImportAsync(export)).Succeeded.Should().BeTrue();
        Open().Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
    }

    // A reset that failed is not made, so it is no change of this run either.
    [Fact]
    public void AResetThatFailedWhileTheFileWasHeld_LeavesTheFilesSettings()
    {
        var settings = StartHeld(held =>
        {
            held.Set(AxicultusSettingKeys.JumpToB, 9);
            held.RestoreDefaults().Succeeded.Should().BeFalse();
        });
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        Open().Get(AxicultusSettingKeys.JumpToA).Should().Be(3);
        Open().Get(AxicultusSettingKeys.JumpToB).Should().Be(9);
    }

    // A synchronizer that may delete or rename the file while it is read (its handle asks for that right).
    [Fact]
    public void AFileOpenWithTheRightToDeleteIt_IsRead()
    {
        Open().Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        using (OpenLook()) { }
        using (var look = OpenLook()) look.SetStyle(look.Style with { Lines = 1 });
        using var one = new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
        using var two = new FileStream(Look, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
        Open().Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
        using var again = OpenLook();
        again.Style.Lines.Should().Be(1);
    }

    // ---- the caption look ----

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    [InlineData(2, true)]
    public async Task ACaptionLookThatIsBeingWritten_IsHeldAndNotBroken(int part, bool soonDone)
    {
        Directory.CreateDirectory(_folder);
        using (var first = OpenLook()) first.SetStyle(first.Style with { Size = 140, Lines = 1 });
        byte[] whole = File.ReadAllBytes(Look);
        int half = part == 0 ? 0 : whole.Length / part;
        var writer = new FileStream(Look, FileMode.Create, FileAccess.Write, FileShare.Read);
        writer.Write(whole, 0, half);
        writer.Flush();
        void Finish() { writer.Write(whole, half, whole.Length - half); writer.Dispose(); }

        var finish = soonDone ? Task.Run(async () => { await Task.Delay(60); Finish(); }) : Task.CompletedTask;
        using var session = OpenLook();
        await finish;
        if (!soonDone) Finish();

        (session.StyleNotRead is null).Should().Be(soonDone, "the console tells it");
        session.SetStyle(session.Style with { LookOpen = !session.Style.LookOpen });
        session.Style.Size.Should().Be(140);
        using var again = OpenLook();
        (again.Style.Size, again.Style.Lines).Should().Be((140, 1));
        Kept("caption-style").Should().BeEmpty();
    }

    // The audience sees the caption: the look of a file read late waits until it is hidden.
    [Fact]
    public void ACaptionLookReadLate_LeavesTheVisibleCaptionAsItIs()
    {
        Directory.CreateDirectory(_folder);
        using (var first = OpenLook()) first.SetStyle(first.Style with { Size = 140, Lines = 1, Obs = false });
        CaptionSession session;
        using (Hold(Look)) session = OpenLook();
        var before = session.Style;
        session.Publish("on air");
        session.Visible.Should().BeTrue();

        session.SetStyle(session.Style with { LookOpen = !before.LookOpen });
        session.SetStyle(session.Style with { Lines = 2 });

        session.Style.Should().Be(before with { LookOpen = !before.LookOpen, Lines = 2 }, "only what the operator changed");
        var file = OpenLook();
        (file.Style.Size, file.Style.Lines, file.Style.Obs, file.Style.LookOpen).Should().Be((140, 2, false, !before.LookOpen));
        file.Dispose();

        session.SetVisible(false);
        (session.Style.Size, session.Style.Lines, session.Style.Obs, session.Style.LookOpen).Should().Be((140, 2, false, !before.LookOpen));
        session.SetVisible(true);
        session.SetStyle(session.Style with { Size = 130 });
        session.Style.Size.Should().Be(130);
        session.Dispose();
        using var again = OpenLook();
        again.Style.Should().Be(session.Style);
    }

    // The file is held once more at the second change: that change is in the look that comes in with the hidden caption.
    [Fact]
    public void ACaptionLookReadLate_KeepsAChangeMadeWhileTheFileIsHeldAgain()
    {
        Directory.CreateDirectory(_folder);
        using (var first = OpenLook()) first.SetStyle(first.Style with { Size = 140, Lines = 1 });
        CaptionSession session;
        using (Hold(Look)) session = OpenLook();
        session.Publish("on air");
        session.SetStyle(session.Style with { LookOpen = !session.Style.LookOpen });
        using (Hold(Look)) session.SetStyle(session.Style with { Lines = 2 });

        session.SetVisible(false);

        (session.Style.Size, session.Style.Lines).Should().Be((140, 2));
        session.Dispose();
        using var again = OpenLook();
        (again.Style.Size, again.Style.Lines).Should().Be((140, 2));
    }

    // The caption goes with the end of the show: the look comes in then too.
    [Fact]
    public void ACaptionLookReadLate_ComesInWhenTheShowsEndHidesTheCaption()
    {
        Directory.CreateDirectory(_folder);
        using (var first = OpenLook()) first.SetStyle(first.Style with { Size = 140 });
        var live = new LiveSessionService();
        live.GoLive(new LiveQueueItem("t", "row", LiveItemKinds.Song), "");
        CaptionSession session;
        using (Hold(Look)) session = new CaptionSession(live.ForCaptions(), null, Look);
        session.Publish("on air");
        session.SetStyle(session.Style with { LookOpen = !session.Style.LookOpen });
        session.Style.Size.Should().NotBe(140);

        live.Stop();

        session.Visible.Should().BeFalse();
        session.Style.Size.Should().Be(140);
        session.Dispose();
    }

    // A program that writes the file can leave a name twice for a moment, as it can leave half of it.
    [Fact]
    public void AFileWithANameTwiceForAMoment_IsReadAgain()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, "{}");
        int reads = 0;
        SettingsJson.ReadFile(File_, 3, _ => ++reads == 1 ? throw new ArgumentException("twice") : "read").Should().Be("read");
        reads.Should().Be(2);
    }

    [Fact]
    public void AFileThatIsReadAtLast_IsNoNewProblem()
    {
        var settings = StartHeld();
        var told = new List<string>();
        settings.LoadProblemFound += told.Add;
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        told.Should().BeEmpty();
    }

    [Fact]
    public void ACaptionLookHeldForAMoment_IsRead()
    {
        Directory.CreateDirectory(_folder);
        using (var first = OpenLook()) first.SetStyle(first.Style with { Size = 140 });
        var held = Hold(Look);
        using var later = new System.Threading.Timer(_ => held.Dispose(), null, 60, System.Threading.Timeout.Infinite);
        using var session = OpenLook();
        session.Style.Size.Should().Be(140);
        session.StyleNotRead.Should().BeNull();
    }

    // The file has places 15 to 18 of the media pool; place 13 was chosen as the last one meanwhile.
    [Fact]
    public void ACaptionLookPutOverTheFiles_IsOneTheProgramCanUse()
    {
        Directory.CreateDirectory(_folder);
        using (var first = OpenLook()) first.SetStyle(first.Style with { PoolFirst = 15, PoolLast = 18 });
        CaptionSession session;
        using (Hold(Look))
        {
            session = OpenLook();
            session.SetStyle(session.Style with { PoolLast = 13 });
        }
        session.SetStyle(session.Style with { LookOpen = true });
        session.Dispose();
        using var again = OpenLook();
        again.Style.PoolLast.Should().BeGreaterThanOrEqualTo(again.Style.PoolFirst);
        session.Style.Should().Be(again.Style, "what is in use is what the next start reads");
    }

    // (the copy's name is too long for a file)
    [Fact]
    public void ABrokenCaptionLookOfWhichNoCopyCanBeMade_IsNotWrittenOver()
    {
        Directory.CreateDirectory(_folder);
        string look = Path.Combine(_folder, new string('x', 240) + ".json");
        File.WriteAllText(look, "{ \"Size\": 14");
        using var session = new CaptionSession(new LiveSessionService().ForCaptions(), null, look);
        session.StyleRejected.Should().BeNull();
        session.StyleNotRead.Should().NotBeNull();
        session.SetStyle(session.Style with { Lines = 1 });
        File.ReadAllText(look).Should().Be("{ \"Size\": 14");
    }

    [Theory]
    [InlineData("{ \"Size\": 14", false)]
    [InlineData("", false)]
    [InlineData("null", false)]
    [InlineData("{ \"Size\": 14", true)] // found only after a start with the file held
    public void ACaptionLookThatIsBroken_IsKeptBesideAndTold(string broken, bool held)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Look, broken);
        CaptionSession session;
        using (held ? Hold(Look) : null) session = OpenLook();
        (session.StyleRejected is null).Should().Be(held);
        var told = 0;
        session.PropertyChanged += (_, args) => told += args.PropertyName == nameof(CaptionSession.StyleRejected) ? 1 : 0;
        session.SetStyle(session.Style with { Lines = 1 });
        session.SetStyle(session.Style with { Lines = 2 });
        session.Dispose();

        told.Should().Be(held ? 1 : 0);
        session.StyleRejected.Should().Be(Kept("caption-style").Should().ContainSingle().Subject);
        File.ReadAllText(session.StyleRejected!).Should().Be(broken);
        using var again = OpenLook();
        (again.Style.Lines, again.StyleRejected).Should().Be((2, null));
    }

    [Fact]
    public void ACaptionLookThatWasAwayForAMomentAtTheStart_IsNotReplacedByTheDefault()
    {
        Directory.CreateDirectory(_folder);
        using (var first = OpenLook()) first.SetStyle(first.Style with { Size = 140 });
        File.Move(Look, Look + ".away");
        using var session = OpenLook();
        session.StyleNotRead.Should().BeNull();
        File.Move(Look + ".away", Look);
        session.SetStyle(session.Style with { Lines = 1 });
        using var again = OpenLook();
        (again.Style.Size, again.Style.Lines).Should().Be((140, 1));
    }

    // An import that says the same as the defaults is still one: the file's values give way.
    [Fact]
    public async Task AnImportOfTheDefaultsInTheOptionsWindow_AfterAHeldStart_IsMade()
    {
        string export = Path.Combine(_folder, "export.json");
        await new SettingsService(new SettingsServiceOptions(Path.Combine(_folder, "other", "settings.json"), _folder)).ExportAsync(export);
        var settings = StartHeld();
        var draft = settings.BeginEdit();
        (await draft.ImportAsync(export)).Succeeded.Should().BeTrue();
        draft.CommitEdit().Succeeded.Should().BeTrue();
        Open().Get(AxicultusSettingKeys.JumpToA).Should().Be(AxicultusSettingKeys.JumpToA.DefaultValue);
    }
}
