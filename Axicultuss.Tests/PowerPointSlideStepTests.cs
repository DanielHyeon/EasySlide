using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NetOffice.PowerPointApi.Enums;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

public class PowerPointSlideStepTests
{
    // a136: going to the slide the show is on ends that slide's automatic video or its transition.
    [Theory]
    [InlineData(PpSlideShowState.ppSlideShowRunning, 2, 2, false)]
    [InlineData(PpSlideShowState.ppSlideShowRunning, 1, 2, true)]
    [InlineData(PpSlideShowState.ppSlideShowPaused, 2, 2, true)]
    [InlineData(PpSlideShowState.ppSlideShowBlackScreen, 2, 2, true)]
    [InlineData(PpSlideShowState.ppSlideShowWhiteScreen, 2, 2, true)]
    public void ARunningShowIsAskedToGoOnlyToAnotherSlide(PpSlideShowState state, int shown, int wanted, bool asked) =>
        Assert.Equal(asked ? 1 : 0, Asked(state, () => shown, wanted));

    [Fact]
    public void AnEndedShowHasNoSlideToReadAndIsAskedToGo() =>
        Assert.Equal(1, Asked(PpSlideShowState.ppSlideShowDone, () => throw new InvalidOperationException(), 2));

    // The show itself needs PowerPoint, so the call is checked in the source: Refresh (F5) goes only through the rule.
    [Fact]
    public void Refresh_MovesTheShowThroughTheRule()
    {
        string code = File.ReadAllText(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "OfficeLib", "PowerPoint.cs"));
        Match refresh = Regex.Match(code, @"case OfficeLibKeys\.F5:(.*?)break;", RegexOptions.Singleline);
        Assert.Matches(@"^\s*int slide = InCurSlide;\s*GoToSlideUnlessShown\(view\.State, \(\) => view\.Slide\.SlideIndex, slide, \(\) => view\.GotoSlide\(slide, MsoTriState\.msoFalse\)\);\s*$", refresh.Groups[1].Value);
    }

    private static int Asked(PpSlideShowState state, Func<int> shown, int wanted)
    {
        int asked = 0;
        PowerPoint.GoToSlideUnlessShown(state, shown, wanted, () => asked++);
        return asked;
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
