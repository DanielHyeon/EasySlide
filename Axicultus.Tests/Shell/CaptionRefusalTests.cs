using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a114: the app may say that no caption can be shown now (the licence). What is on air, the typed line and the history
// then stay as they are, and the console says why. Hiding is never refused.
public sealed partial class CaptionConsoleTests
{
    private const string Why = "Not now, and this is why.";

    [Fact]
    public void ASessionAllowsCaptionsUnlessTheAppSaysNo() => StaHelper.RunOnSta(() =>
    {
        using var session = new CaptionSession(new FakeCaptionHost().Live);

        Assert.True(session.MayShow());
        Assert.Null(session.Refusal());
    });

    [Fact]
    public void ARefusedCaptionChangesNothingInTheSession() => StaHelper.RunOnSta(() =>
    {
        using var session = new CaptionSession(new FakeCaptionHost().Live);
        session.Publish("on air");
        session.Mirror(true);
        session.MayShow = () => false;
        var before = session.Published;

        session.Publish("new line");

        Assert.Same(before, session.Published);
        Assert.Equal("on air", session.PublicText);
        Assert.True(session.Visible);
        Assert.True(session.Mirroring);

        // Hiding, and a line that is only made ready, are not asked about.
        session.SetVisible(false);
        Assert.False(session.Visible);
        session.Publish("ready", show: false);
        Assert.Equal("ready", session.ReadyText);
        Assert.False(session.Visible);

        session.SetVisible(true);
        Assert.False(session.Visible);
        Assert.Equal("", session.PublicText);

        session.MayShow = () => true;
        session.SetVisible(true);
        Assert.Equal("ready", session.PublicText);
    });

    [Fact]
    public Task ARefusedLineStaysInTheBoxAndTheConsoleSaysWhy() => FakeCaptionHost.WithConsole((console, session, _, _) =>
    {
        var editor = (CaptionConsoleViewModel)console.DataContext;
        int saves = 0;
        editor.SaveRequested += () => saves++;
        editor.IsInstant = false;
        bool may = false;
        session.MayShow = () => may;
        session.Refusal = () => Why;
        console.Draft.Text = "a line";
        saves = 0;

        foreach (var send in new System.Action[]
                 {
                     () => Assert.True(Press(console.Draft, Key.Enter)),
                     () => editor.TakeFromShortcut(isRepeat: false),
                     () => editor.TakeCommand.Execute(null),
                 })
        {
            console.Status.Text = "";
            send();
            Assert.Equal("a line", console.Draft.Text);
            Assert.Equal(Why, console.Status.Text);
        }
        Assert.Empty(session.History);
        Assert.Equal(0, saves);
        Assert.False(session.Visible);
        Assert.Equal("", session.ReadyText);

        may = true;
        Assert.True(Press(console.Draft, Key.Enter));
        Assert.Equal("a line", session.PublicText);
        Assert.Equal("", console.Draft.Text);
        Assert.Equal("", console.Status.Text); // the reason no longer holds
        Assert.Single(session.History);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ARefusedLineThatIsAlreadyMadeReadyIsNotInTheHistory() => FakeCaptionHost.WithConsole((console, session, _, _) =>
    {
        ((CaptionConsoleViewModel)console.DataContext).IsInstant = true; // send while typing
        session.MayShow = () => false;
        console.Draft.Text = "a line";
        Assert.Equal("a line", session.ReadyText); // the session holds it, not shown

        Assert.True(Press(console.Draft, Key.Enter));

        Assert.Empty(session.History);
        Assert.Equal("a line", console.Draft.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheOnAirSwitchIsRefusedButHidingIsNot() => FakeCaptionHost.WithConsole((console, session, _, _) =>
    {
        session.Publish("a caption");
        session.MayShow = () => false;
        session.Refusal = () => Why;

        console.ToggleOnAir();
        Assert.False(session.Visible);
        Assert.NotEqual(Why, console.Status.Text);

        console.ToggleOnAir();
        Assert.False(session.Visible);
        Assert.Equal(Why, console.Status.Text);

        session.MayShow = () => true;
        console.ToggleOnAir();
        Assert.True(session.Visible);
        Assert.Equal("", console.Status.Text); // the reason no longer holds

        console.ToggleOnAir();
        session.MayShow = () => false;
        console.ToggleOnAir();
        // A message that came since is not wiped when a caption goes on air.
        console.Status.Text = "another message";
        session.MayShow = () => true;
        console.ToggleOnAir();
        Assert.True(session.Visible);
        Assert.Equal("another message", console.Status.Text);
        return Task.CompletedTask;
    });
}
