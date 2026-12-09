using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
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
        Named("nextThumb").ToString().Should().Contain("IsPreviewPairVisible", "hidden with two lines");
    }

    [Fact]
    public void Collapsed_TheTwoLines_ShowThePreviewPictureBesideTheLiveOne_AtItsSize()
    {
        var pair = Named("previewPair");
        ((string?)pair.Attribute("Width")).Should().Contain("ElementName=ClassicOutputHolder");
        ((string?)pair.Attribute("Height")).Should().Contain("ElementName=ClassicOutputHolder");
        pair.ToString().Should().Contain("ClassicPreviewScene").And.Contain("IsPreviewPeekOpen", "the cell stays, empty, while the preview peeks");
        ((string?)Named("previewPairLabel").Attribute("Text")).Should().Be("{Binding PreviewPairHeading}");
        ((string?)Named("outputPairLabel").Attribute("Text")).Should().Be("{loc:Text MainWindow.OutputPairLabel}");
        ((string?)Named("ClassicOutputSampleScreenHost").Attribute("Grid.Column")).Should().Be("1", "the live picture on the right");
        var grip = Named("previewPairGrip");
        ((string?)grip.Attribute("Height")).Should().Be("8");
        ((string?)grip.Attribute("Cursor")).Should().Be("SizeNS");
        ((string?)grip.Attribute("ToolTip")).Should().Be("{loc:Text MainWindow.PairGripTip}");
        grip.ToString().Should().Contain("IsPreviewPaneShown", "only while the preview is collapsed");
        Code("MainWindow.LiveView.Pair.cs").Should().Contain("e.ClickCount > 1", "a double click toggles");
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
    [InlineData(false, 100, 89, null)]  // one line, 11 up: stays
    [InlineData(false, 100, 88, true)]  // 12 up: two lines
    [InlineData(false, 100, 140, null)] // down from one line: stays (two is the most, one the least)
    [InlineData(true, 100, 111, null)]
    [InlineData(true, 100, 112, false)] // 12 down: one line
    [InlineData(true, 100, 40, null)]   // up from two lines: stays
    public void Collapsed_TheGrip_SnapsAfter12Dip_BetweenOneLineAndTwo(bool open, double from, double y, bool? next)
        => MainWindow.NextPairState(open, from, y).Should().Be(next);

    [Theory]
    // 600 wide: the picture 540 x 405 (4:3), 15 under it, 100 of rows and 4 of splitter: 800 - 524 = 276 for the lyrics.
    [InlineData(800, 100, 600, 720, 276)]
    // 16:9 (540 of 960): 540 x 303.
    [InlineData(800, 100, 600, 540, 378)]
    // A wide column: the lyrics list keeps its 180.
    [InlineData(800, 100, 1200, 720, 180)]
    public void Collapsed_TheLivePicture_IsRefittedToTheColumnsWidth(double height, double chrome, double width, double sample, double lyrics)
        => MainWindow.FittedOutputLyricsHeight(height, 4, chrome, width, sample, 180).Should().Be(lyrics);

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Axicultus.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Axicultus.sln not found");
    }
}
