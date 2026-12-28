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
    public void ItemSettingsPanel_SitsBetweenTheWorshipOrderAndTheLiveColumn_InTheLiveSidesGrid()
    {
        // a079: worship order | splitter | panel, live. In the live side's grid: the splitter and a fold take from the live
        // column only.
        var panel = Named("ItemSettingsPanel");
        var console = Named("ClassicRightConsole");
        panel.Parent.Should().BeSameAs(console);
        var columns = console.Elements().Single(e => e.Name.LocalName == "Grid.ColumnDefinitions").Elements().ToList();
        int at = int.Parse((string)panel.Attribute("Grid.Column")!);
        ((string?)columns[at].Attribute("Width")).Should().Be("Auto");
        int.Parse((string)Named("OutputColumnHost").Attribute("Grid.Column")!).Should().Be(at + 1);
        Named("ClassicFrmMainConsole").Elements().Single(e => e.Name.LocalName == "Grid.ColumnDefinitions").Elements().Should().HaveCount(3, "no column at the right end");
        // Tab follows the document: the panel before the live column.
        panel.ElementsAfterSelf().Should().Contain(Named("OutputColumnHost"));
        Named("ItemSettingsPeekHost").Parent.Should().BeSameAs(console, "the peek opens over the live area");
    }

    // a079: the same window width gives the same worship order column, through any other width.
    [Theory]
    [InlineData(1582, 766, .1959, 341)]
    [InlineData(1582, 870, .5, 341)]
    [InlineData(1276, 1916, .25, 33)]
    public void TheWorshipOrdersColumn_IsBackAfterAnotherWindowWidth(double before, double between, double share, double panel)
    {
        double source = MainWindow.SourceWidthAfterResize(share, before, between, panel);
        source.Should().BeInRange(1, between - 1);
        MainWindow.SourceWidthAfterResize(source / between, between, before, panel).Should().BeApproximately(share * before, .01);
        MainWindow.SourceWidthAfterResize(share, 300, between, 341).Should().Be(0, "no width from a window narrower than the panel: the column is left as it is");
    }

    // ... and it is the one the app starts with at that window width: started small and maximized, or started maximized.
    [Theory]
    [InlineData(33)] // folded
    [InlineData(341)]
    public void TheWorshipOrdersColumn_IsTheStartsOwn_AtAnyWindowWidth(double panel)
    {
        double start = .25 * (1004 - panel);
        MainWindow.SourceWidthAfterResize(start / 1004, 1004, 1900, panel).Should().BeApproximately(.25 * (1900 - panel), .01);
    }

    // a079: the icon that folds the panel and the one that brings it back stand at the same place: right of the rail's band.
    [Fact]
    public void TheFoldAndTheUnfoldIcon_StandAtTheSamePlace()
    {
        var fold = Named("itemSettingsToggle");
        var unfold = Named("itemSettingsExpand");
        ((string?)fold.Attribute("DockPanel.Dock"), (string?)fold.Attribute("VerticalAlignment"), (string?)fold.Attribute("Margin")).Should().Be(("Left", "Top", "4,0,0,0"));
        fold.ElementsBeforeSelf().Should().BeEmpty("first in the header");
        ((string?)Named("itemSettingsRailBand").Attribute("Width"), (string?)unfold.Attribute("DockPanel.Dock")).Should().Be(("4", "Top"));
        foreach (string size in new[] { "Width", "Height" })
            ((string?)fold.Attribute(size)).Should().Be("28").And.Be((string?)unfold.Attribute(size));
        ((string?)unfold.Attribute("Click")).Should().Be("ItemSettingsExpand_Click");
        ((string?)unfold.Attribute("ToolTip")).Should().Be("{loc:Text MainWindow.ItemSettingsExpandTip}");
    }

    [Fact]
    public void Collapsed_ThePanelRailIs32Dip_WithItsFluentIcons_AndThereIsNoPreviewColumn()
    {
        ((string?)Named("itemSettingsRail").Attribute("Width")).Should().Be("32");

        string Symbol(string button) => (string)Named(button).Descendants().Single(e => e.Name.LocalName == "SymbolIcon").Attribute("Symbol")!;
        Symbol("itemSettingsExpand").Should().Be("PanelLeftExpand20");
        Symbol("itemSettingsToggle").Should().Be("PanelLeftContract20");
        Code("MainWindow.LiveView.Peek.cs").Should().Contain("SymbolRegular.Pin20", "the header's icon pins a peek");

        // a073: no preview column, rail, peek or splitter; the preview picture is laid out off-screen for the next strip.
        var names = Document.Value.Descendants().Select(e => (string?)e.Attribute(X + "Name")).ToHashSet();
        names.Should().NotContain(["PreviewSplit", "previewRail", "previewToggle", "previewPeekFrame", "ClassicPreviewColumn", "Menu_PreviewPane"]);
        var host = Named("PreviewSceneHost");
        host.Parent.Should().BeSameAs(Named("ClassicRightConsole"));
        ((string?)host.Attribute("IsHitTestVisible")).Should().Be("False");
        Named("ClassicPreviewScene").Parent.Should().BeSameAs(host);
        var columns = Named("ClassicRightConsole").Elements().Single(e => e.Name.LocalName == "Grid.ColumnDefinitions").Elements().ToList();
        columns.Take(2).Select(c => (string?)c.Attribute("Width")).Should().Equal("0", "Auto"); // (a079: the item settings panel)
        Named("ClassicRightConsole").Elements().Any(e => e.Name.LocalName == "GridSplitter").Should().BeFalse();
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

    // a079: "미리보기" (Preview), as the worship order marks the item, not "텍스트": the tab shows a deck's slides too. One resource for the tab and the rail's button.
    [Fact]
    public void TheFirstTab_IsCalledPreview_FromOneResource()
    {
        const string word = "{loc:Text MainWindow.ItemPreviewTab}";
        var tab = Named("IndradioButtonText");
        ((string?)tab.Attribute("Content"), (string?)tab.Attribute("ToolTip"), (string?)tab.Attribute("AutomationProperties.Name")).Should().Be((word, word, word));
        var rail = Named("itemSettingsRailText");
        ((string?)rail.Attribute("ToolTip"), (string?)rail.Attribute("AutomationProperties.Name")).Should().Be((word, word));
        Word("MainWindow.ko.resx").Should().Be("미리보기");
        Word("MainWindow.resx").Should().Be("Preview");

        static string Word(string file) => XDocument.Load(Path.Combine(Root(), "Axicultus", "Localization", "Text", file)).Descendants("data")
            .Single(e => (string?)e.Attribute("name") == "ItemPreviewTab").Element("value")!.Value;
    }

    [Fact]
    public void Collapsed_ThePeek_LiesOverTheLiveArea_AndThePagesShowPinnedOrPeeking()
    {
        ((string?)Named("ItemSettingsBody").Attribute("Visibility")).Should().Contain("IsItemSettingsBodyShown");
        var host = Named("ItemSettingsPeekHost");
        ((string?)host.Attribute("Grid.Column")).Should().Be("2", "over the live area, right of the rail");
        ((string?)host.Attribute("HorizontalAlignment")).Should().Be("Left");
        string peek = Code("MainWindow.LiveView.Peek.cs");
        peek.Should().Contain("ItemSettingsPeekHost.Child = ItemSettingsBody");
        peek.Should().Contain("nextStrip.TranslatePoint(").And.Contain("!Within(nextStrip)", "a079: the strip stays free, and its buttons send");
        peek.Should().Contain("GetDoubleClickTime()", "the closing press's double click is swallowed too");
        peek.Should().Contain("WM_NCLBUTTONDOWN", "a press on the title bar closes it and still moves the window");
    }

    [Fact]
    public void Collapsed_CtrlBrackets_CollapseOrPin_FromATextBoxToo_AndTheMenuSaysSo()
    {
        ((string?)Named("Menu_ItemSettingsPanel").Attribute("InputGestureText")).Should().Be("Ctrl+]");
        string peek = Code("MainWindow.LiveView.Peek.cs");
        peek.Should().Contain("key is Key.OemOpenBrackets or Key.OemCloseBrackets", "the menu's hint is a key the window takes; Ctrl+[ is taken too");
        peek.Should().Contain("if (key == Key.OemCloseBrackets) _viewModel.ToggleItemSettingsPanel();", "a073: Ctrl+[ does nothing");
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

    // a079 2.7: one strip, at the panel's foot while the panel is open (its picture large over the row), else as written in the
    // window: under the live column. The row starts at the rail's width there, so the send buttons keep their place on the screen.
    [Fact]
    public void TheNextStrip_MovesIntoTheOpenPanel_ItsRowStartingAtTheRailsWidth()
    {
        Named("nextRow").Parent.Should().BeSameAs(Named("nextStripBody"));
        Named("nextStripBody").Parent.Should().BeSameAs(Named("nextStrip"));
        var rows = Named("ItemSettingsPanelHost").Elements().First().Elements().Select(e => (string?)e.Attribute("Height")).ToList();
        rows.Should().Equal("*", "Auto");
        string code = Code("MainWindow.LiveView.cs");
        double rail = double.Parse((string)Named("itemSettingsRail").Attribute("Width")!) + double.Parse(((string)Named("ItemSettingsPanel").Attribute("BorderThickness")!).Split(',')[2]);
        code.Should().Contain($"RailWidth = {rail};").And.Contain($"ItemSettingsOpenWidth = {(string)Named("ItemSettingsBody").Attribute("Width")!};");
        code.IndexOf("PlaceNextStrip();", StringComparison.Ordinal).Should().BeLessThan(code.IndexOf("NextSlides_Loaded();", StringComparison.Ordinal), "before the first fit");
        string changed = Code("MainWindow.xaml.cs");
        changed.IndexOf("PlaceNextStrip();", StringComparison.Ordinal).Should().BeInRange(0, changed.IndexOf("RefitOutputPictureSoon(); // a066", StringComparison.Ordinal), "the fit sees the live column without the strip");
        // The picture is what goes out: a deck's slide without the operator's number and frame.
        ((string?)Named("ClassicPreviewLargeSlide").Attribute("ShowSlideNumber"), (string?)Named("ClassicPreviewLargeSlide").Attribute("IsSelected")).Should().Be(("False", "False"));
        // Both send buttons hand the keyboard to the live list.
        foreach (string button in new[] { "previousSend", "nextSend" }) ((string?)Named(button).Attribute("Click")).Should().Be("FocusOutputArea_Click");
        // a088: Copy to Output and Start the show stand beside the tabs' track while the panel is open, and in the row as written
        // while it is folded.
        var sends = Named("itemSettingsSends");
        ((string?)sends.Attribute("DockPanel.Dock")).Should().Be("Right");
        sends.Parent!.Elements().Should().Contain(e => e.Elements().Any(tabs => (string?)tabs.Attribute(X + "Name") == "ItemSettingsTabs"));
        code.Should().Contain("if (open) itemSettingsSends.Children.Add(send);").And.Contain("else nextRow.Children.Insert(");
    }

    [Theory]
    [InlineData(900, 184)] // the panel's width at 16:9
    [InlineData(480, 160)] // a third of a low panel
    [InlineData(400, 80)] // what the other rows and the list's three rows leave
    [InlineData(330, 0)] // next to nothing: no picture
    public void ThePanelsPicture_GivesWayToTheList(double panel, double height)
        => MainWindow.NextPictureHeight(328, 960 / 540d, panel, 144).Should().Be(height);

    // a118: the same table in the WinForms app's tests.
    [Theory]
    [InlineData(0, Least, 900, 340)] // never dragged: the default
    [InlineData(Least + 20, Least, 900, Least + 20)] // a121: narrower than the default
    [InlineData(Least, Least, 900, Least)]
    [InlineData(Least - 1, Least, 900, Least)] // narrower than the least
    [InlineData(500, Least, 900, 500)]
    [InlineData(1200, Least, 900, 900)] // wider than the room
    [InlineData(500, Least, 300, 340)] // less room than the default: it keeps the default
    [InlineData(0, Least, 300, 340)]
    [InlineData(Least + 20, Least, 100, Least + 20)]
    [InlineData(900, Least, 900, 900)] // just the room
    public void ThePanelsWidth_IsTheDraggedOne_NotUnderTheLeast_NorOverTheRoom(double wanted, double least, double room, double shown)
        => MainWindow.ItemSettingsWidth.Shown(wanted, least, room).Should().Be(shown);

    private const double Least = MainWindow.ItemSettingsWidth.Least;

    [Fact]
    public void ThePanelsEdge_IsAThumbRightOfThePages_ShownWithTheOpenPanelOnly()
    {
        var grip = Named("itemSettingsGrip");
        grip.Name.LocalName.Should().Be("Thumb");
        grip.Parent.Should().BeSameAs(Named("ItemSettingsPanelHost"), "it stays there while the pages are in the peek");
        ((string?)grip.Attribute("Grid.Column"), (string?)grip.Attribute("Grid.RowSpan")).Should().Be(("1", "2"));
        ((string?)grip.Attribute("Cursor")).Should().Be("SizeWE");
        ((string?)grip.Attribute("Visibility")).Should().Contain("IsItemSettingsPanelShown");
        foreach (string part in new[] { "DragStarted", "DragDelta", "DragCompleted", "PreviewMouseDoubleClick" })
            ((string?)grip.Attribute(part)).Should().Be("ItemSettingsGrip_" + part);
        const string tip = "{loc:Text MainWindow.ItemSettingsWidthTip}";
        ((string?)grip.Attribute("ToolTip"), (string?)grip.Attribute("AutomationProperties.Name")).Should().Be((tip, tip));
        double border = double.Parse(((string)Named("ItemSettingsPanel").Attribute("BorderThickness")!).Split(',')[2]);
        Code("MainWindow.LiveView.cs").Should().Contain($"ItemSettingsEdge = {double.Parse((string)grip.Attribute("Width")!) + border};");
    }

    // a118: a bar over the console coming or going in the middle of a drag must not put the saved width back.
    [Fact]
    public void AChangeOfTheLiveSidesHeightAlone_LeavesTheDraggedWidth()
        => Code("MainWindow.LiveView.cs").Should().Contain("ClassicRightConsole.SizeChanged += (_, e) => { if (e.WidthChanged) FitItemSettingsWidth(); };");

    // a118: a dragged width neither grows the window nor raises its least width (a086 reckons with the default width, also when it was dragged narrower), and the
    // width shown is reckoned from the live side's column alone, not from the panel's own width (a resize without end).
    [Fact]
    public void ADraggedWidth_LeavesTheWindowsWidths_AndIsReckonedFromTheLiveSideAlone()
    {
        string code = Code("MainWindow.LiveView.cs");
        foreach (string method in new[] { "GrowForOpenPanel()", "FitMinWidthToItemSettingsPanel()" })
            Body(method).Should().Contain("ItemSettingsDefaultWidth").And.NotContain("ItemSettingsPanel.ActualWidth").And.NotContain("ItemSettingsBody", method);
        code.Should().Contain("double panelAtStart = ItemSettingsDefaultWidth;");
        Body("SetItemSettingsWidth(double wanted)").Should().Contain("ClassicRightColumn.ActualWidth")
            .And.NotContain("ItemSettingsPanel.ActualWidth").And.NotContain("ItemSettingsBody.ActualWidth").And.NotContain("ItemSettingsPanelHost.ActualWidth");

        string Body(string method)
        {
            int from = code.IndexOf("private void " + method, StringComparison.Ordinal);
            from.Should().BePositive(method);
            return code[from..code.IndexOf("\n    }", from, StringComparison.Ordinal)];
        }
    }

    // a079: the strip, the panel's head and its rail are bars in the system's light control colour with the dark theme too: their
    // text in the dark theme's white was all but invisible. Every text on them at least 4.5:1, with either theme.
    [Fact]
    public void TheTextOnTheStripAndThePanelsHead_IsReadable_WithEitherTheme()
    {
        foreach (string bar in new[] { "nextStrip", "itemSettingsItemName", "itemSettingsRail", "OutputHeaderFrame" })
            Named(bar).ToString().Should().NotContain("Foreground=\"{DynamicResource Brush.Text.", bar).And.NotContain("Property=\"Foreground\" Value=\"{DynamicResource Brush.Text.", bar)
                .And.NotContain("Foreground=\"{DynamicResource Brush.Live.Active}", bar);
        Named("liveBadge").ToString().Should().Contain("Brush.Bar.Secondary").And.NotContain("Brush.Text.");
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var colours = XDocument.Load(Path.Combine(Root(), "Axicultus", "Theme", "Tokens", $"Colors.{theme}.xaml")).Descendants().Where(e => e.Name.LocalName == "Color")
                .ToDictionary(e => (string)e.Attribute(X + "Key")!, e => e.Value.Trim());
            Contrast(colours["Color.Bar.Secondary"], "#F0F0F0").Should().BeGreaterThanOrEqualTo(4.5, theme);
            Contrast(colours["Color.Live.OnBar"], "#F0F0F0").Should().BeGreaterThanOrEqualTo(4.5, theme);
            Contrast(colours["Color.Live.OnActive"], colours["Color.Live.Active"]).Should().BeGreaterThanOrEqualTo(4.5, theme);
        }

        static double Contrast(string a, string b)
        {
            double[] light = [.. new[] { Luminance(a), Luminance(b) }.Order()];
            return (light[1] + .05) / (light[0] + .05);
        }
        static double Luminance(string colour)
        {
            double Part(int at) => Convert.ToInt32(colour.Substring(at, 2), 16) / 255.0 is var c && c <= .03928 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
            return .2126 * Part(1) + .7152 * Part(3) + .0722 * Part(5);
        }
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
        ((string?)Named("nextRow").Attribute("Height")).Should().Be("47", "1 + 4 + 47 + 4 = 56 DIP");
        ((string?)Named("nextThumb").Attribute("Width")).Should().Be("84", "16:9 of the strip's 47 DIP");
        string[] sends = ["previousSend", "nextSend", "copySend", "showSend"];
        foreach (var button in sends)
        {
            ((string?)Named(button).Attribute("Height")).Should().Be("24");
            ((string?)Named(button).Attribute("VerticalAlignment")).Should().Be("Center");
        }
        // a079/a081: previous, next, copy, start the show, the picture and the words from the left; the four that send are
        // icons of one size (what they do in the tooltip and the name); previous and next wider apart than any other two;
        // next has the accent's border.
        var parts = Named("nextRow").Elements().ToList();
        parts.Take(5).Should().Equal(Named("previousSend"), Named("nextSend"), Named("copySend"), Named("showSend"), Named("nextThumb"));
        parts.Take(5).Should().OnlyContain(e => (string?)e.Attribute("DockPanel.Dock") == "Left");
        foreach (var button in sends)
        {
            ((string?)Named(button).Attribute("Width")).Should().Be("30");
            ((string?)Named(button).Attribute("ToolTip")).Should().NotBeNullOrEmpty().And.Be((string?)Named(button).Attribute("AutomationProperties.Name"));
            Named(button).Attribute("Content").Should().BeNull("an icon, no words");
        }
        ((string?)Named("nextSend").Attribute("ToolTip")).Should().Be("{Binding NextSendButtonText}");
        Named("nextSend").Elements().Single().Attribute("Icon")!.Value.Should().Be("{Binding NextSendButtonIcon}");
        Named("previousSend").Elements().Single().Attribute("Icon")!.Value.Should().Be("previous");
        Named("nextSend").Attribute("BorderBrush")!.Value.Should().Contain("Brush.Accent.Primary");
        int Right(string name) => int.Parse(((string?)Named(name).Attribute("Margin") ?? "0,0,0,0").Split(',')[2]);
        Right("previousSend").Should().Be(12).And.BeGreaterThan(Right("nextSend")).And.BeGreaterThan(Right("copySend")).And.BeGreaterThan(Right("showSend"));
        Named("nextHeading").ToString().Should().Contain("IsPreviewItemInOutput").And.Contain("Brush.Live.OnBar").And.Contain("Bold");
        Named("nextThumb").ToString().Should().NotContain("IsNextSlidesShown", "a076: shown also while the slides show (operator 2026-12-10)");
        // The title's tooltip formats its text in a TextBlock (a StringFormat on ToolTip, an Object, failed: Binding Error 28).
        Named("nextTitle").Descendants().Single(e => e.Name.LocalName == "MultiBinding").Parent!.Name.LocalName.Should().Be("TextBlock.Text");
    }

    [Fact]
    public void Collapsed_TheNextSlides_LieUnderTheLivePicture_TheGripOverThem_TheStripUnder()
    {
        // In the live pane from the top: the live picture, then the live message at its foot.
        int Row(string name) => int.Parse((string)Named(name).Attribute("Grid.Row")!);
        Row("ClassicOutputSampleScreenHost").Should().BeLessThan(Row("panelOutputLM1"));
        var rows = Named("ClassicOutputSlidePane").Descendants().First(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().ToList();
        Row("panelOutputLM1").Should().Be(rows.Count - 1, "the live message at the pane's foot");
        ((string?)rows[Row("ClassicOutputSampleScreenHost")].Attribute("Height")).Should().Be("*", "the picture takes the rest");
        // a076: under the whole output column (the live tab and the caption tab alike), from the top: the tabs, the grip,
        // the slides, then the next strip in the last row (the bug a066 hit: the grip under the slides).
        var column = Named("OutputColumnHost");
        foreach (var part in new[] { "nextSlidesGrip", "nextSlidesScroll", "nextStrip" }) column.Elements().Should().Contain(Named(part));
        Row("OutputSplit").Should().Be(Row("CaptionHost"), "the live tab and the caption tab in the same row");
        Row("nextSlidesGrip").Should().Be(Row("OutputSplit") + 1);
        Row("nextSlidesScroll").Should().Be(Row("nextSlidesGrip") + 1, "the grip right over the slides");
        Row("nextStrip").Should().Be(Row("nextSlidesScroll") + 1);
        Row("nextStrip").Should().Be(column.Descendants().First(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().Count() - 1);
        // a076: the strip's picture always (the preview's scene), on either tab.
        Named("nextThumb").ToString().Should().NotContain("OutputSplit").And.Contain("ElementName=ClassicPreviewScene");
        var grip = Named("nextSlidesGrip");
        ((string?)grip.Attribute("Height")).Should().Be("8");
        ((string?)grip.Attribute("Cursor")).Should().Be("SizeNS");
        ((string?)grip.Attribute("ToolTip")).Should().Be("{loc:Text MainWindow.NextSlidesGripTip}");
        foreach (var part in new[] { grip, Named("nextSlidesScroll") })
            ((string?)part.Attribute("Visibility")).Should().Contain("IsNextSlidesShown", "shown with the next slides (always since a073)");
        string thumbnail = Named("nextSlides").ToString();
        thumbnail.Should().Contain("NextSlide_Click").And.Contain("NextSlide_DoubleClick").And.Contain("IsCurrent").And.Contain("#005FB8");
        // a076: under the caption tab (the live tab hidden) a thumbnail takes no keyboard: it stays in the caption tab.
        thumbnail.Should().Contain("Focusable=\"{Binding IsVisible, ElementName=OutputSplit}\"");
        Code("MainWindow.xaml.cs").Should().Contain("nextSlidesScroll.IsKeyboardFocusWithin", "on the live tab a picked thumbnail keeps the live pane's keys");
        string code = Code("MainWindow.LiveView.NextSlides.cs");
        code.Should().Contain("e.ClickCount > 1", "a double click toggles");
        code.Should().Contain("_viewModel.IsSendRunning", "no drawing while a send runs");
        code.Should().Contain("DispatcherPriority.Background");
        foreach (var gone in new[] { "previewPair", "previewPairGrip", "previewPairLabel", "outputPairLabel", "PreviewPairColumn" })
            Document.Value.Descendants().Should().NotContain(e => (string?)e.Attribute(X + "Name") == gone);
    }

    // a079: the button in the live title's band, between the title (which gives way) and the band's icons, without the
    // keyboard; the band is over the list, so hiding the picture does not move it. The splitter's row goes with the splitter.
    [Fact]
    public void Collapsed_TheLivePictureButton_IsInTheTitleBand_AndTakesNoKeyboard()
    {
        var button = Named("livePictureButton");
        button.Parent.Should().BeSameAs(Named("ClassicOutputPanelDisplayName").Parent).And.BeSameAs(Named("ClassicOutputTopStrip").Parent);
        button.Ancestors().Should().Contain(Named("OutputHeaderFrame")).And.Contain(Named("ClassicOutputPane")).And.NotContain(Named("ClassicOutputSlidePane"));
        ((string?)button.Attribute("Grid.Column"), (string?)Named("ClassicOutputTopStrip").Attribute("Grid.Column")).Should().Be(("1", "2"));
        ((string?)button.Attribute("Focusable")).Should().Be("False");
        Named("OutputSplitter").Attribute("Grid.Row")!.Value.Should().Be("1");
        var rows = Named("OutputSplit").Elements().First(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().ToList();
        ((string?)rows[1].Attribute("Height")).Should().Be("Auto");
    }

    [Fact]
    public void Collapsed_TheNextSlides_AreDrawnAgain_WhenTheTextOrFormatChanges_NotTheSlide()
    {
        var item = new LiveQueueItem("song:1", "곡", LiveItemKinds.Song) { Lyrics = "[1]\none\n[2]\ntwo" };
        OperatorLyricsPageCard[] pages = [new(0, "1", "1/2", "one", true), new(1, "2", "2/2", "two", false)];
        string key = MainWindow.NextSlidesKey(item, pages, 0, new System.Windows.Size(1920, 1080), 540);
        key.Should().NotBeEmpty();
        MainWindow.NextSlidesKey(item, [pages[0] with { IsCurrent = false }, pages[1] with { IsCurrent = true }], 0, new System.Windows.Size(1920, 1080), 540)
            .Should().Be(key, "another slide picked");
        MainWindow.NextSlidesKey(item with { FormatData = "1>40>" }, pages, 0, new System.Windows.Size(1920, 1080), 540).Should().NotBe(key, "the item's format");
        MainWindow.NextSlidesKey(item, [pages[0], pages[1] with { BodyText = "three" }], 0, new System.Windows.Size(1920, 1080), 540).Should().NotBe(key, "the text or paging");
        MainWindow.NextSlidesKey(item, pages, 1, new System.Windows.Size(1920, 1080), 540).Should().NotBe(key, "a setting");
        MainWindow.NextSlidesKey(item, pages, 0, new System.Windows.Size(1280, 1024), 768).Should().NotBe(key, "the output's size");
        MainWindow.NextSlidesKey(item, pages, 0, new System.Windows.Size(1536, 864), 540).Should().NotBe(key, "the output display's scaling (a075)");
        MainWindow.NextSlidesKey(null, pages, 0, new System.Windows.Size(1920, 1080), 540).Should().BeEmpty();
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
        // a075: the scene is the output's own control, which merges LyricBodyHost itself; no lookup on the window is left for it.
        lookups.Should().NotContain(l => l.Key == "LyricBodyHost");
        ResourceKeys(XDocument.Load(Path.Combine(Root(), "Axicultus", "Controls", "OutputScene.xaml")).Root!).Should().Contain("LyricBodyHost");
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
