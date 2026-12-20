using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    // a097: fitted to the lines chosen alone, a text as wide as the area stayed the same from some size on.
    [Theory]
    [InlineData("주님은 나의 목자시니 내게 부족함 없으리 푸른 풀밭에", 1)] // about as wide as the area
    [InlineData("주님은 나의 목자시니 내게 부족함 없으리 푸른 풀밭에\n쉴 만한 물가로 인도하시네 내 영혼을 소생시키시고", 2)]
    [InlineData("여호와는 나의 목자시니 내게 부족함이 없으리로다 그가 나를 푸른 풀밭에 누이시며 쉴 만한 물가로 인도하시는도다 내 영혼을 소생시키시고 자기 이름을 위하여 의의 길로 인도하시는도다", 2)] // smaller already at 100 %
    public void EachLargerSizeIsSeenAndTheAreaGrowsForIt(string text, int lines) => StaHelper.RunOnSta(() =>
    {
        var view = new CameraCaptionView();
        view.Fit(new Size(1920, 1080));
        (double Font, double Height) Show(int size, ImageSource? score = null)
        {
            view.DataContext = new CaptionLook("", score, text, lines, 2, Brushes.Black, Brushes.White, size);
            view.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            return (view.LowerThirdText.FontSize, view.LowerThirdArea.Height);
        }
        var usual = Show(100);
        double last = usual.Font;
        foreach (int size in CaptionStyle.Sizes.Where(size => size > 100))
        {
            var (font, height) = Show(size);
            Assert.Equal(usual.Font * size / 100, font, 3);
            Assert.True(font > last && height <= 1080 * .9 + .5);
            Assert.Equal((font, height), Show(size)); // (kept, and the same again)
            view.LowerThirdText.Measure(new Size(view.Width - view.LowerThirdArea.Padding.Left * 2, double.PositiveInfinity));
            Assert.True(view.LowerThirdText.DesiredSize.Height <= height - view.LowerThirdArea.Padding.Top * 2 + .5); // all of it in the area
            last = font;
        }
        // With a score row above, the caption leaves the row its place.
        Assert.True(Show(200, CameraCaptionPixelTests.ScoreRow()).Height <= 1080 * (.9 - CaptionStyle.ScoreHeight(2)) + .5);
        Assert.Equal(usual, Show(100));
    });

    [Fact]
    public void AScoreRowGoesOutWithoutItsPaper() => StaHelper.RunOnSta(() =>
    {
        static Color At(BitmapSource image, int x, int y)
        {
            var pixel = new byte[4];
            new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
        }
        using var session = new CaptionSession(new FakeCaptionHost.FakeLive());
        session.SetStyle(session.Style with { Color = "#FFE14D" });
        var row = CameraCaptionPixelTests.ScoreRow(); // a staff line at 60-62, paper at 70
        session.Publish("");
        session.SetImage(row);
        Assert.Same(row, session.PublicImage);
        Assert.Equal((false, 0), (session.Published.ScoreBox, ((SolidColorBrush)session.ScoreBackground).Color.A));

        session.ScoreBack = 1; // on the text's box, in the text's colour
        var boxed = Assert.IsAssignableFrom<BitmapSource>(session.PublicImage);
        Assert.Same(boxed, session.ReadyImage);
        Assert.Equal((Color.FromRgb(0xFF, 0xE1, 0x4D), 0, 0), (At(boxed, 500, 61), At(boxed, 500, 72).A, At(boxed, 500, 64).A));
        Assert.True(session.Published.ScoreBox);
        Assert.StartsWith("data:image/png;base64,", session.Published.Image);
        Assert.Equal(session.CaptionBackground, session.ScoreBackground);

        session.ScoreBack = 2; // nothing behind it: a thin outline
        var bare = (BitmapSource)session.PublicImage!;
        Assert.Equal((Color.FromRgb(0xFF, 0xE1, 0x4D), Color.FromRgb(0, 0, 0), 0), (At(bare, 500, 61), At(bare, 500, 63), At(bare, 500, 72).A));
        Assert.Equal((false, 0), (session.Published.ScoreBox, ((SolidColorBrush)session.ScoreBackground).Color.A));
        session.SetStyle(session.Style with { Color = "#000000" }); // the row on air follows the colour
        Assert.Equal(Color.FromRgb(255, 255, 255), At((BitmapSource)session.PublicImage!, 500, 63));

        session.ScoreBack = 0;
        Assert.Same(row, session.PublicImage);
        Assert.StartsWith("data:image/jpeg;base64,", session.Published.Image);
    });

    [Fact]
    public void AScoreOnADarkSlideLosesItsDarkness()
    {
        var pixels = Enumerable.Repeat((byte)20, 100).ToArray();
        pixels[55] = 240;
        var drawn = ScoreInk.Draw(BitmapSource.Create(10, 10, 96, 96, PixelFormats.Gray8, null, pixels, 10), Colors.White, outline: false);
        var bytes = new byte[400];
        drawn.CopyPixels(bytes, 40, 0);
        Assert.Equal([55], Enumerable.Range(0, 100).Where(at => bytes[at * 4 + 3] > 0));
    }

    [Theory]
    [InlineData("""{"BackColor":"#12284c","Clear":50,"Size":150}""", "#12284C", 50, 150)]
    [InlineData("""{"Lines":2}""", "#101010", 20, 100)] // a file from before: the look it had
    [InlineData("""{"BackColor":"blue","Clear":-5,"Size":9999}""", "#101010", 0, 200)]
    [InlineData("""{"BackColor":null,"Clear":null,"Size":"big"}""", "#101010", 20, 100)]
    [InlineData("""{"Clear":2147483647,"Size":-2147483648}""", "#101010", 100, 60)]
    [InlineData("""{"ScoreBack":9}""", "#101010", 20, 100)]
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
        var navy = console.BackSwatches.Children.OfType<Button>().Single(button => (string?)button.Tag == "#1F3F9E");
        navy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(("#1F3F9E", CaptionStyle.DefaultColor), (session.Style.BackColor, session.Style.Color));
        Assert.Equal([navy], console.BackSwatches.Children.OfType<Button>().Where(button => button.BorderThickness.Left == 3)); // the one in use is marked
        console.BoxCheck.IsChecked = false;
        await Idle(console);
        Assert.False(console.ClearBox.IsEnabled || navy.IsEnabled); // without a box there is nothing to colour
        console.ScoreBackBox.SelectedIndex = 2;
        Assert.Equal(2, session.Style.ScoreBack);
    });
}
