using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>a094: the caption's text size (the area's height follows it), the box's colour and transparency, and the test caption.</summary>
[Collection("WPF Application")] // loads caption XAML the caption tab tests load too (see WpfApplicationCollection)
public sealed class CaptionLookTests
{
    private static Task Idle(DispatcherObject owner) => owner.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    [Fact]
    public void TheAreaIsAsHighAsItsLinesAtTheChosenSize() => StaHelper.RunOnSta(() =>
    {
        var view = new CameraCaptionView();
        view.Fit(new Size(1920, 1080));
        foreach (int lines in new[] { 1, 2, 3 })
            foreach (int size in new[] { 100, 60, 200, 100 }) // (and back: the view is used again)
            {
                view.DataContext = new CaptionLook("", null, string.Join('\n', Enumerable.Repeat("주님은 나의 목자시니", lines)), lines, 1, Brushes.Black, Brushes.White, size);
                view.Dispatcher.Invoke(() => { }, DispatcherPriority.Background); // (the bindings' transfer)
                double font = 1080 * .05 * size / 100;
                Assert.Equal(font, view.LowerThirdText.FontSize, 3); // the size chosen, not shrunk
                Assert.Equal(font * CaptionFit.Spacing * lines + font * .3, view.LowerThirdArea.Height, 3);
            }
    });

    [Theory]
    [InlineData("""{"BackColor":"#12284c","Clear":50,"Size":150}""", "#12284C", 50, 150)]
    [InlineData("""{"Lines":2}""", "#101010", 20, 100)] // a file from before: the look it had
    [InlineData("""{"BackColor":"blue","Clear":-5,"Size":9999}""", "#101010", 0, 200)]
    [InlineData("""{"BackColor":null,"Clear":null,"Size":"big"}""", "#101010", 20, 100)]
    [InlineData("""{"Clear":2147483647,"Size":-2147483648}""", "#101010", 100, 60)]
    [InlineData("""{"Clear":33,"Size":118}""", "#101010", 30, 120)] // (the nearest the lists have)
    public void TheLookIsReadFromItsFile(string saved, string back, int clear, int size)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "caption-style.json");
            File.WriteAllText(path, saved);
            using (var session = new CaptionSession(new FakeCaptionHost.FakeLive(), null, path))
            {
                Assert.Equal((back, clear, size), (session.Style.BackColor, session.CaptionClear, session.CaptionSize));
                session.SetStyle(session.Style with { Sync = !session.Style.Sync }); // written and read again
            }
            using var again = new CaptionSession(new FakeCaptionHost.FakeLive(), null, path);
            Assert.Equal((back, clear, size), (again.Style.BackColor, again.CaptionClear, again.CaptionSize));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void TheBoxGoesOutInItsColourAndTransparency()
    {
        using var session = new CaptionSession(new FakeCaptionHost.FakeLive());
        Color Box() => ((SolidColorBrush)session.CaptionBackground).Color;
        session.Publish("하나");
        Assert.Equal(Color.FromArgb(0xCC, 0x10, 0x10, 0x10), Box()); // as it was before there was a choice
        Assert.Equal(("#101010CC", 100), (session.Published.Back, session.Published.Size));
        int told = 0;
        session.PublishedChanged += _ => told++;
        session.SetStyle(session.Style with { BackColor = "#12284C" });
        session.CaptionClear = 50;
        session.CaptionSize = 150;
        Assert.Equal(Color.FromArgb(128, 0x12, 0x28, 0x4C), Box());
        Assert.Equal(("#12284C80", 150, 3), (session.Published.Back, session.Published.Size, told)); // each change goes to the OBS page at once
        session.CaptionClear = 100;
        Assert.Equal(0, Box().A);
        session.SetStyle(session.Style with { Clear = 0, Box = false });
        Assert.Equal(0, Box().A); // no box: nothing, whatever its transparency
    }

    [Fact]
    public Task TheTestCaptionIsOnlyInThePreview() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        session.SetStyle(session.Style with { LookOpen = true, Lines = 2 });
        host.Show(new("song:look", "찬양", CaptionItemKind.Text), ["첫째 절", "둘째 절"], 0);
        console.ToggleOnAir();
        await Idle(console);
        var published = session.Published;
        double last = 0;
        foreach (var (choice, lines) in new[] { (console.Test1, 1), (console.Test2, 2), (console.Test3, 3) })
        {
            choice.IsChecked = true;
            await Idle(console);
            Assert.Equal((Visibility.Visible, Visibility.Visible, Visibility.Collapsed), (console.TestCaption.Visibility, console.TestBadge.Visibility, console.RealCaption.Visibility));
            Assert.Equal(lines, console.TestCaption.LowerThirdText.Text.Split('\n').Length);
            Assert.True(console.TestCaption.LowerThirdArea.Height > last);
            last = console.TestCaption.LowerThirdArea.Height;
        }
        Assert.Equal((published, 2), (session.Published, session.CaptionLines)); // nothing sent, the kept line count untouched
        console.TextSizeBox.SelectedItem = 150; // the look changed while on air and tested: the test shows it
        console.ClearBox.SelectedItem = 0;
        await Idle(console);
        Assert.Equal((150, 0), (session.CaptionSize, session.CaptionClear));
        Assert.Equal(last * 1.5, console.TestCaption.LowerThirdArea.Height, 3);
        Assert.Equal(Visibility.Visible, console.TestCaption.Visibility);
        Assert.Equal("첫째 절", session.PublicText);

        host.GoToOutputPage(1); // the caption moved on: the real one is seen again
        await Idle(console);
        Assert.Equal((true, Visibility.Collapsed, Visibility.Visible), (console.TestOff.IsChecked, console.TestCaption.Visibility, console.RealCaption.Visibility));
        console.Test2.IsChecked = true;
        console.ToggleOnAir();
        Assert.True(console.TestOff.IsChecked); // hidden
        console.Test2.IsChecked = true;
        session.SetStyle(session.Style with { LookOpen = false });
        Assert.True(console.TestOff.IsChecked); // the fold closed
    });

    [Fact]
    public Task TheBoxsColourAndTransparencyAreChosenInTheLookFold() => FakeCaptionHost.WithConsole(async (console, session, _, _) =>
    {
        session.SetStyle(session.Style with { LookOpen = true });
        await Idle(console);
        Assert.Equal((100, 20), (console.TextSizeBox.SelectedItem, console.ClearBox.SelectedItem));
        var navy = console.BackSwatches.Children.OfType<Button>().Single(button => (string?)button.Tag == "#12284C");
        navy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(("#12284C", CaptionStyle.DefaultColor), (session.Style.BackColor, session.Style.Color));
        Assert.Equal([navy], console.BackSwatches.Children.OfType<Button>().Where(button => button.BorderThickness.Left == 3)); // the one in use is marked
        console.BoxCheck.IsChecked = false;
        await Idle(console);
        Assert.False(console.ClearBox.IsEnabled || navy.IsEnabled); // without a box there is nothing to colour
    });
}
