using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a073 (live view stage 2) in the WPF window: what lived only in the preview column, moved (structural, as
/// MainWindowCollapsedTests; the harness's liveview phase drives them).
/// </summary>
public class LiveViewStage2Tests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly Lazy<XDocument> Window = new(() => Load("MainWindow.xaml"));
    private static readonly Lazy<XDocument> OrderPanel = new(() => Load(Path.Combine("Composites", "WorshipListPanel.xaml")));

    private static XDocument Load(string file) => XDocument.Load(Path.Combine(Root(), "Axicultus", file));

    private static XElement Named(XDocument document, string name)
        => document.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

    private static string Code(string file) => File.ReadAllText(Path.Combine(Root(), "Axicultus", file), Encoding.UTF8);

    private static string Attr(XElement element, string name) => (string?)element.Attribute(name) ?? "";

    [Fact]
    public void D1_TheThreeSendWays_AreInTheOutputMenu_AndUnderTheStripsButton()
    {
        (string Header, string Command)[] ways =
        [
            ("{loc:MenuText Output_CopyToOutput}", "{Binding CopyPreviewToOutputShortcutCommand}"),
            ("{loc:MenuText Output_CopyToOutputMoveNext}", "{Binding CopyPreviewToOutputAndNextCommand}"),
            ("{loc:MenuText Output_CopyToOutputStartShow}", "{Binding PreviewToLiveCommand}"),
        ];
        var output = Window.Value.Descendants().First(e => e.Name.LocalName == "MenuItem" && Attr(e, "Header") == "{loc:MenuText Menu_Output}");
        var items = output.Elements().Where(e => e.Name.LocalName == "MenuItem").ToList();
        int after = items.FindIndex(e => (string?)e.Attribute(X + "Name") == "Menu_SendPreviousItem");
        after.Should().BeGreaterThanOrEqualTo(0);
        var under = Named(Window.Value, "nextSendWays").Descendants().Where(e => e.Name.LocalName == "MenuItem").ToList();
        under.Should().HaveCount(3);
        for (int i = 0; i < ways.Length; i++)
        {
            Attr(items[after + 1 + i], "Header").Should().Be(ways[i].Header, "right after Shift+F11");
            Attr(items[after + 1 + i], "Command").Should().Be(ways[i].Command);
            Attr(under[i], "Header").Should().Be(ways[i].Header);
            Attr(under[i], "Command").Should().Be(ways[i].Command);
        }
        Attr(items[after + 1], "InputGestureText").Should().Be("F8");
        Attr(items[after + 2], "Click").Should().Be("FocusOutputArea_Click", "as the old button: the keyboard to the live area");
        Code("MainWindow.LiveView.cs").Should().Contain("private void NextSendWays_Click");
    }

    [Fact]
    public void D2_TheSessionNotes_ShowUnderTheWorshipOrder_AndTheMemoButtonOpensNothingElse()
    {
        var strip = Named(OrderPanel.Value, "SessionNotesStrip");
        Attr(strip, "DockPanel.Dock").Should().Be("Bottom");
        Attr(strip, "Visibility").Should().Contain("IsSessionNotesShown");
        Attr(strip, "Text").Should().Contain("CurrentSessionNotes");
        Attr(strip, "IsReadOnly").Should().Be("True");
        Code(Path.Combine("Shell", "MainViewModel.LiveView.cs")).Should().NotContain("OnIsSessionNotesShownChanged");
    }

    [Fact]
    public void D3_TheNextStrip_IsUnderTheWholeOutputColumn_WithTheNextSlidesOverIt()
    {
        var host = Named(Window.Value, "OutputColumnHost");
        host.Elements().Should().Contain(Named(Window.Value, "nextStrip"));
        Named(Window.Value, "nextStrip").ElementsAfterSelf().Should().BeEmpty("the last part of the column");
        // a076: the slides and their grip over the strip under both tabs; the strip's picture shown on both, whatever the slides do.
        host.Elements().Should().Contain(Named(Window.Value, "nextSlidesScroll")).And.Contain(Named(Window.Value, "nextSlidesGrip"));
        Named(Window.Value, "nextThumb").ToString().Should().NotContain("ElementName=OutputSplit").And.NotContain("IsNextSlidesShown");
    }

    [Fact]
    public void D4_TheEditButton_OpensTheSelectedOrderRowsEditor()
    {
        var edit = Named(Window.Value, "itemSettingsEdit");
        Attr(edit, "Click").Should().Be("ItemSettingsEdit_Click");
        edit.Parent!.Elements().Should().Contain(Named(Window.Value, "itemSettingsToggle"), "in the panel's header");
        string code = Code("MainWindow.LiveView.cs");
        code.Should().Contain("ReferenceEquals(_viewModel.PreviewPanelItem, _viewModel.SelectedItem)");
        code.Should().Contain("await OpenSelectedWorshipItemEditorAsync(_viewModel)");
    }

    [Fact]
    public void D5_D6_TheThumbnails_CarryTheVerseMark_AndShowBigOnAHover()
    {
        var thumbnail = Named(Window.Value, "nextSlides");
        Attr(Named(Window.Value, "nextSlideVerseMark"), "Text").Should().StartWith("{Binding VerseMark");
        thumbnail.Descendants().Single(e => e.Name.LocalName == "Button").Attribute("ToolTipOpening")!.Value.Should().Be("NextSlide_ToolTipOpening");
        Attr(Named(Window.Value, "nextSlideZoom"), "Width").Should().Be("320");
        string code = Code("MainWindow.LiveView.NextSlides.cs");
        code.Should().Contain("VerseMark = VerseMarks.ForHeading(pages[i].SectionHeading)");
        code.Should().Contain("DrawZoomedSlide(item, pages, page.PageIndex)");
    }

    [Fact]
    public void D7_TheStripShowsThePreviewSlidesPosition_AndItsSourceInTheTitlesTooltip()
    {
        Attr(Named(Window.Value, "nextPosition"), "Text").Should().Be("{Binding PreviewNavigationPositionLabel}");
        string title = Named(Window.Value, "nextTitle").ToString();
        title.Should().Contain("PreviewPanelSourceText").And.Contain("PreviewPanelStatusText");
    }

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Axicultus.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("Axicultus.sln");
    }
}
