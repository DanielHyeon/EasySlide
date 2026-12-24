using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Axicultus.Licensing;
using Axicultus.Localization;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Support;
using Axicultus.Wpf.Tests.Licensing;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a114: the licence session in the app's container, and the windows that show or ask it. The accounts service is the
/// loopback stand-in and the hardware is made up; the folder of the real licence is never used.
/// </summary>
[Collection("WPF Application")]
public sealed class LicenceAppTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly List<IDisposable> _open = [];

    public void Dispose()
    {
        App.Licence = null;
        foreach (var one in Enumerable.Reverse(_open)) one.Dispose();
        try { _folder.Delete(recursive: true); } catch (IOException) { }
    }

    private int _captionSessionsMade;

    private ServiceProvider Services(LicenceSession? licence)
    {
        App.Licence = licence;
        var services = new ServiceCollection();
        // The third value is the working folder: without it the tests write into the user's Documents folder.
        App.ConfigureServices(services, new SettingsServiceOptions(Path.Combine(_folder.FullName, "settings.json"), _folder.FullName, _folder.FullName), Dispatcher.CurrentDispatcher);
        var made = services.Single(service => service.ServiceType == typeof(CaptionSession)).ImplementationFactory!;
        services.AddSingleton(sp => { _captionSessionsMade++; return (CaptionSession)made(sp); }); // (the last one counts)
        var provider = services.BuildServiceProvider();
        _open.Add(provider);
        provider.GetRequiredService<ISettingsService>().Current.General.WorkingFolder.Should().StartWith(_folder.FullName);
        return provider;
    }

    private static LicenceSession Fixed(LicenceGateKind kind) => LicenceSession.Fixed(LicenceGateTests.GateOf(kind));

    // The app's control styles; the shared test application has the tokens only.
    private static void EnsureStyles()
    {
        var resources = Application.Current.Resources;
        foreach (var (key, file) in new[] { ("EsButton.Primary", "Controls/EsButton.xaml"), ("EsTextBox.Default", "Controls/EsTextBox.xaml") })
            if (!resources.Contains(key))
                resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Axicultus;component/{file}", UriKind.Absolute) });
    }

    private static async Task Settle() => await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Click(FrameworkElement part, string handler) =>
        Window.GetWindow(part)!.GetType().GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window.GetWindow(part), [part, new RoutedEventArgs()]);

    // ---- the container ----

    [Fact]
    public void WithoutAStartTheContainerHasASessionThatChecksNothing() => StaHelper.RunOnSta(() =>
    {
        var services = Services(null);
        var session = services.GetRequiredService<LicenceSession>();

        session.Gate.Should().BeSameAs(LicenceGate.Off);
        session.CanRegister.Should().BeFalse();
        services.GetRequiredService<LicenceSession>().Should().BeSameAs(session);
        services.GetRequiredService<MainViewModel>().IsLicenceBannerVisible.Should().BeFalse();
        services.GetRequiredService<CaptionSession>().MayShow().Should().BeTrue();
        services.GetRequiredService<CaptionSession>().Refusal().Should().BeNull();
    });

    [Fact]
    public void TheSessionOfTheStartReachesTheShellAndTheCaptions() => StaHelper.RunOnSta(() =>
    {
        var session = Fixed(LicenceGateKind.Grace);
        var services = Services(session);

        services.GetRequiredService<LicenceSession>().Should().BeSameAs(session);
        var shell = services.GetRequiredService<MainViewModel>();
        shell.LicenceBannerText.Should().Be(LicenceText.Banner(session.Gate));
        shell.PublishNotice("come in").Should().BeFalse();
        // Critic C3: the caption that is refused is not "on" either, so nothing appears by itself later.
        var captions = services.GetRequiredService<CaptionSession>();
        captions.SetVisible(true);
        captions.Visible.Should().BeFalse();
    });

    // design.md 5: the console's own buttons tell the reason in the console and at the place of the banner.
    [Theory]
    [InlineData(LicenceGateKind.Checking)]
    [InlineData(LicenceGateKind.Grace)]
    [InlineData(LicenceGateKind.Locked)]
    [InlineData(LicenceGateKind.Valid)]
    public void ACaptionRefusedInTheConsoleIsToldInTheShellToo(LicenceGateKind kind) => StaHelper.RunOnSta(() =>
    {
        var session = Fixed(kind);
        var services = Services(session);
        var shell = services.GetRequiredService<MainViewModel>();
        var captions = services.GetRequiredService<CaptionSession>();
        App.FollowLicence(session, shell, Dispatcher.CurrentDispatcher);
        string why = LicenceText.Refusal(session.Gate, LicenceAction.SendOutsideOrder) ?? "";
        var console = new CaptionConsoleViewModel(captions) { DraftText = "a line" };
        var told = new List<string>();
        console.Refused += told.Add;

        foreach (var button in new[] { console.TakeCommand, console.ToggleVisibleCommand })
        {
            captions.SetVisible(false);
            shell.ApplyLicence(); // (takes the reason before away)
            told.Clear();
            button.Execute(null);
            told.Should().Equal(why.Length > 0 ? [why] : []);
            shell.LicenceRefusalText.Should().Be(why);
            if (why.Length > 0) shell.StatusText.Should().Be(why);
            captions.Visible.Should().Be(why.Length == 0);
        }
    });

    // The caption session reads its style file: it is made when it is first needed, and also then its refusals reach the shell.
    [Theory]
    [InlineData(LicenceGateKind.Off)]
    [InlineData(LicenceGateKind.Locked)]
    public void FollowingTheLicenceMakesNoCaptionSession(LicenceGateKind kind) => StaHelper.RunOnSta(() =>
    {
        var services = Services(Fixed(kind));
        var session = services.GetRequiredService<LicenceSession>();
        var shell = services.GetRequiredService<MainViewModel>();
        App.FollowLicence(session, shell, Dispatcher.CurrentDispatcher);
        _captionSessionsMade.Should().Be(0);

        string? why = LicenceText.Refusal(session.Gate, LicenceAction.SendOutsideOrder);
        services.GetRequiredService<CaptionSession>().Refusal().Should().Be(why);
        _captionSessionsMade.Should().Be(1);
        shell.LicenceRefusalText.Should().Be(why ?? "");
    });

    // Critic A3: the console tells the reason and keeps its draft (it catches what Restore throws).
    [Fact]
    public Task ARefusedRecoveryGivesTheReason() => StaHelper.RunOnStaAsync(() =>
    {
        var services = Services(Fixed(LicenceGateKind.Locked));
        var shell = services.GetRequiredService<MainViewModel>();
        ICaptionQueueRecovery host = new MainViewModelCaptionHost(shell, services.GetRequiredService<CameraOwnership>(), null, new OperationalErrorLog(_folder.FullName));
        var row = MainViewModelCaptionHost.ToRecovery(new LiveQueueItem("r", "r", LiveItemKinds.Song));

        host.Invoking(it => it.Restore([row], "", 0)).Should().Throw<InvalidOperationException>()
            .WithMessage(LicenceText.Refusal(LicenceGateTests.GateOf(LicenceGateKind.Locked), LicenceAction.EditLists));

        shell.Queue.Should().BeEmpty();
        return Task.CompletedTask;
    });

    // ---- an answer ----

    private async Task<(LicenceSession Session, StandInServer Server)> NotRegistered()
    {
        var server = await StandInServer.StartAsync();
        var http = new HttpClient();
        var session = new LicenceSession(new LicenceCheckOptions(server.Address, TestLicences.Keys) { TimeLimit = TimeSpan.FromSeconds(10) },
            Path.Combine(_folder.FullName, "licence"), static () => TestPc.Reads(), http, new ManualTime());
        _open.Add(http);
        _open.Add(session);
        return (session, server);
    }

    [Fact]
    public Task TheShellShowsAnAnswerThatComesOnAnotherThread() => StaHelper.RunOnStaAsync(async () =>
    {
        var (session, server) = await NotRegistered();
        await using var end = server;
        var services = Services(session);
        var shell = services.GetRequiredService<MainViewModel>();
        int uiThread = Environment.CurrentManagedThreadId, told = 0;
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MainViewModel.LicenceBannerText)) return;
            told++;
            Environment.CurrentManagedThreadId.Should().Be(uiThread);
        };
        App.FollowLicence(session, shell, Dispatcher.CurrentDispatcher);
        told.Should().Be(1, "an answer from before the window is shown");
        shell.IsLicenceBannerVisible.Should().BeFalse();

        await session.StartAsync();
        await Settle();

        told.Should().Be(2);
        shell.LicenceBannerText.Should().Be(LicenceText.Get("Licence", "Banner_NotRegistered"));
    });

    // ---- the licence window ----

    private static T Part<T>(Window window, string name) where T : class => (T)window.FindName(name);

    private static LicenceWindow Window_(LicenceSession session)
    {
        EnsureStyles();
        var window = new LicenceWindow(session) { ShowActivated = false, ShowInTaskbar = false, Left = -4000, Top = -4000, WindowStartupLocation = WindowStartupLocation.Manual };
        ((FrameworkElement)window.Content).UpdateLayout();
        return window;
    }

    [Theory]
    [InlineData(LicenceGateKind.Off)]
    [InlineData(LicenceGateKind.Checking)]
    [InlineData(LicenceGateKind.Valid)]
    [InlineData(LicenceGateKind.Warning)]
    [InlineData(LicenceGateKind.Grace)]
    [InlineData(LicenceGateKind.Locked)]
    [InlineData(LicenceGateKind.NotRegistered)]
    [InlineData(LicenceGateKind.NotThisPc)]
    [InlineData(LicenceGateKind.HardwareUnreadable)]
    public Task TheWindowShowsEveryState(LicenceGateKind kind) => StaHelper.RunOnStaAsync(async () =>
    {
        var gate = kind is LicenceGateKind.Off or LicenceGateKind.Checking ? LicenceGateTests.GateOf(kind)
            : LicenceGate.Of(new(Enum.Parse<LicenceCheckKind>(kind.ToString())) { DaysLeft = 5, Plan = "standard", RefusalCode = "device_limit" });
        var window = Window_(LicenceSession.Fixed(gate));
        window.Measure(new Size(480, 900));
        window.Arrange(new Rect(0, 0, 480, 900));
        await Settle();

        Part<TextBlock>(window, "StateText").Text.Should().Be(LicenceText.State(gate));
        var model = (LicenceWindowViewModel)window.DataContext;
        model.HoldsLicence.Should().Be(gate.HoldsLicence);
        model.Details.Should().Equal(LicenceText.Details(gate));
        if (gate.HoldsLicence) model.Plan.Should().Be(LicenceText.Plan("standard"));
        Part<TextBlock>(window, "DaysLeftText").Text.Should().Be(kind is LicenceGateKind.Valid or LicenceGateKind.Warning or LicenceGateKind.Grace ? "5" : "");
        Part<StackPanel>(window, "SignInPart").Visibility.Should().Be(Visibility.Collapsed, "there is no server to sign in at");
        window.Close();
    });

    [Fact]
    public Task ARegistrationShowsItsAnswerForgetsThePasswordAndKeepsTheWindowUntilThen() => StaHelper.RunOnStaAsync(async () =>
    {
        var (session, server) = await NotRegistered();
        await using var end = server;
        await session.StartAsync();
        var shell = Services(session).GetRequiredService<MainViewModel>();
        server.Requests.Should().BeEmpty();
        var window = Window_(session);
        window.Registered = shell.ApplyLicence;
        var model = (LicenceWindowViewModel)window.DataContext;
        model.PcName.Should().Be(Environment.MachineName);
        Part<StackPanel>(window, "SignInPart").Visibility.Should().Be(Visibility.Visible);
        server.Requests.Should().BeEmpty("the window asks nothing by itself");
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        var password = Part<PasswordBox>(window, "Password");
        model.Email = "booth@example.org";
        model.PcName = "Booth";

        // refused: the reason, and the inputs are there again
        server.Refuses(401, "bad_credentials");
        password.Password = TestPc.Password;
        shell.PublishNotice("come in").Should().BeFalse();
        await Register(window, model, () => closed);
        model.Message.Should().Be(LicenceText.Get("Licence", "Error_bad_credentials"));
        password.Password.Should().BeEmpty();
        shell.LicenceRefusalText.Should().BeEmpty("the shell was told");

        // accepted
        server.Registers(TestPc.Issued);
        password.Password = TestPc.Password;
        await Register(window, model, () => closed);
        model.Message.Should().Be(LicenceText.Get("Licence", "Register_Done"));
        await Settle();
        Part<TextBlock>(window, "StateText").Text.Should().Be(LicenceText.State(session.Gate));
        session.Gate.Kind.Should().Be(LicenceGateKind.Valid);
        shell.IsLicenceBannerVisible.Should().BeFalse();
        password.Password.Should().BeEmpty();
        Directory.EnumerateFiles(_folder.FullName, "*", SearchOption.AllDirectories).Where(file => File.ReadAllText(file).Contains(TestPc.Password)).Should().BeEmpty();

        window.Close();
        closed.Should().BeTrue();
    });

    // As in the other app: nothing is sent before the three boxes are filled.
    [Fact]
    public Task TheButtonNeedsTheAddressThePasswordAndTheNameOfThePc() => StaHelper.RunOnStaAsync(async () =>
    {
        var (session, server) = await NotRegistered();
        await using var end = server;
        var window = Window_(session);
        await Settle();
        var (email, password, pcName) = (Part<TextBox>(window, "Email"), Part<PasswordBox>(window, "Password"), Part<TextBox>(window, "PcName"));
        var register = Part<Button>(window, "Register");
        pcName.Text.Should().Be(Environment.MachineName);
        register.IsEnabled.Should().BeFalse("nothing is typed yet");

        email.Text = "booth@example.org";
        register.IsEnabled.Should().BeFalse();
        password.Password = TestPc.Password;
        register.IsEnabled.Should().BeTrue();
        foreach (var box in new[] { email, pcName })
        {
            string text = box.Text;
            box.Text = " ";
            register.IsEnabled.Should().BeFalse();
            box.Text = text;
            register.IsEnabled.Should().BeTrue();
        }
        password.Clear();
        register.IsEnabled.Should().BeFalse();
        window.Close();
    });

    private static async Task Register(LicenceWindow window, LicenceWindowViewModel model, Func<bool> closed)
    {
        Part<Button>(window, "Register").IsEnabled.Should().BeTrue();
        Click(Part<Button>(window, "Register"), "Register_Click");
        model.IsIdle.Should().BeFalse();
        model.Message.Should().Be(LicenceText.Get("Licence", "Window_Working"));
        window.Close();
        closed().Should().BeFalse("the answer is waited for");
        for (int tries = 0; !model.IsIdle && tries < 500; tries++) await Task.Delay(20);
        model.IsIdle.Should().BeTrue();
        await Settle();
    }

    [Fact]
    public Task AnOpenWindowFollowsTheCheckAndAClosedOneDoesNot() => StaHelper.RunOnStaAsync(async () =>
    {
        var (session, server) = await NotRegistered();
        await using var end = server;
        var window = Window_(session);
        await Settle();
        Part<TextBlock>(window, "StateText").Text.Should().Be(LicenceText.State(LicenceGate.Checking));

        await session.StartAsync();
        await Settle();
        Part<TextBlock>(window, "StateText").Text.Should().Be(LicenceText.State(session.Gate));

        window.Close();
        typeof(LicenceSession).GetField("Changed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session).Should().BeNull();
    });

    [Fact]
    public Task TheLabelsOfTheWindowAreInBothLanguages() => StaHelper.RunOnStaAsync(async () =>
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            foreach (string language in new[] { UiLanguage.English, UiLanguage.Korean })
            {
                System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(language);
                var window = Window_(Fixed(LicenceGateKind.Off));
                window.Title.Should().Be(LicenceText.Get("Licence", "Window_Title"));
                await Settle();
                foreach (string input in new[] { "Email", "Password", "PcName" }) // (what a screen reader says)
                    ((TextBlock)System.Windows.Automation.AutomationProperties.GetLabeledBy(Part<Control>(window, input))).Text.Should().Be(LicenceText.Get("Licence", "Window_" + input)).And.NotStartWith("[");
                window.Close();
            }
        }
        finally { System.Globalization.CultureInfo.CurrentUICulture = before; }
    });

    // ---- the other windows ----

    [Theory]
    [InlineData(LicenceGateKind.Grace)]
    [InlineData(LicenceGateKind.Valid)]
    public Task AnAlertIsRefusedBeforeItIsRemembered(LicenceGateKind kind) => StaHelper.RunOnStaAsync(async () =>
    {
        EnsureStyles();
        var services = Services(Fixed(kind));
        var shell = services.GetRequiredService<MainViewModel>();
        shell.LoadQueue([new LiveQueueItem("a", "a", LiveItemKinds.Song) { Lyrics = "words" }]);
        shell.SelectedItem = shell.Queue[0];
        services.GetRequiredService<ILiveSessionService>().GoLive(shell.Queue[0], "monitor");
        var window = new OutputAlertsWindow(shell, services.GetRequiredService<ISettingsService>());
        var message = Part<ComboBox>(window, "Message");
        message.Text = "car 1234";

        Click(message, "Message_Click");
        await Settle();

        bool shown = kind == LicenceGateKind.Valid;
        (shell.Session.Current.MessageAlert != null).Should().Be(shown);
        message.Items.Count.Should().Be(shown ? 1 : 0);
        message.Text.Should().Be("car 1234");
        (shell.LicenceRefusalText.Length > 0).Should().Be(!shown);
        window.Close();
    });

    [Fact]
    public Task TheListWindowShowsWhyAChangeWasRefused() => StaHelper.RunOnStaAsync(async () =>
    {
        EnsureStyles();
        var services = Services(Fixed(LicenceGateKind.Grace));
        var shell = services.GetRequiredService<MainViewModel>();
        var window = new ManageWorshipListsWindow(shell, services.GetRequiredService<IPraiseBookStore>());
        var reason = Part<TextBlock>(window, "LicenceRefusal");
        await Settle();
        reason.Visibility.Should().Be(Visibility.Collapsed);

        shell.RefuseListEdit(); // (the buttons ask first: LicenceSourceTests. A click here could open a message box.)
        await Settle();

        reason.Text.Should().Be(LicenceText.Refusal(LicenceGateTests.GateOf(LicenceGateKind.Grace), LicenceAction.EditLists));
        reason.Visibility.Should().Be(Visibility.Visible);
        window.Close();
    });

    // The start check may answer while the question of a Trash button is open: the box that reports what could not be moved stays shut.
    [Theory]
    [InlineData(LicenceGateKind.Grace)]
    [InlineData(LicenceGateKind.Locked)]
    public Task ARefusalOfTheTrashIsNoBox(LicenceGateKind kind) => StaHelper.RunOnStaAsync(async () =>
    {
        EnsureStyles();
        var services = Services(Fixed(kind));
        var shell = services.GetRequiredService<MainViewModel>();
        var window = new ManageWorshipListsWindow(shell, services.GetRequiredService<IPraiseBookStore>());

        window.TrashReport(() => shell.RestoreWorshipLists(["old"]), 1, restore: true).Should().BeNull();
        await Settle();
        Part<TextBlock>(window, "LicenceRefusal").Text.Should().Be(LicenceText.Refusal(LicenceGateTests.GateOf(kind), LicenceAction.EditLists));
        window.TrashReport(() => shell.DeleteTrashedWorshipLists(["old"]), 1, restore: false).Should().BeNull();

        // Another reason in the seconds after a refusal is told.
        window.TrashReport(() => 0, 1, restore: true).Should().Be(Axicultus.Wpf.Localization.UiText.Format("ManageWorshipListsWindow", "RestoreIncomplete", 1, 0, shell.StatusText));
        window.TrashReport(() => 1, 1, restore: true).Should().BeNull();
        window.Close();
    });

    [Fact]
    public Task TheLibraryWindowStaysOpenWhenItsSongMayNotBeAdded() => StaHelper.RunOnStaAsync(async () =>
    {
        EnsureStyles();
        var services = Services(Fixed(LicenceGateKind.Grace));
        var window = services.GetRequiredService<LibraryWindow>();
        var library = (LibraryViewModel)window.DataContext;
        library.SelectedSong = new SongSummary(9, "song", "", 1, 0, "", "", "words");
        window.RefuseAdd = () => "the reason";

        Click(window, "AddToLive_Click"); // (an accepted song closes the window, which throws here: it is not on the screen)
        await Settle();

        window.SelectedSongForLive.Should().BeNull();
        library.StatusMessage.Should().Be("the reason");
        window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSourceTabsSayAddedOnlyWhenItWas(bool refused)
    {
        var added = new List<string>();
        var decks = new PowerPointLibraryViewModel(new PowerPointLibraryService(), added.Add, _folder.FullName) { RefuseAdd = () => refused };
        var clips = new MediaLibraryViewModel(new MediaLibraryService(null), added.Add, _folder.FullName) { RefuseAdd = () => refused };
        File.WriteAllText(Path.Combine(_folder.FullName, "a.pptx"), "x");
        File.WriteAllText(Path.Combine(_folder.FullName, "a.mp4"), "x");
        decks.LoadCommand.Execute(null);
        clips.LoadCommand.Execute(null);
        var (deckText, clipText) = (decks.StatusText, clips.StatusText);

        decks.AddFiles(decks.Presentations.ToList()).Should().Be(refused ? 0 : 1);
        clips.AddFiles(clips.MediaFiles.ToList()).Should().Be(refused ? 0 : 1);

        added.Should().HaveCount(refused ? 0 : 2);
        (decks.StatusText == deckText, clips.StatusText == clipText).Should().Be((refused, refused));
    }

    private sealed class NoNotes : IWorshipSessionNotes
    {
        public string GetNotes(string sessionKey) => "";
        public bool SetNotes(string sessionKey, string notes) => false;
    }

    [Theory]
    [InlineData("the reason")]
    [InlineData("")]
    public void TheNoticeAndNotesWindowsGiveTheReason(string why)
    {
        string Tried(Action action) { action(); return why; }
        var notice = new NoticeScreenViewModel((_, _) => false, () => { }, "text", new InfoScreenStore(_folder.FullName), (_, _) => false) { RefusalOf = Tried };
        notice.SendCommand.Execute(null);
        notice.StatusText.Should().Be(why.Length > 0 ? why : Axicultus.Wpf.Localization.UiText.Get("NoticeScreenWindow", "OutputClosed"));
        notice.AddToQueueCommand.Execute(null);
        notice.StatusText.Should().Be(why.Length > 0 ? why : Axicultus.Wpf.Localization.UiText.Get("NoticeScreenWindow", "AddFailed"));

        var notes = new WorshipSessionNotesViewModel(new NoNotes(), "sunday") { NotesText = "bread", RefusalOf = Tried };
        notes.SaveCommand.Execute(null);
        notes.StatusText.Should().Be(why.Length > 0 ? why : Axicultus.Wpf.Localization.UiText.Get("WorshipSessionNotesWindow", "SaveFailed"));
    }
}
