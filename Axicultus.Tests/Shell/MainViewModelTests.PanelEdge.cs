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
    public void ThePanelsEdge_DoubleClicked_GivesTheLeastWidth_AndSavesZero() => StaHelper.RunOnSta(() =>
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
}
