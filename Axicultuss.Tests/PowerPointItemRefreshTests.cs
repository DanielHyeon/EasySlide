#nullable enable
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a137: the main form redraws the preview and output items when another list is opened or a format button is
/// pressed. A PowerPoint item has no lyrics: its slide count and verse marks come from its file and stay.</summary>
[Collection("Image rendering globals")]
public sealed class PowerPointItemRefreshTests
{
    [Theory]
    [InlineData(true, false)] // the output: another list, the panel's buttons
    [InlineData(false, false)] // the preview, the same
    [InlineData(false, true)] // the preview, a default format button
    public void ARefreshKeepsThePowerPointItemsSlides(bool output, bool keepShownLine) => MonitorPresentationTests.RunOnSta(() =>
    {
        const BindingFlags part = BindingFlags.Instance | BindingFlags.NonPublic;
        var (width, height, border) = (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight, Gf.OutputScreen.TopBorderSize);
        var item = new SongSettings();
        using var lines = item.LyricsAndNotationsList;
        try
        {
            (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight) = (320, 180);
            Gf.InitializeVerseHeadings();
            item.Initialise();
            (item.Type, item.OutputStyleScreen, item.TotalSlides, item.CurSlide) = ("P", output, 19, 5);
            item.Slide = new int[20, 5];
            item.SongVerses[2] = 7;
            item.Slide[7, 0] = 2;
            // (the main form cannot be made in a test: one without its constructor)
            var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
            GC.SuppressFinalize(form);
            var refresh = typeof(FrmMain).GetMethod("RefreshSlidesFonts", part, [typeof(SongSettings), typeof(ImageTransitionControl.TransitionAction), typeof(bool)])!;

            // It ends with drawing the slide, which such a form cannot do.
            var drawing = Record.Exception(() => refresh.Invoke(form, [item, ImageTransitionControl.TransitionAction.None, keepShownLine]));

            Assert.True(item.Lyrics[3].FS_Font != null, "the refresh came past the fonts");
            Assert.Equal((19, 5, 7, 2), (item.TotalSlides, item.CurSlide, item.SongVerses[2], item.Slide[7, 0]));
            Assert.Contains("PP_Preview", drawing?.ToString() ?? "the slide is not drawn", StringComparison.Ordinal);

            // A song is cut into slides again: its own two lines, not the 19 slides that were there.
            (item.Type, item.CompleteLyrics) = ("D", "a line\nanother line");
            Record.Exception(() => refresh.Invoke(form, [item, ImageTransitionControl.TransitionAction.None, keepShownLine]));
            Assert.Equal((1, 2), (item.TotalSlides, lines.Items.Count));
        }
        finally
        {
            (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight, Gf.OutputScreen.TopBorderSize) = (width, height, border);
        }
    });

    /// <summary>The show window with a deck live is transparent over PowerPoint's show: a new background (another list, the
    /// gallery, the default colour) and the chords key leave it so, and leave the deck its slides. A song takes both.</summary>
    [Theory]
    [InlineData("Remote_DefaultBackgroundChanged")]
    [InlineData("Remote_BackgroundChanged")]
    [InlineData("ToggleShowNotations")]
    public void TheShowWindowLeavesALiveDeckSeenAndWhole(string change) => MonitorPresentationTests.RunOnSta(() =>
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var (width, height, border, toggled) = (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight, Gf.OutputScreen.TopBorderSize, Gf.Show.NotationsToggled);
        var item = Gf.LiveItem;
        var before = (item.Type, item.CompleteLyrics, item.OutputStyleScreen, item.TotalSlides, item.CurSlide, item.Slide);
        try
        {
            (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight) = (320, 180);
            Gf.InitializeVerseHeadings();
            item.Initialise();
            (item.Type, item.CompleteLyrics, item.OutputStyleScreen, item.TotalSlides, item.CurSlide) = ("P", " ", true, 19, 5);
            item.Slide = new int[20, 5];
            using var show = new FrmLaunchShow();
            var screen = (ImageTransitionControl)typeof(FrmLaunchShow).GetField("LiveScreen", any)!.GetValue(show)!;
            Gf.SetTransparentBackground(item, ref screen);
            var transparent = screen.NewBackgroundPicture;
            void Run() => Record.Exception(() => typeof(FrmLaunchShow).GetMethod(change, any)!.Invoke(show, null));

            Run();
            Assert.Same(transparent, screen.NewBackgroundPicture);
            Assert.Equal((19, 5), (item.TotalSlides, item.CurSlide));

            (item.Type, item.CompleteLyrics) = ("D", "a line\nanother line");
            Run();
            if (change == "ToggleShowNotations") Assert.Equal((1, 2), (item.TotalSlides, item.LyricsAndNotationsList.Items.Count));
            // (the drawing ends with the default background here; the picture before it is the item's own)
            else Assert.NotSame(transparent, screen.CurrentBackgroundPicture);
        }
        finally
        {
            (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight, Gf.OutputScreen.TopBorderSize, Gf.Show.NotationsToggled) = (width, height, border, toggled);
            item.Initialise();
            (item.Type, item.CompleteLyrics, item.OutputStyleScreen, item.TotalSlides, item.CurSlide, item.Slide) = before;
        }
    });
}
