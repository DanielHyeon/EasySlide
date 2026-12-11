using System.Drawing;
using System.Threading;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

/// <summary>
/// a079: whether the reference alert runs (the operator's button and Z show it or hide it by that) comes from its own time,
/// not from the live picture having been painted: the caption tab and the hide button keep the picture from being painted.
/// </summary>
[Collection("Image rendering globals")]
public class ReferenceAlertTimeTests
{
    private const int Seconds = 1;

    private sealed class Rig : System.IDisposable
    {
        private readonly Bitmap _picture = new(160, 120), _layer = new(160, 120), _shown = new(160, 120);
        private readonly Font _font = new("Malgun Gothic", 12);
        public readonly ImageTransitionControl Screen;

        public Rig()
        {
            using (var g = Graphics.FromImage(_picture)) g.Clear(Color.Red);
            Screen = new ImageTransitionControl { Size = _picture.Size, ReferenceKeepsTime = true };
            Screen.CreateControl();
            Screen.NewBackgroundPicture = _picture;
            Screen.NewTextImage = Screen.NewPanelImage = _layer;
            Screen.Go(ImageTransitionControl.TransitionAction.None, false, false, false, false);
            Screen.CurrentCombinedImage = Screen.NewCombinedImage;
            Screen.Go(ImageTransitionControl.TransitionAction.None, false, false, false, false);
        }

        // As the operator's button shows it (DoActiveIndicator, no transition).
        public void Press(ImageTransitionControl.TransitionAction action = ImageTransitionControl.TransitionAction.None)
        {
            Screen.StopRef();
            var item = new SongSettings();
            using var lines = item.LyricsAndNotationsList;
            Screen.LoadRef(item, "Hymn 21", Seconds, _font, false, false, false, false, false, Color.White, Color.Black, 1, 2, 0);
            Screen.Go(action, false, false, true, false);
        }

        public void Paint() => Screen.DrawToBitmap(_shown, new Rectangle(Point.Empty, _shown.Size));

        // The box's black at the foot of the red picture.
        public bool BoxDrawn => _shown.GetPixel(4, _shown.Height - 4).ToArgb() == Color.Black.ToArgb();

        public void Dispose()
        {
            Screen.Dispose();
            _picture.Dispose();
            _layer.Dispose();
            _shown.Dispose();
            _font.Dispose();
        }
    }

    private static void On(System.Action<Rig> exercise) => MonitorPresentationTests.RunOnSta(() =>
    {
        using var rig = new Rig();
        exercise(rig);
    });

    // The bug of before: the alert runs, the caption tab opens (no more paints), its time runs out: the next press must show it.
    [Fact]
    public void ItsTimeRunsOutWhileThePictureIsNotPainted() => On(rig =>
    {
        rig.Press();
        rig.Paint();
        Assert.True(rig.Screen.RefStatus());
        Thread.Sleep(Seconds * 1000 + 400);
        Assert.False(rig.Screen.RefStatus(), "its time is over: the next press shows it");
    });

    // Shown while the picture is hidden: it runs (a second press hides it) until its time is over.
    [Fact]
    public void ShownWhileThePictureIsNotPaintedItRunsForItsTime() => On(rig =>
    {
        rig.Press();
        Assert.True(rig.Screen.RefStatus(), "a second press hides it");
        rig.Screen.StopRef();
        Assert.False(rig.Screen.RefStatus());
        rig.Press();
        Assert.True(rig.Screen.RefStatus());
        Thread.Sleep(Seconds * 1000 + 400);
        Assert.False(rig.Screen.RefStatus());
    });

    // The picture shown again after its time: no late box on it, and the next press shows the alert.
    [Fact]
    public void ThePicturePaintedAfterItsTimeDoesNotStartIt() => On(rig =>
    {
        rig.Press();
        rig.Paint();
        Assert.True(rig.BoxDrawn); // (painted in time, the box is seen)
        rig.Screen.StopRef();
        rig.Press();
        Thread.Sleep(Seconds * 1000 + 400);
        rig.Paint();
        Assert.False(rig.BoxDrawn);
        Assert.False(rig.Screen.RefStatus());
    });

    // A slide turned while the picture is hidden: the alert goes on on the front screen, so it runs here too.
    [Fact]
    public void ASlideTurnedWhileItIsNotPaintedLeavesItRunning() => On(rig =>
    {
        rig.Press();
        rig.Screen.Go(ImageTransitionControl.TransitionAction.None, false, false, false, false);
        Assert.True(rig.Screen.RefStatus(), "the next press hides it");
        Thread.Sleep(Seconds * 1000 + 400);
        Assert.False(rig.Screen.RefStatus());
    });

    // With a transition it is due at the transition's end, as painted.
    [Fact]
    public void AfterATransitionItIsDueAtTheTransitionsEnd() => On(rig =>
    {
        rig.Screen.TransitionTime = .5f;
        rig.Press(ImageTransitionControl.TransitionAction.AsFade);
        Assert.False(rig.Screen.RefStatus());
        Thread.Sleep(700);
        Assert.True(rig.Screen.RefStatus());
        Thread.Sleep(Seconds * 1000);
        Assert.False(rig.Screen.RefStatus());
    });
}
