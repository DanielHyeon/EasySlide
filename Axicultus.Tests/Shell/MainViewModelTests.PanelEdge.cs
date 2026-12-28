using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a118: the panel's edge through the window's own handlers and its own key routine. The window is not built (no XAML, no window
// on a screen): an empty instance with the few parts these methods use; the Thumb is a real one. a119: so is the splitter, in
// a real Grid.
public partial class MainViewModelTests
{
    private sealed class PanelEdge : IDisposable
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private readonly HwndSource _source = new(new HwndSourceParameters("Panel edge") { WindowStyle = unchecked((int)0x80000000) }); // (a popup, not visible)
        private readonly TempSettingsFolder _temp = TempSettingsFolder.Create();
        private readonly MainWindow _window = (MainWindow)RuntimeHelpers.GetUninitializedObject(typeof(MainWindow));
        private readonly MainViewModel _viewModel;
        private readonly ISettingsService _settings;

        internal PanelEdge(int saved)
        {
            _settings = _temp.CreateSettings();
            _settings.Set(AxicultusSettingKeys.MainItemSettingsPanelWidth, saved);
            _viewModel = CreateSut(settings: _settings);
            var console = new Grid();
            var right = new ColumnDefinition();
            console.ColumnDefinitions.Add(right);
            console.Measure(new Size(1200, 600));
            console.Arrange(new Rect(0, 0, 1200, 600));
            Set("_viewModel", _viewModel);
            var shortcuts = new ShortcutRegistry();
            shortcuts.Bind(MainCommandIds.EndShow, () => EscapesToTheShow++);
            Set("_shortcuts", shortcuts);
            Set("ClassicRightColumn", right);
            Set("ItemSettingsBody", new DockPanel { Width = 340 });
            Set("ItemSettingsPanelHost", new Grid());
            Set("nextStrip", new Border());
            Set("Main_UnifiedSearch", new TextBox());
            Set("itemSettingsGrip", Grip);
            Columns.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            Columns.ColumnDefinitions.Add(new() { Width = new(4) });
            Columns.ColumnDefinitions.Add(new() { Width = new(3, GridUnitType.Star) });
            Grid.SetColumn(Splitter, 1);
            Columns.Children.Add(Splitter);
            var root = new StackPanel { Width = 404, Children = { Grip, Columns, Bar } };
            _source.RootVisual = root; // (a handle takes the mouse only in a window)
            root.UpdateLayout();
            Grip.DragStarted += Handler<DragStartedEventHandler>("ItemSettingsGrip_DragStarted");
            Grip.DragDelta += Handler<DragDeltaEventHandler>("ItemSettingsGrip_DragDelta");
            Grip.DragCompleted += Handler<DragCompletedEventHandler>("ItemSettingsGrip_DragCompleted");
            Grip.PreviewMouseDoubleClick += Handler<MouseButtonEventHandler>("ItemSettingsGrip_PreviewMouseDoubleClick");
            var fit = Handler<Action>("FitItemSettingsWidth");
            _viewModel.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.ItemSettingsPanelWidth)) fit(); }; // (as OnViewModelPropertyChanged)
            fit();
            _settings.SettingsChanged += (_, _) => Saves++;
        }

        internal Thumb Grip { get; } = new() { Width = 4, Focusable = false };
        internal Grid Columns { get; } = new() { Height = 50 };
        internal GridSplitter Splitter { get; } = new() { Width = 4, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
        internal Thumb Bar { get; } = new() { Height = 10 }; // (as a scroll bar's)
        internal int Saves { get; private set; }
        internal int EscapesToTheShow { get; private set; }
        internal double Width => _window.ItemSettingsBody.Width;
        internal int Saved => _settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth);
        internal double ReckonedInTheWindow => (double)typeof(MainWindow).GetProperty("ItemSettingsDefaultWidth", Any)!.GetValue(_window)!;

        internal void Press() => Press(Grip);

        internal static void Press(Thumb handle)
        {
            handle.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
            (handle.IsDragging, handle.IsMouseCaptured).Should().Be((true, true));
        }

        internal void Move(double by) => Grip.RaiseEvent(new DragDeltaEventArgs(by, 0));
        internal void Release() => Grip.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
        internal void LoseTheMouse() => Grip.RaiseEvent(new DragCompletedEventArgs(0, 0, true)); // (what the Thumb raises then)
        internal void DoubleClick() => Grip.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.PreviewMouseDoubleClickEvent });

        internal bool Escape(bool repeat = false)
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, _source, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            if (repeat) typeof(KeyEventArgs).GetMethod("SetRepeat", Any)!.Invoke(e, [true]);
            KeyInTheWindow(e);
            return e.Handled;
        }

        internal void KeyInTheWindow(KeyEventArgs e) => typeof(MainWindow).GetMethod("OnPreviewKeyDown", Any)!.Invoke(_window, [e]);

        // a119: the slides row's grip (a Border that takes the mouse itself) and what a change of its rows touches: the live list
        // over the live picture, 100 and 496 high here, which a refit makes others.
        internal Border SlidesGrip { get; } = new() { Height = 8 };
        internal Grid Split { get; } = new() { Height = 600 };
        internal ScrollViewer Slides { get; } = new() { Content = new WrapPanel() }; // (one row scrolled sideways, or wrapped)
        internal bool RefitWhenShown => (bool)typeof(MainWindow).GetField("_refitOutputWhenShown", Any)!.GetValue(_window)!;
        internal MainViewModel ViewModel => _viewModel;
        internal int SavedRows => _settings.Get(AxicultusSettingKeys.MainNextSlideRows);
        internal (GridLength, GridLength) ListAndPicture => (Split.RowDefinitions[0].Height, Split.RowDefinitions[2].Height);

        // a120: the start with the live picture hidden: the settings are applied before the window has a handle, and the kept
        // split is read when it gets one. What the rows are then, and what they are when the picture shows again.
        internal (GridLength, GridLength)? StartWithThePictureHidden(int savedList)
        {
            _settings.Set(AxicultusSettingKeys.MainLiveListPercent, savedList);
            Set("_settings", _settings);
            Set("_livePictureRows", ListAndPicture);
            (Split.RowDefinitions[0].Height, Split.RowDefinitions[2].Height) = (new(1, GridUnitType.Star), GridLength.Auto);
            Handler<Action>("RestoreBrowserSplit")();
            return ((GridLength, GridLength)?)typeof(MainWindow).GetField("_livePictureRows", Any)!.GetValue(_window);
        }

        internal void HasSlidesRow()
        {
            Split.RowDefinitions.Add(new() { Height = new(100, GridUnitType.Star) });
            Split.RowDefinitions.Add(new() { Height = new(4) });
            Split.RowDefinitions.Add(new() { Height = new(496, GridUnitType.Star) });
            var host = new Grid();
            var pane = new Border { Child = host };
            Grid.SetRow(pane, 2);
            Split.Children.Add(pane);
            for (int i = 0; i < 40; i++) ((WrapPanel)Slides.Content).Children.Add(new Border { Width = 100, Height = 60 });
            var root = (StackPanel)_source.RootVisual;
            foreach (UIElement part in new UIElement[] { SlidesGrip, Slides, Split }) root.Children.Add(part);
            typeof(System.Windows.Threading.DispatcherObject).GetField("_dispatcher", Any)!.SetValue(_window, _source.Dispatcher);
            foreach (string loaded in new[] { "SubtreeHasLoadedChangeHandler", "IsLoadedCache" }) // (the window counts as loaded)
                typeof(FrameworkElement).GetProperty(loaded, Any)!.SetValue(_window, true);
            _window.IsLoaded.Should().BeTrue();
            Set("nextSlidesGrip", SlidesGrip);
            Set("nextSlidesScroll", Slides);
            Set("nextSlides", new ItemsControl());
            Set("nextThumbPicture", new System.Windows.Media.VisualBrush());
            Set("OutputSplit", Split);
            Set("OutputTopControlRow", Split.RowDefinitions[0]);
            Set("OutputBottomScreenRow", Split.RowDefinitions[2]);
            Set("ClassicOutputSlidePane", pane);
            Set("ClassicOutputSampleScreenHost", host);
            Set("OutputSplitter", new GridSplitter());
            Set("livePictureMark", new TextBlock());
            Set("livePictureButton", new Button());
            Set("livePictureStripIcon", new Axicultus.Wpf.Controls.FrmIcon());
            Set("livePictureStripButton", new Button());
            Set("_liveLine", Activator.CreateInstance(typeof(MainWindow).GetNestedType("LineInView", Any)!)!);
            SlidesGrip.MouseLeftButtonDown += Handler<MouseButtonEventHandler>("NextSlidesGrip_MouseLeftButtonDown");
            SlidesGrip.MouseLeftButtonUp += Handler<MouseButtonEventHandler>("NextSlidesGrip_MouseLeftButtonUp");
            SlidesGrip.LostMouseCapture += Handler<MouseEventHandler>("NextSlidesGrip_LostMouseCapture");
            var changed = Handler<Action<string?>>("NextSlides_PropertyChanged");
            _viewModel.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.NextSlideRows)) changed(e.PropertyName); };
            Handler<Action<bool>>("ApplyNextSlideRows")(false);
            root.UpdateLayout();
            Settle();
            Slides.ScrollToHorizontalOffset(300);
            Slides.ScrollToVerticalOffset(40);
            Settle();
            (Slides.HorizontalOffset + Slides.VerticalOffset).Should().BePositive();
            Split.IsVisible.Should().BeTrue();
        }

        // The live picture hidden or shown, as its button does it.
        internal void ShowPicture(bool shown)
        {
            _viewModel.IsLivePictureShown = shown;
            Handler<Action>("ApplyLivePicture")();
        }

        // What the drag asked for later (the refit of the picture) has been done.
        internal static void Settle() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);

        internal void PressSlidesGrip()
        {
            SlidesGrip.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
            (SlidesGrip.IsMouseCaptured, DragsSlidesGrip).Should().Be((true, true));
        }

        internal bool DragsSlidesGrip => typeof(MainWindow).GetField("_nextGripFrom", Any)!.GetValue(_window) != null;

        // (a move past the snap; the move handler reads the real pointer)
        internal void DragSlidesTo(int rows)
        {
            _viewModel.NextSlideRows = rows;
            Settle();
        }

        internal void HasCaptionTab(Axicultus.Wpf.Captions.CaptionConsole console) => Set("_captionConsole", console);

        private void Set(string field, object value) => typeof(MainWindow).GetField(field, Any)!.SetValue(_window, value);
        private T Handler<T>(string method) where T : Delegate => typeof(MainWindow).GetMethod(method, Any)!.CreateDelegate<T>(_window);

        public void Dispose()
        {
            _viewModel.Dispose();
            _temp.Dispose();
            _source.Dispose();
        }
    }

    [Fact]
    public void ThePanelsEdge_Dragged_SavesOnce_AtTheEnd() => StaHelper.RunOnSta(() =>
    {
        using var edge = new PanelEdge(saved: 0);
        edge.Press();
        edge.Move(60);
        edge.Move(60);
        (edge.Width, edge.Saves).Should().Be((460, 0));
        edge.Release();
        (edge.Width, edge.Saved, edge.Saves).Should().Be((460, 460, 1));
    });

    // a121: narrower than the default, down to the least and no further, however far to the left the mouse goes; kept for the next
    // start. A drag back to the right widens it again.
    [Fact]
    public void ThePanelsEdge_DraggedNarrowerThanTheDefault_StopsAtTheLeast() => StaHelper.RunOnSta(() =>
    {
        const int least = 260; // (what the pages need in this app; the WinForms app's need 220)
        using var edge = new PanelEdge(saved: 0);
        edge.Width.Should().Be(340);
        edge.Press();
        edge.Move(-20);
        edge.Width.Should().Be(320);
        edge.Move(-2000);
        edge.Width.Should().Be(least);
        edge.Release();
        (edge.Width, edge.Saved, edge.Saves).Should().Be((least, least, 1));
        edge.ReckonedInTheWindow.Should().Be(345, "the window's widths keep room for the default (a086)");
        using var again = new PanelEdge(edge.Saved);
        again.Width.Should().Be(least);
        again.Press();
        again.Move(15);
        again.Release();
        (again.Width, again.Saved).Should().Be((least + 15, least + 15));
        again.DoubleClick();
        (again.Width, again.Saved).Should().Be((340, 0));
    });

    [Fact]
    public void ThePanelsEdge_PressedOnly_KeepsTheSavedWidth() => StaHelper.RunOnSta(() =>
    {
        using var edge = new PanelEdge(saved: 1500); // (more than there is room for now)
        edge.Width.Should().Be(855);
        edge.Press();
        edge.Release();
        (edge.Width, edge.Saved, edge.Saves).Should().Be((855, 1500, 0));
    });

    [Fact]
    public void ThePanelsEdge_DoubleClicked_GivesTheDefaultWidth_AndSavesZero() => StaHelper.RunOnSta(() =>
    {
        using var edge = new PanelEdge(saved: 500);
        edge.Width.Should().Be(500);
        edge.DoubleClick();
        (edge.Width, edge.Saved).Should().Be((340, 0));
    });

    [Theory]
    [InlineData(500, 500)]
    [InlineData(1500, 855)] // a saved width with less room for it now
    public void ThePanelsEdge_EscInADrag_PutsTheWidthBack_AndGoesNoFurther(int saved, double start) => StaHelper.RunOnSta(() =>
    {
        using var edge = new PanelEdge(saved);
        edge.Press();
        edge.Move(-80);
        edge.Width.Should().Be(start - 80);
        edge.Escape().Should().BeTrue();
        edge.EscapesToTheShow.Should().Be(0, "the show stays, and so does a video");
        (edge.Grip.IsDragging, edge.Width, edge.Saved, edge.Saves).Should().Be((false, start, saved, 0));
        edge.Escape();
        edge.EscapesToTheShow.Should().Be(1, "the drag is over");
    });

    [Fact]
    public void ThePanelsEdge_TheMouseLostInADrag_PutsTheWidthBack_AndSavesNothing() => StaHelper.RunOnSta(() =>
    {
        using var edge = new PanelEdge(saved: 500);
        edge.Press();
        edge.Move(80);
        edge.Width.Should().Be(580);
        edge.LoseTheMouse();
        (edge.Width, edge.Saved, edge.Saves).Should().Be((500, 500, 0));
    });

    [Fact]
    public void Esc_WithNoDrag_IsTheShows() => StaHelper.RunOnSta(() =>
    {
        using var edge = new PanelEdge(saved: 500);
        edge.Escape().Should().BeTrue();
        edge.EscapesToTheShow.Should().Be(1);
    });

    [Fact]
    public void ASplitter_EscInADrag_PutsTheSizesBack_AndGoesNoFurther() => StaHelper.RunOnSta(() =>
    {
        using var window = new PanelEdge(saved: 0);
        (double, double, GridLength, GridLength) Sizes()
        {
            window.Columns.UpdateLayout();
            var columns = window.Columns.ColumnDefinitions;
            return (columns[0].ActualWidth, columns[2].ActualWidth, columns[0].Width, columns[2].Width);
        }
        var start = Sizes();
        PanelEdge.Press(window.Splitter);
        window.Splitter.RaiseEvent(new DragDeltaEventArgs(60, 0));
        Sizes().Item1.Should().Be(start.Item1 + 60);

        window.Escape().Should().BeTrue();
        window.EscapesToTheShow.Should().Be(0, "the show stays, and so does a video");
        (window.Splitter.IsDragging, window.Splitter.IsMouseCaptured).Should().Be((false, false));
        Sizes().Should().Be(start);

        window.Escape(repeat: true);
        window.EscapesToTheShow.Should().Be(0, "the same press, held");
        window.Escape();
        window.EscapesToTheShow.Should().Be(1, "the drag is over");
    });

    [Fact]
    public void AScrollBarsHandle_EscInADrag_EndsTheDragOnly() => StaHelper.RunOnSta(() =>
    {
        using var window = new PanelEdge(saved: 0);
        PanelEdge.Press(window.Bar);
        window.Escape().Should().BeTrue();
        (window.Bar.IsDragging, window.EscapesToTheShow).Should().Be((false, 0));
    });

    // The key goes the real way: the window first, then the tab. The tab's own Esc hides the caption.
    [Theory]
    [InlineData(0)] // the first size (as wide as the column)
    [InlineData(240)] // a height kept from before
    public Task TheCaptionTabsSplitter_EscInADrag_PutsThePreviewBack_AndTheCaptionStays(double kept) => CaptionConsoleTests.WithConsole(async (console, session, _) =>
    {
        using var window = new PanelEdge(saved: 0);
        window.HasCaptionTab(console);
        Window.GetWindow(console)!.PreviewKeyDown += (_, e) => window.KeyInTheWindow(e);
        console.Draft.Text = "a119";
        await CaptionConsoleTests.ClickAsync(console.AirButton);
        session.Visible.Should().BeTrue();
        console.UpdateLayout();
        var (height, shown) = (console.PreviewHeight, console.StageRow.ActualHeight);

        PanelEdge.Press(console.StageSplitter);
        console.StageSplitter.RaiseEvent(new DragDeltaEventArgs(0, 40));
        console.UpdateLayout();
        console.StageRow.ActualHeight.Should().BeLessThan(shown - 30);
        CaptionConsoleTests.Press(console.StageSplitter, Key.Escape).Should().BeTrue();
        console.UpdateLayout();
        (session.Visible, console.StageSplitter.IsDragging, console.PreviewHeight, console.StageRow.ActualHeight, session.Style.Preview)
            .Should().Be((true, false, height, shown, kept));

        CaptionConsoleTests.Press(console.StageSplitter, Key.Escape).Should().BeTrue();
        session.Visible.Should().BeFalse("with no drag Esc hides the caption, as before");
    }, savedStyle: kept == 0 ? null : """{"Color":"#FFE14D","Box":true,"Lines":2,"Preview":240}""");

    // a119: the slides row's grip. The rows are saved at each change, and each change fits the live picture again.
    [Theory]
    [InlineData(1, new[] { 2 })]
    [InlineData(2, new[] { 1 })]
    [InlineData(1, new[] { 2, 1 })] // past the snap and back: the rows are as before, the split is not
    public void TheSlidesGrip_EscInADrag_PutsRowsAndSplitBack_AndGoesNoFurther(int rows, int[] drag) => StaHelper.RunOnSta(() =>
    {
        using var window = new PanelEdge(saved: 0);
        window.ViewModel.NextSlideRows = rows;
        window.HasSlidesRow();
        var (start, scrolled) = (window.ListAndPicture, (window.Slides.HorizontalOffset, window.Slides.VerticalOffset));
        window.PressSlidesGrip();
        foreach (int to in drag) window.DragSlidesTo(to);
        window.ListAndPicture.Should().NotBe(start, "the picture was fitted again");

        window.Escape().Should().BeTrue();
        PanelEdge.Settle();
        window.EscapesToTheShow.Should().Be(0, "the show stays, and so does a video");
        (window.DragsSlidesGrip, window.SlidesGrip.IsMouseCaptured).Should().Be((false, false));
        (window.ViewModel.NextSlideRows, window.SavedRows, window.ListAndPicture, (window.Slides.HorizontalOffset, window.Slides.VerticalOffset), window.RefitWhenShown)
            .Should().Be((rows, rows, start, scrolled, false));

        window.Escape(repeat: true);
        window.EscapesToTheShow.Should().Be(0, "the same press, held");
        window.Escape();
        window.EscapesToTheShow.Should().Be(1, "the drag is over");
    });

    [Fact]
    public void AStartWithThePictureHidden_LeavesTheListTheWholeHeight_AndKeepsTheSplitForThePicture() => StaHelper.RunOnSta(() =>
    {
        using var window = new PanelEdge(saved: 0);
        window.HasSlidesRow();
        window.StartWithThePictureHidden(savedList: 70).Should().Be((new GridLength(70, GridUnitType.Star), new GridLength(30, GridUnitType.Star)));
        window.ListAndPicture.Should().Be((new GridLength(1, GridUnitType.Star), GridLength.Auto));
    });

    [Fact]
    public void TheSlidesGrip_EscBeforeThePictureWasFitted_StillKeepsTheSplit() => StaHelper.RunOnSta(() =>
    {
        using var window = new PanelEdge(saved: 0);
        window.HasSlidesRow();
        var start = window.ListAndPicture;
        window.PressSlidesGrip();
        window.ViewModel.NextSlideRows = 2;
        window.Escape();
        PanelEdge.Settle();
        (window.ViewModel.NextSlideRows, window.ListAndPicture).Should().Be((1, start));
    });

    // The picture hidden (or shown) while the drag runs: the rows of the split are others then, and the split to come back to is
    // kept elsewhere. Those of the press must not be put over them.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSlidesGrip_EscAfterThePictureWasHiddenOrShownInTheDrag_LeavesTheSplitOfNow(bool hidden) => StaHelper.RunOnSta(() =>
    {
        using var window = new PanelEdge(saved: 0);
        window.HasSlidesRow();
        if (!hidden) window.ShowPicture(false);
        window.PressSlidesGrip();
        window.DragSlidesTo(2);
        window.ShowPicture(!hidden);
        PanelEdge.Settle();
        window.Escape();
        PanelEdge.Settle();
        (window.ViewModel.NextSlideRows, window.EscapesToTheShow).Should().Be((1, 0));
        if (hidden) window.ListAndPicture.Should().Be((new GridLength(1, GridUnitType.Star), GridLength.Auto), "the list has all the height");
        else window.ListAndPicture.Item2.IsStar.Should().BeTrue("the picture has its share again");
    });

    [Fact]
    public void TheSlidesGrip_EscWithThePictureHidden_AsksForNoRefitLater() => StaHelper.RunOnSta(() =>
    {
        using var window = new PanelEdge(saved: 0);
        window.HasSlidesRow();
        window.ViewModel.IsLivePictureShown = false;
        window.PressSlidesGrip();
        window.DragSlidesTo(2);
        window.RefitWhenShown.Should().BeTrue();
        window.Escape();
        PanelEdge.Settle();
        (window.ViewModel.NextSlideRows, window.RefitWhenShown, window.EscapesToTheShow).Should().Be((1, false, 0));
    });

    // No drag left behind that would take the operator's Esc.
    [Theory]
    [InlineData("released")]
    [InlineData("capture lost")]
    [InlineData("row hidden")]
    [InlineData("right button")]
    [InlineData("double click")]
    public void TheSlidesGrip_WithNoDrag_EscIsTheShows(string end) => StaHelper.RunOnSta(() =>
    {
        using var window = new PanelEdge(saved: 0);
        window.HasSlidesRow();
        void Raise(RoutedEvent kind, MouseButton button = MouseButton.Left, int clicks = 1)
        {
            var e = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button) { RoutedEvent = kind };
            typeof(MouseButtonEventArgs).GetProperty(nameof(MouseButtonEventArgs.ClickCount))!.GetSetMethod(true)!.Invoke(e, [clicks]);
            window.SlidesGrip.RaiseEvent(e);
        }
        if (end == "right button") Raise(Mouse.MouseDownEvent, MouseButton.Right);
        else if (end == "double click") Raise(Mouse.MouseDownEvent, clicks: 2);
        else window.PressSlidesGrip();
        if (end == "released") Raise(Mouse.MouseUpEvent);
        if (end == "capture lost") Mouse.Capture(null);
        if (end == "row hidden") window.SlidesGrip.Visibility = Visibility.Collapsed;
        PanelEdge.Settle();
        window.Escape();
        window.EscapesToTheShow.Should().Be(1);
    });
}
