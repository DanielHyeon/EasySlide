using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a066 in the WPF window (a065 mirror): the collapsed rails, the peek's frames, the keys and the refit, held on the
/// window's XAML and code (structural, as the project's other window tests; the harness's liveview phase drives them).
/// </summary>
public class MainWindowCollapsedTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly Lazy<XDocument> Document = new(() => XDocument.Load(Path.Combine(Root(), "Axicultus", "MainWindow.xaml")));

    private static XElement Named(string name)
        => Document.Value.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

    private static string Code(string file) => File.ReadAllText(Path.Combine(Root(), "Axicultus", file), Encoding.UTF8);

    [Fact]
    public void ItemSettingsPanel_SitsInTheConsolesLastColumn_BesideTheLiveColumn_NotOverIt()
    {
        // In the preview/live grid (three columns) Grid.Column 3 fell into the live column and the panel covered it.
        var panel = Named("ItemSettingsPanel");
        var console = Named("ClassicFrmMainConsole");
        panel.Parent.Should().BeSameAs(console);
        var columns = console.Elements().Single(e => e.Name.LocalName == "Grid.ColumnDefinitions").Elements().ToList();
        ((string?)panel.Attribute("Grid.Column")).Should().Be((columns.Count - 1).ToString());
        ((string?)columns[^1].Attribute("Width")).Should().Be("Auto");
        Named("ItemSettingsPeekHost").Parent.Should().BeSameAs(Named("ClassicRightConsole"), "the peek opens over the live area");
    }

    [Fact]
    public void Collapsed_BothRailsAre32Dip_WithTheirFluentIcons()
    {
        ((string?)Named("previewRail").Attribute("Width")).Should().Be("32");
        ((string?)Named("itemSettingsRail").Attribute("Width")).Should().Be("32");
        Code("MainWindow.LiveView.cs").Should().Contain("PreviewRailWidth = 32;", "the collapsed column is as wide as its rail");

        string Symbol(string button) => (string)Named(button).Descendants().Single(e => e.Name.LocalName == "SymbolIcon").Attribute("Symbol")!;
        Symbol("previewExpand").Should().Be("ChevronRight20");
        Symbol("previewToggle").Should().Be("ChevronLeft20");
        Symbol("itemSettingsExpand").Should().Be("PanelRightExpand20");
        Symbol("itemSettingsToggle").Should().Be("PanelRightContract20");
        Code("MainWindow.LiveView.Peek.cs").Should().Contain("SymbolRegular.Pin20", "the headers' icons pin a peek");
    }

    [Fact]
    public void Collapsed_ThePreviewRail_SendsWithTheHeadersPictures_KeysInTheTooltipOnly()
    {
        foreach (var (button, icon, command) in new[]
                 {
                     ("previewRailbtnToOutput", "arrow_enter", "CopyPreviewToOutputCommand"),
                     ("previewRailbtnToOutputMoveNext", "next", "CopyPreviewToOutputAndNextCommand"),
                     ("previewRailbtnToLive", "live", "PreviewToLiveCommand"),
                 })
        {
            var element = Named(button);
            element.Attribute("Content").Should().BeNull($"{button} shows the header's picture, its key only in the tooltip");
            ((string?)element.Descendants().Single(e => e.Name.LocalName == "FrmIcon").Attribute("Icon")).Should().Be(icon);
            ((string?)element.Attribute("Command")).Should().Contain(command);
            ((string?)element.Attribute("ToolTip")).Should().StartWith("{loc:Text MainWindow.");
        }
        var sends = Named("previewRailSends").Elements().Select(e => (string?)e.Attribute(X + "Name")).ToList();
        sends.Should().Equal("previewRailGap", "previewRailbtnToOutput", "previewRailbtnToOutputMoveNext", "previewRailbtnToLive");
        ((string?)Named("previewExpand").Attribute("Click")).Should().Be("PreviewRail_Click", "the rail's icon opens the peek");
        ((string?)Named("previewRailTitleButton").Attribute("Click")).Should().Be("PreviewRail_Click", "so does its title");
    }

    [Fact]
    public void Collapsed_ThePanelRail_HasTheLiveMark_AndTextSetInfo_EachOpeningThePeekOnItsPage()
    {
        var rail = Named("itemSettingsRail");
        var tabs = Named("itemSettingsRailTabs");
        ((string?)tabs.Attribute("ButtonBase.Click")).Should().Be("ItemSettingsRailTab_Click");
        tabs.Elements().Select(e => ((string?)e.Attribute("Tag"), (string?)e.Descendants().Single(i => i.Name.LocalName == "FrmIcon").Attribute("Icon")))
            .Should().Equal(("Text", "slide_text"), ("Format", "text_t"), ("Info", "info"));
        foreach (var tag in new[] { "Text", "Format", "Info" })
            Enum.TryParse<Axicultus.Wpf.Shell.PreviewPanelMode>(tag, out _).Should().BeTrue($"{tag} names a page");
        ((string?)Named("itemSettingsRailLive").Attribute("Height")).Should().Be("52");
        Named("itemSettingsRailLive").ToString().Should().Contain("IsPreviewItemInOutput").And.Contain("MainWindow.RailLive");
        Named("itemSettingsRailBand").ToString().Should().Contain("Brush.Live.Active", "a band on the rail's left edge while the item is live");
        rail.Descendants().Any(e => (string?)e.Attribute(X + "Name") == "itemSettingsRailTitle").Should().BeTrue();
    }

    [Fact]
    public void Collapsed_ThePeek_LiesOverTheLiveArea_AndThePagesShowPinnedOrPeeking()
    {
        ((string?)Named("ItemSettingsBody").Attribute("Visibility")).Should().Contain("IsItemSettingsBodyShown");
        var host = Named("ItemSettingsPeekHost");
        ((string?)host.Attribute("Grid.Column")).Should().Be("2", "over the live area, left of the rail");
        ((string?)host.Attribute("HorizontalAlignment")).Should().Be("Right");
        ((string?)Named("previewPeekFrame").Attribute("IsHitTestVisible")).Should().Be("False");
        string peek = Code("MainWindow.LiveView.Peek.cs");
        peek.Should().Contain("Grid.SetColumnSpan(PreviewSplit, 3)", "the preview's content laid over the live column, its own column unchanged");
        peek.Should().Contain("ItemSettingsPeekHost.Child = ItemSettingsBody");
        peek.Should().Contain("GetDoubleClickTime()", "the closing press's double click is swallowed too");
        peek.Should().Contain("WM_NCLBUTTONDOWN", "a press on the title bar closes it and still moves the window");
    }

    [Fact]
    public void Collapsed_CtrlBrackets_CollapseOrPin_FromATextBoxToo_AndTheMenuSaysSo()
    {
        ((string?)Named("Menu_PreviewPane").Attribute("InputGestureText")).Should().Be("Ctrl+[");
        ((string?)Named("Menu_ItemSettingsPanel").Attribute("InputGestureText")).Should().Be("Ctrl+]");
        Code("MainWindow.LiveView.Peek.cs").Should().Contain("key is Key.OemOpenBrackets or Key.OemCloseBrackets", "the menu's hints are keys the window takes");
        string window = Code("MainWindow.xaml.cs");
        int peekKeys = window.IndexOf("TryHandlePeekKey(e.Key, Keyboard.Modifiers)", StringComparison.Ordinal);
        peekKeys.Should().BePositive();
        peekKeys.Should().BeLessThan(window.IndexOf("TryFocusUnifiedSearch(e.Key", StringComparison.Ordinal), "before any text box keeps its keys");
        peekKeys.Should().BeLessThan(window.IndexOf("TryHandleMediaPlayerKey(e)", StringComparison.Ordinal), "Esc closes a peek before it stops the media");
    }

    [Fact]
    public void Collapsed_AHeldF11_SendsOnce_AndTheWindowTurnsTheGuardOn()
    {
        string window = Code("MainWindow.xaml.cs");
        window.Should().Contain("if (e.IsRepeat && e.Key == Key.F11)");
        window.Should().Contain("viewModel.IsSendRepeatGuarded = true;");
    }

    [Fact]
    public void Collapsed_AChapterHit_LeavesTheKeyboardWhereItIs()
        => Code("MainWindow.LiveView.cs").Should().Contain("CloseUnifiedSearch(focusOrder: !hit.IsChapterOnly)");

    [Fact]
    public void Collapsed_TheNextStrip_Is56Dip_ButtonsOf26_LiveNowInTheLiveColour_SendAgain()
    {
        var strip = Named("nextStrip");
        ((string?)strip.Attribute("Padding")).Should().Be("6,4");
        ((string?)strip.Attribute("BorderThickness")).Should().Be("0,1,0,0");
        ((string?)strip.Elements().Single(e => e.Name.LocalName == "DockPanel").Attribute("Height")).Should().Be("47", "1 + 4 + 47 + 4 = 56 DIP");
        ((string?)Named("nextThumb").Attribute("Width")).Should().Be("84", "16:9 of the strip's 47 DIP");
        foreach (var button in new[] { "previousSend", "nextSend" })
        {
            ((string?)Named(button).Attribute("Height")).Should().Be("26");
            ((string?)Named(button).Attribute("VerticalAlignment")).Should().Be("Center");
        }
        ((string?)Named("nextSend").Attribute("Content")).Should().Be("{Binding NextSendButtonText}");
        Named("nextHeading").ToString().Should().Contain("IsPreviewItemInOutput").And.Contain("Brush.Live.Active").And.Contain("Bold");
        Named("nextThumb").ToString().Should().Contain("IsNextSlidesShown", "hidden while the slides show");
    }

    [Fact]
    public void Collapsed_TheNextSlides_LieUnderTheLivePicture_TheGripOverThem_TheStripUnder()
    {
        // From the top: the live picture, the live message, the grip, the slides, then the next strip (the bug a066 hit:
        // the grip under the slides).
        int Row(string name) => int.Parse((string)Named(name).Attribute("Grid.Row")!);
        Row("ClassicOutputSampleScreenHost").Should().BeLessThan(Row("panelOutputLM1"));
        Row("panelOutputLM1").Should().BeLessThan(Row("nextSlidesGrip"));
        Row("nextSlidesGrip").Should().Be(Row("nextSlidesScroll") - 1, "the grip right over the slides");
        var rows = Named("ClassicOutputSlidePane").Descendants().First(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().ToList();
        Row("nextSlidesScroll").Should().Be(rows.Count - 1, "the slides at the column's foot");
        // a073 D3: the strip under the whole output column (the caption tab's too), in its last row.
        Named("OutputColumnHost").Elements().Should().Contain(Named("nextStrip"));
        Row("nextStrip").Should().Be(Named("OutputColumnHost").Descendants().First(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().Count() - 1);
        Named("nextThumb").ToString().Should().Contain("ElementName=OutputSplit", "the picture shows under the caption tab");
        ((string?)rows[Row("ClassicOutputSampleScreenHost")].Attribute("Height")).Should().Be("*", "the picture takes the rest");
        var grip = Named("nextSlidesGrip");
        ((string?)grip.Attribute("Height")).Should().Be("8");
        ((string?)grip.Attribute("Cursor")).Should().Be("SizeNS");
        ((string?)grip.Attribute("ToolTip")).Should().Be("{loc:Text MainWindow.NextSlidesGripTip}");
        foreach (var part in new[] { grip, Named("nextSlidesScroll") })
            ((string?)part.Attribute("Visibility")).Should().Contain("IsNextSlidesShown", "only while the preview is collapsed");
        string thumbnail = Named("nextSlides").ToString();
        thumbnail.Should().Contain("NextSlide_Click").And.Contain("NextSlide_DoubleClick").And.Contain("IsCurrent").And.Contain("#005FB8");
        string code = Code("MainWindow.LiveView.NextSlides.cs");
        code.Should().Contain("e.ClickCount > 1", "a double click toggles");
        code.Should().Contain("_viewModel.IsSendRunning", "no drawing while a send runs");
        code.Should().Contain("DispatcherPriority.Background");
        foreach (var gone in new[] { "previewPair", "previewPairGrip", "previewPairLabel", "outputPairLabel", "PreviewPairColumn" })
            Document.Value.Descendants().Should().NotContain(e => (string?)e.Attribute(X + "Name") == gone);
    }

    [Fact]
    public void Collapsed_TheNextSlides_AreDrawnAgain_WhenTheTextOrFormatChanges_NotTheSlide()
    {
        var item = new LiveQueueItem("song:1", "곡", LiveItemKinds.Song) { Lyrics = "[1]\none\n[2]\ntwo" };
        OperatorLyricsPageCard[] pages = [new(0, "1", "1/2", "one", true), new(1, "2", "2/2", "two", false)];
        string key = MainWindow.NextSlidesKey(item, pages, 0, 1920, 1080, 540);
        key.Should().NotBeEmpty();
        MainWindow.NextSlidesKey(item, [pages[0] with { IsCurrent = false }, pages[1] with { IsCurrent = true }], 0, 1920, 1080, 540)
            .Should().Be(key, "another slide picked");
        MainWindow.NextSlidesKey(item with { FormatData = "1>40>" }, pages, 0, 1920, 1080, 540).Should().NotBe(key, "the item's format");
        MainWindow.NextSlidesKey(item, [pages[0], pages[1] with { BodyText = "three" }], 0, 1920, 1080, 540).Should().NotBe(key, "the text or paging");
        MainWindow.NextSlidesKey(item, pages, 1, 1920, 1080, 540).Should().NotBe(key, "a setting");
        MainWindow.NextSlidesKey(item, pages, 0, 1280, 1024, 768).Should().NotBe(key, "the output's size");
        MainWindow.NextSlidesKey(null, pages, 0, 1920, 1080, 540).Should().BeEmpty();
        MainWindow.NextSlideWidth(540).Should().Be(102, "54 DIP high at 16:9 and the frame");
    }

    [Fact]
    public void Collapsed_TheLiveLine_HasA4DipBar_AndPickedRowsAreLight_NotInHighContrast()
    {
        var bar = Named("outputLiveLineBar");
        ((string?)bar.Attribute("Width")).Should().Be("4");
        ((string?)bar.Attribute("Fill")).Should().Be("{DynamicResource Brush.Live.Active}");
        bar.ToString().Should().Contain("IsCurrent").And.Contain("(SystemParameters.HighContrast)");
        string preview = Named("flowLayoutPreviewLyrics").ToString();
        preview.Should().Contain("PreviewPickedBackground").And.Contain("PreviewPickedForeground").And.NotContain("PreviewSelectionBackground");

        var list = XDocument.Load(Path.Combine(Root(), "Axicultus", "Composites", "WorshipListPanel.xaml")).ToString();
        list.Should().Contain("#CCE4F7").And.Contain("Selector.IsSelectionActive").And.Contain("(SystemParameters.HighContrast)");
    }

    [Theory]
    [InlineData(1, 100, 89, null)]  // one row, 11 up: stays
    [InlineData(1, 100, 88, 2)]     // 12 up: two rows
    [InlineData(1, 100, 140, null)] // down from one row: stays (two is the most, one the least)
    [InlineData(2, 100, 111, null)]
    [InlineData(2, 100, 112, 1)]    // 12 down: one row
    [InlineData(2, 100, 40, null)]  // up from two rows: stays, no third
    public void Collapsed_TheGrip_SnapsAfter12Dip_BetweenOneRowAndTwo(int rows, double from, double y, int? next)
        => MainWindow.NextRowsAfterDrag(rows, from, y).Should().Be(next);

    [Theory]
    // 600 wide: the picture 540 x 405 (4:3), 15 under it, 100 of rows and 4 of splitter: 800 - 524 = 276 for the lyrics.
    [InlineData(800, 100, 600, 720, 276)]
    // 16:9 (540 of 960): 540 x 303.
    [InlineData(800, 100, 600, 540, 378)]
    // A wide column: the lyrics list keeps its 180.
    [InlineData(800, 100, 1200, 720, 180)]
    public void Collapsed_TheLivePicture_IsRefittedToTheColumnsWidth(double height, double chrome, double width, double sample, double lyrics)
        => MainWindow.FittedOutputLyricsHeight(height, 4, chrome, width, sample, 180).Should().Be(lyrics);

    [Fact]
    public void EveryResourceTheWindowsCodeLooksUp_IsInScopeOfTheElementItIsLookedUpFrom()
    {
        // The next slides' scene looked LyricBodyHost up on the window, but it is merged on the root grid: every refresh threw.
        var appKeys = ResourceKeys(XDocument.Load(Path.Combine(Root(), "Axicultus", "App.xaml")).Root!);
        var lookups = Directory.GetFiles(Path.Combine(Root(), "Axicultus"), "MainWindow*.cs")
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"(?:(\w+)\.)?(?:Try)?FindResource\(""([^""]+)""\)").Select(m => (From: m.Groups[1].Value, Key: m.Groups[2].Value)))
            .ToList();
        lookups.Should().Contain(l => l.Key == "LyricBodyHost");
        foreach (var (from, key) in lookups)
        {
            var element = from is "" or "this" ? Document.Value.Root! : Named(from);
            var keys = element.AncestorsAndSelf().SelectMany(e => e.Elements().Where(r => r.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal)))
                .SelectMany(ResourceKeys).Concat(appKeys);
            keys.Should().Contain(key, $"{(from is "" ? "the window" : from)} looks \"{key}\" up");
        }
    }

    // The keys a resources element defines, with those of the dictionaries it merges from this project's files.
    private static IEnumerable<string> ResourceKeys(XElement resources)
    {
        foreach (var element in resources.Descendants())
        {
            if ((string?)element.Attribute(X + "Key") is { } key) yield return key;
            if (element.Name.LocalName == "ResourceDictionary" && (string?)element.Attribute("Source") is { } source)
            {
                string file = Path.Combine(Root(), "Axicultus", source.Split("component/")[^1].TrimStart('/'));
                if (File.Exists(file))
                    foreach (var merged in ResourceKeys(XDocument.Load(file).Root!)) yield return merged;
            }
        }
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Axicultus.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Axicultus.sln not found");
    }
}
