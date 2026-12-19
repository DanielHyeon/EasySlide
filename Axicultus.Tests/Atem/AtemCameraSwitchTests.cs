using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using Axicultus.Atem;
using Axicultus.Localization;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Atem;

/// <summary>
/// The camera row, its settings window and the switch that owns them (a052 Phase 2), through a fake connection: no network,
/// no COM. The row is laid out at the widths given, not in a window the screen sizes; the settings window is shown without
/// taking the activation from other tests' windows.
/// </summary>
public sealed class AtemCameraSwitchTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "axicultus-atem-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private string FilePath => Path.Combine(_folder, AtemSettings.FileName);

    /// <summary>A connection as the library's: its events on a pool thread, never waiting for the UI.</summary>
    private sealed class FakeConnection(AtemSettings settings) : IAtemConnection
    {
        public AtemSettings Settings { get; } = settings;
        private volatile AtemStatus _status = new(AtemState.NotConnected);
        public AtemStatus Status => _status;
        public event EventHandler<AtemStatus>? StatusChanged;
        public readonly List<int> Cuts = [];
        public int Starts, Reconnects, Disposals;
        public bool SubscribedAtStart;
        public bool CutTaken = true;
        public Exception? Fails; // thrown by every method
        public readonly ConcurrentQueue<Exception> HandlerErrors = new();

        public void Start()
        {
            Starts++;
            SubscribedAtStart = StatusChanged != null;
            if (Fails != null) throw Fails;
        }

        public void Reconnect()
        {
            Reconnects++;
            if (Fails != null) throw Fails;
        }

        public Task<bool> SetProgramInputAsync(int camera)
        {
            Cuts.Add(camera);
            if (Fails != null) throw Fails;
            return Task.FromResult(CutTaken);
        }

        public void Dispose()
        {
            Disposals++;
            if (Fails != null) throw Fails;
        }

        public Task Report(AtemStatus status) => Task.Run(() =>
        {
            _status = status;
            try { StatusChanged?.Invoke(this, status); }
            catch (Exception e) { HandlerErrors.Enqueue(e); }
        });
    }

    private sealed record Run(AtemCameraSwitch Atem, List<FakeConnection> Made, ConcurrentQueue<string> Log, ConcurrentQueue<string> Failures)
    {
        public AtemCameraRow Row => Atem.Row;
        public FakeConnection Connection => Made[^1];
    }

    /// <param name="json">atem.json as kept in the folder (none when null: not used).</param>
    /// <param name="createFails">From the second connection on, making one throws.</param>
    private Task WithSwitch(Func<Run, Task> exercise, string? json = null, string language = UiLanguage.Korean, bool createFails = false) =>
        StaHelper.RunOnStaAsync(async () =>
        {
            InLanguage(language);
            if (json != null)
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllText(FilePath, json);
            }
            var made = new List<FakeConnection>();
            var log = new ConcurrentQueue<string>();
            var failures = new ConcurrentQueue<string>();
            void Log(string line, bool failure)
            {
                log.Enqueue(line);
                if (failure) failures.Enqueue(line);
            }
            var atem = new AtemCameraSwitch(_folder, Log, element => CaptionTheme.Apply(element, dark: false), settings =>
            {
                if (settings.Mode == AtemMode.NotUsed) return null;
                if (createFails && made.Count > 0) throw new InvalidOperationException("no connection made");
                var connection = new FakeConnection(settings);
                made.Add(connection);
                return connection;
            })
            {
                ShowSettings = window =>
                {
                    window.ShowActivated = false;
                    window.Show();
                },
            };
            // The stand-in output column the row is in: it sizes the window, which sizes to it (the screen holds a window, not
            // its content, to its size).
            var main = new Window
            {
                ShowActivated = false, ShowInTaskbar = false, SizeToContent = SizeToContent.WidthAndHeight,
                Content = new Border { Width = 440, Child = atem.Row },
            };
            try
            {
                main.Show();
                await Idle();
                await exercise(new Run(atem, made, log, failures));
            }
            finally
            {
                atem.Dispose();
                main.Close();
                foreach (var connection in made) Assert.Empty(connection.HandlerErrors);
            }
        });

    // The UI thread in that language, as UiLanguage.Apply leaves it (without the process-wide default the other tests
    // read): what its loop runs later (a status shown) too, not only this async flow.
    private static void InLanguage(string language)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentUICulture = culture;
        using (ExecutionContext.SuppressFlow())
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(() => Thread.CurrentThread.CurrentUICulture = culture);
    }

    private const string Usb = """{"mode":"usb"}""";

    private static Task Idle() => Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    // A status from the connection's pool thread, and everything it queued on the UI thread done.
    private static async Task Report(FakeConnection connection, AtemStatus status)
    {
        await connection.Report(status);
        await Idle();
    }

    private static async Task Until(Func<bool> done, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "not within 30 s: " + what);
            await Task.Delay(10);
            await Idle();
        }
    }

    // The row as its column gives it the width (the height is its own).
    private static void Lay(FrameworkElement row, double width)
    {
        ((FrameworkElement)row.Parent).Width = width;
        row.UpdateLayout();
    }

    private static Rect Bounds(FrameworkElement element, System.Windows.Media.Visual within) =>
        element.TransformToAncestor(within).TransformBounds(new Rect(element.RenderSize));

    private static void Click(Button button) => ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();

    private static IEnumerable<Button> Cameras(AtemCameraRow row) => Enumerable.Range(1, 4).Select(row.Camera);

    private static bool Pressed(Button camera) => camera.Tag is true;

    private static string Tip(FrameworkElement element) => element.ToolTip as string ?? "";

    private static bool HasHangul(string text) => text.Any(c => c is >= '가' and <= '힣');

    // ---- not used ----

    [Theory]
    [InlineData(UiLanguage.Korean, "ATEM을 쓰지 않음 · ⚙에서 켜기")]
    [InlineData(UiLanguage.English, "ATEM not used · turn it on with ⚙")]
    public Task NotUsedShowsTheRowWithOnlyTheSettingsButtonOn(string language, string text) => WithSwitch(run =>
    {
        Assert.Empty(run.Made);
        Assert.Null(run.Atem.Connection);
        Assert.All(Cameras(run.Row), camera => Assert.False(camera.IsEnabled));
        Assert.True(run.Row.SettingsButton.IsEnabled);
        Assert.Equal(text, AtemCameraRow.Describe(run.Atem.Status));
        Assert.Equal(text, Tip(run.Row.StatusDot)); // (a077: the dot's tip at the row's end)
        Assert.Equal(Visibility.Collapsed, run.Row.ReconnectButton.Visibility);
        Assert.Contains(text, Tip(run.Row.Camera(1)));
        Assert.True(run.Log.IsEmpty, string.Join("\n", run.Log)); // (a run without ATEM writes nothing)
        return Task.CompletedTask;
    }, language: language);

    // ---- every state and failure: the cameras off, the reason said ----

    public static TheoryData<AtemState, AtemFailure, string> NotConnected()
    {
        var data = new TheoryData<AtemState, AtemFailure, string>();
        foreach (var language in new[] { UiLanguage.Korean, UiLanguage.English })
        {
            data.Add(AtemState.NotConnected, AtemFailure.None, language);
            data.Add(AtemState.Connecting, AtemFailure.None, language);
            foreach (var failure in Enum.GetValues<AtemFailure>().Where(f => f != AtemFailure.None)) data.Add(AtemState.Failed, failure, language);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(NotConnected))]
    public Task NotConnectedTheCamerasAreOffAndTheReasonIsShown(AtemState state, AtemFailure failure, string language) => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 2));
        await Report(run.Connection, new(state, failure, 0, "HRESULT 0x80040154"));
        string text = AtemCameraRow.Describe(run.Atem.Status);
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.DoesNotContain("[", text); // (a missing text shows as [area.key])
        Assert.DoesNotContain("0x80040154", text); // (the detail is the log's)
        Assert.Equal(language == UiLanguage.Korean, HasHangul(text));
        Assert.EndsWith(text, Tip(run.Row.StatusDot));
        Assert.All(Cameras(run.Row), camera =>
        {
            Assert.False(camera.IsEnabled);
            Assert.False(Pressed(camera));
            Assert.Contains(text, Tip(camera));
        });
        Assert.True(run.Row.SettingsButton.IsEnabled);
        Assert.Contains(run.Log, line => line.Contains("0x80040154") && line.Contains(failure.ToString()));
    }, Usb, language);

    [Fact]
    public Task EveryFailureHasItsOwnWords() => StaHelper.RunOnStaAsync(() =>
    {
        foreach (var language in new[] { UiLanguage.Korean, UiLanguage.English })
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var texts = Enum.GetValues<AtemFailure>().Where(f => f != AtemFailure.None).Select(f => AtemCameraRow.Describe(new(AtemState.Failed, f)))
                .Concat([AtemCameraRow.Describe(null), AtemCameraRow.Describe(new(AtemState.NotConnected)), AtemCameraRow.Describe(new(AtemState.Connecting)),
                    AtemCameraRow.Describe(new(AtemState.Connected))]).ToList();
            Assert.Equal(texts.Count, texts.Distinct().Count());
        }
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(AtemFailure.UsbConnectionLost, UiLanguage.Korean, "USB 연결이 끊겼습니다. 다른 프로그램이 제어를 가져갔을 수 있습니다")]
    [InlineData(AtemFailure.SdkNotFound, UiLanguage.Korean, "ATEM Software Control을 찾을 수 없습니다(설치되지 않았거나 64비트 구성 요소가 없습니다)")]
    [InlineData(AtemFailure.SdkIncompatible, UiLanguage.Korean, "설치된 ATEM Software Control의 버전과 맞지 않습니다")]
    [InlineData(AtemFailure.UsbConnectionLost, UiLanguage.English, "Another program may have taken control")]
    [InlineData(AtemFailure.SdkNotFound, UiLanguage.English, "ATEM Software Control was not found (not installed, or without its 64-bit part)")]
    public Task TheReasonSaysWhatHappened(AtemFailure failure, string language, string words) => StaHelper.RunOnStaAsync(() =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        Assert.Contains(words, AtemCameraRow.Describe(new(AtemState.Failed, failure)));
        return Task.CompletedTask;
    });

    // A USB call stuck in the SDK blocks every later attempt: no promise of a retry every 30 s. A refusal's cause is a guess.
    [Theory]
    [InlineData(UiLanguage.Korean, "수 있습니다")]
    [InlineData(UiLanguage.English, "may")]
    public Task TheReasonPromisesNothingTheConnectionDoesNotKnow(string language, string maybe) => StaHelper.RunOnStaAsync(() =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        Assert.DoesNotContain("30", AtemCameraRow.Describe(new(AtemState.Failed, AtemFailure.UsbConnectTimedOut)));
        Assert.Contains(maybe, AtemCameraRow.Describe(new(AtemState.Failed, AtemFailure.Refused)));
        return Task.CompletedTask;
    });

    // ---- connected: the program input pressed ----

    [Fact]
    public Task ThePressedLookFollowsTheSwitchersProgramInput() => WithSwitch(async run =>
    {
        Assert.Equal(1, run.Connection.Starts);
        Assert.True(run.Connection.SubscribedAtStart);
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 2));
        Assert.All(Cameras(run.Row), camera => Assert.True(camera.IsEnabled));
        Assert.Equal([false, true, false, false], Cameras(run.Row).Select(Pressed));
        Assert.Equal("송출 중", AutomationProperties.GetItemStatus(run.Row.Camera(2)));
        Assert.Equal("", AutomationProperties.GetItemStatus(run.Row.Camera(1)));
        Assert.Equal("ATEM에 연결됨", Tip(run.Row.StatusDot));
        Assert.Equal(Visibility.Collapsed, run.Row.ReconnectButton.Visibility);
        // changed on the switcher itself
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 4));
        Assert.Equal([false, false, false, true], Cameras(run.Row).Select(Pressed));
        // black, bars, a media player...: no camera on program
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 0));
        Assert.All(Cameras(run.Row), camera => Assert.False(Pressed(camera)));
        Assert.All(Cameras(run.Row), camera => Assert.True(camera.IsEnabled));
    }, Usb);

    [Fact]
    public Task AClickSendsTheCutAndThePressedLookWaitsForTheSwitcher() => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        Click(run.Row.Camera(3));
        await Idle();
        Assert.Equal([3], run.Connection.Cuts);
        Assert.Equal([true, false, false, false], Cameras(run.Row).Select(Pressed));
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 3));
        Assert.Equal([false, false, true, false], Cameras(run.Row).Select(Pressed));
        // each button its own input
        foreach (int camera in new[] { 1, 2, 4 }) Click(run.Row.Camera(camera));
        await Idle();
        Assert.Equal([3, 1, 2, 4], run.Connection.Cuts);
    }, Usb);

    [Fact]
    public Task ACutTheSwitcherDidNotTakeIsLoggedAndChangesNothing() => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        run.Connection.CutTaken = false;
        Click(run.Row.Camera(2));
        await Until(() => run.Log.Any(line => line.Contains("camera 2")), "the lost cut logged");
        Assert.Equal([true, false, false, false], Cameras(run.Row).Select(Pressed));
    }, Usb);

    [Fact]
    public Task AConnectionThatThrowsIsLoggedAndNothingEscapes() => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        run.Connection.Fails = new InvalidOperationException("broken connection");
        Click(run.Row.Camera(2));
        await Report(run.Connection, new(AtemState.Failed, AtemFailure.UsbConnectionLost));
        Click(run.Row.ReconnectButton);
        await Idle();
        Assert.Equal(1, run.Connection.Reconnects);
        Assert.True(run.Log.Count(line => line.Contains("broken connection")) >= 2, string.Join("\n", run.Log));
        run.Atem.Dispose(); // (its connection's Dispose throws too)
        Assert.Equal(1, run.Connection.Disposals);
    }, Usb);

    [Fact]
    public Task AConnectionThatFailsToStartIsLogged() => StaHelper.RunOnStaAsync(() =>
    {
        var log = new ConcurrentQueue<string>();
        using var atem = new AtemCameraSwitch(_folder, (line, _) => log.Enqueue(line), null, _ => new FakeConnection(new(AtemMode.Usb)) { Fails = new InvalidOperationException("no start") });
        Assert.Contains(log, line => line.Contains("no start"));
        Assert.All(Cameras(atem.Row), camera => Assert.False(camera.IsEnabled));
        return Task.CompletedTask;
    });

    // ---- reconnect ----

    [Theory]
    [InlineData(AtemState.Failed, AtemFailure.UsbConnectionLost, true)]
    [InlineData(AtemState.Failed, AtemFailure.SdkNotFound, true)]
    [InlineData(AtemState.Failed, AtemFailure.IncompatibleFirmware, true)]
    [InlineData(AtemState.Failed, AtemFailure.StateSync, true)]
    [InlineData(AtemState.Failed, AtemFailure.Unexpected, true)]
    [InlineData(AtemState.Failed, AtemFailure.ConnectionLost, true)]
    [InlineData(AtemState.Failed, AtemFailure.NoResponse, true)]
    [InlineData(AtemState.Failed, AtemFailure.InvalidAddress, false)]
    [InlineData(AtemState.Connected, AtemFailure.None, false)]
    [InlineData(AtemState.Connecting, AtemFailure.None, false)]
    [InlineData(AtemState.NotConnected, AtemFailure.None, false)]
    public Task ReconnectIsOfferedWhereTryingAgainCanHelp(AtemState state, AtemFailure failure, bool offered) => WithSwitch(async run =>
    {
        await Report(run.Connection, new(state, failure));
        Assert.Equal(offered ? Visibility.Visible : Visibility.Collapsed, run.Row.ReconnectButton.Visibility);
        if (!offered) return;
        Assert.True(run.Row.ReconnectButton.IsEnabled);
        Click(run.Row.ReconnectButton);
        await Idle();
        Assert.Equal(1, run.Connection.Reconnects);
        Assert.Empty(run.Connection.Cuts);
    }, Usb);

    // The second click of a double-click on "reconnect" is not a cut, even if the switcher answered in between and a camera
    // came under the pointer (a second guard: the cameras do not move, TheCamerasStayPutWhateverTheStatus).
    [Fact]
    public Task AClickOnACameraRightAfterReconnectIsNotSent() => WithSwitch(async run =>
    {
        long now = 10_000;
        run.Row.Clock = () => now;
        run.Row.DoubleClickTime = 500;
        await Report(run.Connection, new(AtemState.Failed, AtemFailure.UsbConnectionLost));
        Click(run.Row.ReconnectButton);
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        now += 499;
        Click(run.Row.Camera(2));
        await Idle();
        Assert.Empty(run.Connection.Cuts);
        now += 1;
        Click(run.Row.Camera(2));
        await Idle();
        Assert.Equal([2], run.Connection.Cuts);
    }, Usb);

    // ---- the keyboard: a cut is never made from it ----

    [Fact]
    public Task NoButtonTakesTheKeyboard() => WithSwitch(run =>
    {
        foreach (var button in Cameras(run.Row).Append(run.Row.SettingsButton).Append(run.Row.ReconnectButton))
        {
            Assert.False(button.Focusable);
            Assert.False(button.Content is string text && text.Contains('_'));
        }
        return Task.CompletedTask;
    });

    // ---- width ----

    [Theory]
    [InlineData(UiLanguage.Korean, "ATEM")] // (a077: "ATEM 1" to "ATEM 4" in both languages)
    [InlineData(UiLanguage.English, "ATEM")]
    public Task ANarrowRowShowsOnlyTheNumbersAndKeepsTheNames(string language, string camera) => WithSwitch(async run =>
    {
        // connected, and failed with "reconnect" taking room too
        foreach (var status in new AtemStatus[] { new(AtemState.Connected, AtemFailure.None, 1), new(AtemState.Failed, AtemFailure.UsbConnectionLost) })
        {
            await Report(run.Connection, status);
            // 440: the WPF app's default column; 336: Axicultuss's least with captions; 240: the WPF app's least
            foreach (double width in new[] { 440, 336, 300, 299, 240 })
            {
                Lay(run.Row, width);
                bool names = (string)run.Row.Camera(1).Content != "1";
                if (width < 300) Assert.False(names, $"names at {width} DIP ");
                if (width >= 440 && status.State == AtemState.Connected) Assert.True(names, $"numbers at {width} DIP");
                for (int n = 1; n <= 4; n++)
                {
                    var button = run.Row.Camera(n);
                    Assert.Equal(names ? $"{camera} {n}" : n.ToString(CultureInfo.InvariantCulture), button.Content);
                    Assert.Equal($"{camera} {n}", AutomationProperties.GetName(button));
                    Assert.Equal($"{camera} {n}", new ButtonAutomationPeer(button).GetName());
                    Assert.StartsWith($"{camera} {n}", Tip(button));
                }
                // The buttons and the status dot (a077) are never cut.
                foreach (var button in Cameras(run.Row).Append(run.Row.SettingsButton).Append(run.Row.ReconnectButton))
                    Assert.True(Bounds(button, run.Row).Right <= width + 0.5, $"at {width} DIP: {AutomationProperties.GetName(button)} ends at {Bounds(button, run.Row).Right:0.#}");
                Assert.True(Bounds(run.Row.StatusDot, run.Row).Right <= width + 0.5, $"at {width} DIP the status dot ends at {Bounds(run.Row.StatusDot, run.Row).Right:0.#}");
                Assert.InRange(run.Row.ActualHeight, 32, 36);
            }
        }
    }, Usb, language);

    // The cameras and the settings button are where the width puts them whatever the status (a click meant for "reconnect"
    // never lands on a camera that moved there), and "reconnect" never covers a place a camera has at that width.
    [Theory]
    [InlineData(UiLanguage.Korean)]
    [InlineData(UiLanguage.English)]
    public Task TheCamerasStayPutWhateverTheStatus(string language) => WithSwitch(run =>
    {
        var row = run.Row;
        AtemStatus?[] statuses =
        [
            null, new(AtemState.NotConnected), new(AtemState.Connecting),
            .. Enumerable.Range(0, 5).Select(input => new AtemStatus(AtemState.Connected, AtemFailure.None, input)),
            .. Enum.GetValues<AtemFailure>().Where(f => f != AtemFailure.None).Select(f => new AtemStatus(AtemState.Failed, f)),
        ];
        var fixedParts = Cameras(row).Append(row.SettingsButton).ToList();
        for (double width = 240; width <= 520; width += 4)
        {
            Rect[]? first = null;
            foreach (var status in statuses)
            {
                row.Show(status);
                Lay(row, width);
                row.UpdateLayout();
                // (to a thousandth of a DIP: the star column's sum leaves noise of 1e-14 as the status changes)
                var bounds = fixedParts.Select(part => Bounds(part, row)).Select(b => new Rect(Math.Round(b.X, 3), Math.Round(b.Y, 3), Math.Round(b.Width, 3), Math.Round(b.Height, 3))).ToArray();
                first ??= bounds;
                Assert.True(first.SequenceEqual(bounds), $"{language} {width} DIP, {status}: " +
                    string.Join(", ", fixedParts.Select((part, i) => $"{part.Content} {first[i].Left:0.#}-{first[i].Right:0.#} now {bounds[i].Left:0.#}-{bounds[i].Right:0.#}")));
                if (row.ReconnectButton.IsVisible)
                {
                    // (what is seen of it: its slot clips it)
                    var reconnect = Rect.Intersect(Bounds(row.ReconnectButton, row), Bounds((FrameworkElement)row.ReconnectButton.Parent, row));
                    foreach (var camera in bounds.Take(4))
                        Assert.False(reconnect.IntersectsWith(camera) && Rect.Intersect(reconnect, camera) is { Width: > 0.5 },
                            $"{language} {width} DIP, {status}: reconnect {reconnect.Left:0.#}-{reconnect.Right:0.#} over a camera {camera.Left:0.#}-{camera.Right:0.#}");
                }
            }
        }
        return Task.CompletedTask;
    }, Usb, language);

    // ---- the UI thread ----

    [Fact]
    public Task EventsFromAPoolThreadAreShownOnTheUiThread() => WithSwitch(async run =>
    {
        var ui = Thread.CurrentThread;
        var shownOn = new List<Thread>();
        run.Row.Camera(3).IsEnabledChanged += (_, _) => shownOn.Add(Thread.CurrentThread);
        await run.Connection.Report(new(AtemState.Connected, AtemFailure.None, 3)); // (returns once the handler has returned)
        await Until(() => Pressed(run.Row.Camera(3)), "camera 3 shown pressed");
        Assert.All(shownOn, thread => Assert.Same(ui, thread));
        Assert.NotEmpty(shownOn);
    }, Usb);

    [Fact]
    public Task AfterDisposalAnEventDoesNothing() => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        run.Atem.Dispose();
        Assert.Equal(1, run.Connection.Disposals);
        await run.Connection.Report(new(AtemState.Connected, AtemFailure.None, 2));
        await Idle();
        Assert.Equal([true, false, false, false], Cameras(run.Row).Select(Pressed));
        Click(run.Row.Camera(4));
        Click(run.Row.ReconnectButton);
        await Idle();
        Assert.Empty(run.Connection.Cuts);
        Assert.Equal(0, run.Connection.Reconnects);
        run.Atem.Dispose();
        Assert.Equal(1, run.Connection.Disposals);
    }, Usb);

    [Fact]
    public Task AnEventQueuedBeforeDisposalIsNotShownAfterIt() => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        var reported = run.Connection.Report(new(AtemState.Connected, AtemFailure.None, 2));
        Assert.True(SpinWait.SpinUntil(() => reported.IsCompleted, TimeSpan.FromSeconds(30))); // queued on the UI thread, which has not run it
        run.Atem.Dispose();
        await Idle();
        Assert.Equal([true, false, false, false], Cameras(run.Row).Select(Pressed));
    }, Usb);

    // ---- the settings window ----

    private static AtemSettingsWindow OpenSettings(Run run)
    {
        run.Atem.OpenSettings();
        return Assert.IsType<AtemSettingsWindow>(run.Atem.SettingsWindow);
    }

    [Fact]
    public Task TheSettingsWindowShowsTheSettingsAndTheStatusLive() => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Failed, AtemFailure.NoResponse));
        var window = OpenSettings(run);
        Assert.True(window.IsVisible);
        Assert.True(window.NetworkChoice.IsChecked);
        Assert.Equal("192.168.10.240", window.AddressBox.Text);
        Assert.Equal(AtemCameraRow.Describe(new(AtemState.Failed, AtemFailure.NoResponse)), window.StatusText.Text);
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        Assert.Equal("ATEM에 연결됨", window.StatusText.Text);
        run.Atem.OpenSettings(); // (a second click: the same window)
        Assert.Same(window, run.Atem.SettingsWindow);
        Click(window.CancelButton);
        await Idle();
        Assert.Null(run.Atem.SettingsWindow);
        Assert.False(window.IsVisible);
    }, """{"mode":"network","address":"192.168.10.240"}""");

    [Fact]
    public Task TheSettingsButtonOpensTheWindow() => WithSwitch(async run =>
    {
        Click(run.Row.SettingsButton);
        await Idle();
        var window = Assert.IsType<AtemSettingsWindow>(run.Atem.SettingsWindow);
        Assert.True(window.IsVisible);
        Assert.True(window.NotUsedChoice.IsChecked);
        Assert.False(window.AddressBox.IsEnabled); // (only for Ethernet)
        Assert.Equal("192.168.5.245", window.AddressBox.Text); // (no address saved: the default is offered)
        Assert.False(System.Windows.Input.InputMethod.GetIsInputMethodEnabled(window.AddressBox)); // (digits and dots: no IME)
        Assert.Equal("ATEM을 쓰지 않음", window.StatusText.Text); // (not "turn it on with ⚙": this is the window ⚙ opened)
        window.NetworkChoice.IsChecked = true;
        Assert.True(window.AddressBox.IsEnabled);
        Assert.Equal(Visibility.Collapsed, window.ErrorText.Visibility);
    });

    [Fact]
    public Task OkSavesAndStartsANewConnectionFromTheNewSettings() => WithSwitch(async run =>
    {
        var old = run.Connection;
        var window = OpenSettings(run);
        window.NetworkChoice.IsChecked = true;
        window.AddressBox.Text = " 10.0.0.5 ";
        // an event of the old connection on its way to the UI thread when OK replaces it: never shown
        var late = old.Report(new(AtemState.Connected, AtemFailure.None, 2));
        Assert.True(SpinWait.SpinUntil(() => late.IsCompleted, TimeSpan.FromSeconds(30)));
        window.OkButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); // (at once: an automation click is queued after it)
        await Idle();
        Assert.All(Cameras(run.Row), camera => Assert.False(camera.IsEnabled));
        Assert.Equal(new AtemSettings(AtemMode.Network, "10.0.0.5"), AtemSettings.Read(_folder));
        Assert.Equal(1, old.Disposals);
        Assert.Equal(2, run.Made.Count);
        Assert.Equal(new AtemSettings(AtemMode.Network, "10.0.0.5"), run.Connection.Settings);
        Assert.Equal(1, run.Connection.Starts);
        Assert.True(run.Connection.SubscribedAtStart);
        Assert.Same(run.Connection, run.Atem.Connection);
        Assert.Null(run.Atem.SettingsWindow);
        Assert.False(window.IsVisible);
        // the old one's late event is not shown; the new one's is
        await Report(old, new(AtemState.Connected, AtemFailure.None, 2));
        Assert.All(Cameras(run.Row), camera => Assert.False(camera.IsEnabled));
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 3));
        Assert.Equal([false, false, true, false], Cameras(run.Row).Select(Pressed));
        // disposal ends the new one
        run.Atem.Dispose();
        Assert.Equal(1, run.Connection.Disposals);
        Assert.Equal(1, old.Disposals);
    }, Usb);

    [Fact]
    public Task SavingNotUsedEndsTheConnection() => WithSwitch(async run =>
    {
        var old = run.Connection;
        await Report(old, new(AtemState.Connected, AtemFailure.None, 1));
        var window = OpenSettings(run);
        window.NotUsedChoice.IsChecked = true;
        Click(window.OkButton);
        await Idle();
        Assert.Equal(1, old.Disposals);
        Assert.Single(run.Made);
        Assert.Null(run.Atem.Connection);
        Assert.Equal(AtemMode.NotUsed, AtemSettings.Read(_folder).Mode);
        Assert.Equal("ATEM을 쓰지 않음 · ⚙에서 켜기", Tip(run.Row.StatusDot));
        Assert.All(Cameras(run.Row), camera => Assert.False(camera.IsEnabled || Pressed(camera)));
    }, Usb);

    [Fact]
    public Task CancelChangesNothing() => WithSwitch(async run =>
    {
        var window = OpenSettings(run);
        window.NetworkChoice.IsChecked = true;
        window.AddressBox.Text = "10.0.0.5";
        Click(window.CancelButton);
        await Idle();
        Assert.Equal(Usb, File.ReadAllText(FilePath));
        Assert.Single(run.Made);
        Assert.Equal(0, run.Connection.Disposals);
        Assert.Null(run.Atem.SettingsWindow);
    }, Usb);

    [Theory]
    [InlineData("")]
    [InlineData("192.168.1")]
    [InlineData("192.168.010.240")]
    [InlineData("0x7f.0.0.1")]
    [InlineData("atem.local")]
    [InlineData("192.168.10.256")]
    public Task AnInvalidAddressIsToldBeforeSaving(string address) => WithSwitch(async run =>
    {
        var window = OpenSettings(run);
        window.NetworkChoice.IsChecked = true;
        window.AddressBox.Text = address;
        Click(window.OkButton);
        await Idle();
        Assert.Equal(Visibility.Visible, window.ErrorText.Visibility);
        Assert.Contains(AtemSettingsWindow.DefaultAddress, window.ErrorText.Text);
        Assert.True(window.IsVisible);
        Assert.Same(window, run.Atem.SettingsWindow);
        Assert.Equal(Usb, File.ReadAllText(FilePath));
        Assert.Single(run.Made);
        Assert.Equal(0, run.Connection.Disposals);
        // corrected, it saves
        window.AddressBox.Text = "192.168.10.240";
        Click(window.OkButton);
        await Idle();
        Assert.Equal(new AtemSettings(AtemMode.Network, "192.168.10.240"), AtemSettings.Read(_folder));
        Assert.Null(run.Atem.SettingsWindow);
    }, Usb);

    [Fact]
    public Task AFailedSaveIsToldAndKeepsTheWindowAndTheConnection() => WithSwitch(async run =>
    {
        var window = OpenSettings(run);
        window.UsbChoice.IsChecked = true;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None)) // another program holds the file
        {
            Click(window.OkButton);
            await Idle();
        }
        Assert.Equal(Visibility.Visible, window.ErrorText.Visibility);
        Assert.Contains("저장하지 못했습니다", window.ErrorText.Text);
        Assert.True(window.IsVisible);
        Assert.Single(run.Made);
        Assert.Equal(0, run.Connection.Disposals);
        Assert.Contains(run.Log, line => line.Contains(AtemSettings.FileName));
        Assert.Equal("""{"mode":"network","address":"10.0.0.5"}""", File.ReadAllText(FilePath));
    }, """{"mode":"network","address":"10.0.0.5"}""");

    // A settings window that could not be shown is let go: the next click on the settings button opens one.
    [Fact]
    public Task TheSettingsButtonWorksAgainAfterAWindowFailedToShow() => WithSwitch(async run =>
    {
        int shows = 0;
        run.Atem.ShowSettings = window =>
        {
            if (shows++ == 0) throw new InvalidOperationException("not shown");
            window.ShowActivated = false;
            window.Show();
        };
        Click(run.Row.SettingsButton);
        await Idle();
        Assert.Contains(run.Failures, line => line.Contains("not shown"));
        Assert.Null(run.Atem.SettingsWindow);
        Click(run.Row.SettingsButton);
        await Idle();
        Assert.True(run.Atem.SettingsWindow is { IsVisible: true });
    });

    // OK made the old connection go, and the new one could not be made: the row says so instead of the old state.
    [Fact]
    public Task ANewConnectionThatCannotBeMadeIsShownAsAFailure() => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        var window = OpenSettings(run);
        window.NetworkChoice.IsChecked = true;
        window.AddressBox.Text = "10.0.0.5";
        Click(window.OkButton);
        await Idle();
        Assert.Equal(1, run.Connection.Disposals);
        Assert.Null(run.Atem.Connection);
        Assert.All(Cameras(run.Row), camera => Assert.False(camera.IsEnabled || Pressed(camera)));
        Assert.EndsWith(AtemCameraRow.Describe(new(AtemState.Failed, AtemFailure.Unexpected)), Tip(run.Row.StatusDot));
        Assert.Contains(run.Failures, line => line.Contains("no connection made"));
        // "reconnect" with no connection tries to make one again
        int tried = run.Failures.Count(line => line.Contains("no connection made"));
        Click(run.Row.ReconnectButton);
        await Idle();
        Assert.Equal(tried + 1, run.Failures.Count(line => line.Contains("no connection made")));
    }, Usb, createFails: true);

    // The error logs get failures only; the state's ordinary changes and a saved setting are notes.
    [Fact]
    public Task OnlyFailuresAreLoggedAsFailures() => WithSwitch(async run =>
    {
        await Report(run.Connection, new(AtemState.Connecting));
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        var window = OpenSettings(run);
        Click(window.OkButton);
        await Idle();
        Assert.Contains(run.Log, line => line.Contains("Connected"));
        Assert.Contains(run.Log, line => line.Contains("settings saved"));
        Assert.Empty(run.Failures);
        await Report(run.Connection, new(AtemState.Failed, AtemFailure.NoResponse, 0, "no answer"));
        Assert.Contains(run.Failures, line => line.Contains("NoResponse") && line.Contains("no answer"));
        await Report(run.Connection, new(AtemState.Connected, AtemFailure.None, 1));
        run.Connection.CutTaken = false;
        Click(run.Row.Camera(2));
        await Until(() => run.Failures.Any(line => line.Contains("camera 2")), "the lost cut logged as a failure");
    }, Usb);

    [Fact]
    public Task DisposalClosesTheSettingsWindow() => WithSwitch(async run =>
    {
        var window = OpenSettings(run);
        run.Atem.Dispose();
        await Idle();
        Assert.False(window.IsVisible);
        Assert.Null(run.Atem.SettingsWindow);
        Assert.Equal(1, run.Connection.Disposals);
        run.Atem.OpenSettings(); // (nothing after disposal)
        Assert.Null(run.Atem.SettingsWindow);
    }, Usb);

    [Fact]
    public Task TheHostPreparesTheRowAndTheSettingsWindow() => StaHelper.RunOnStaAsync(() =>
    {
        var prepared = new List<FrameworkElement>();
        using var atem = new AtemCameraSwitch(_folder, (_, _) => { }, prepared.Add, _ => null) { ShowSettings = window => { window.ShowActivated = false; window.Show(); } };
        Assert.Equal([atem.Row], prepared);
        atem.OpenSettings();
        Assert.Equal(2, prepared.Count);
        Assert.Same(atem.SettingsWindow, prepared[1]);
        return Task.CompletedTask;
    });
}
