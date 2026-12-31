using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Tests.Accessibility;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a122: Axicultus.Mcp.Tests\MediaRows.json is the list the service preparation server saves (MediaRowTests there holds it
// against the server): a text row, a clip without options, the clip with volume 60 and repeat, a sound that is muted; the
// list has a volume, a balance, widescreen and a media monitor of its own. MediaRowCases.json: options over lists of other
// settings, and what plays. Axicultuss.Tests holds the same files against the WinForms app.
public partial class MainViewModelTests
{
    private static (string List, string Clip, string Sound) ServerList(TempSettingsFolder folder)
    {
        string File_(string relative)
        {
            string path = Path.Combine(folder.Root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
            return path;
        }
        File_(@"송구영신\■찬송.txt");
        string escaped = JsonSerializer.Serialize(folder.Root, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Trim('"');
        string list = File.ReadAllText(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus.Mcp.Tests", "MediaRows.json")).Replace("{folder}", escaped);
        return (list, File_(@"영상\새해 영상.mp4"), File_(@"영상\종소리.mp3"));
    }

    [Fact]
    public async Task ServerMediaRow_IsTheRowThisAppWritesForTheSameFileAndOptions()
    {
        using var folder = TempSettingsFolder.Create();
        var (settings, lists) = SharedListFolder(folder);
        var (list, clip, sound) = ServerList(folder);
        using var sut = CreateSut(seedSampleQueue: false, settings: settings, worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        sut.AddExternalFilesRelativeTo([clip, clip, sound], targetItem: null).Should().Be(3);
        // The options in the app's own spelling of a row's format (it writes them so for the default media and a song).
        sut.LoadQueue([sut.Queue[0],
            sut.Queue[1] with { FormatData = new ItemMediaOptions(Volume: 60, Balance: 20, Flags: 2 | 4, Monitor: @"\\.\DISPLAY3").ApplyTo("") },
            sut.Queue[2] with { FormatData = new ItemMediaOptions(Volume: 70, Balance: 20, Flags: 1 | 4, Monitor: @"\\.\DISPLAY3").ApplyTo("") }]);
        await sut.SaveWorshipListAsync("주일");

        ServiceListDocument.ReadJson(File.ReadAllText(Path.Combine(lists, "주일.json"))).Items
            .Should().Equal(ServiceListDocument.ReadJson(list).Items.Skip(1));
    }

    [Fact]
    public async Task ServerMediaRow_IsReadAndPlayedWithItsOptionsAndSavedAsItWas()
    {
        using var folder = TempSettingsFolder.Create();
        var (settings, lists) = SharedListFolder(folder);
        var (list, clip, sound) = ServerList(folder);
        Directory.CreateDirectory(lists);
        string path = Path.Combine(lists, "송구영신.json");
        await File.WriteAllTextAsync(path, list);
        var playback = new MediaPlaybackService(new NoOpMediaPlaybackBackend(), settings); // (what a row leaves open comes from the settings)
        using var sut = CreateSut(seedSampleQueue: false, settings: settings, playback: playback,
            display: new FixedDisplayService(OperatorDisplay, UsualDisplay, MediaDisplay), // (a123: the state names the monitor the window is on, so the list's is connected)
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        await sut.LoadWorshipListAsync("송구영신");

        sut.Queue.Skip(1).Select(i => (i.Kind, i.ContentPath)).Should().Equal(
            (LiveItemKinds.Media, clip), (LiveItemKinds.Media, clip), (LiveItemKinds.Media, sound));

        const string monitor = @"\\.\DISPLAY3";
        MediaPlaybackSnapshot Played(int row)
        {
            playback.Stop(); // (a141: the button is the playing clip's)
            sut.OutputItem = sut.Queue[row];
            sut.PlayOutputMediaCommand.Execute(null);
            return playback.Current;
        }
        var plain = Played(1);
        (plain.Source, plain.Volume, plain.Balance, plain.IsMuted, plain.IsRepeatEnabled, plain.IsWidescreen, plain.OutputDisplayId)
            .Should().Be((clip, 70, 20, false, false, true, monitor), "a row without options plays with the list's own settings");
        // (the clip again only after the sound: the button plays a file that is already loaded on, with the options it has)
        var third = Played(3);
        (third.Source, third.Volume, third.Balance, third.IsMuted, third.IsRepeatEnabled, third.IsWidescreen, third.OutputDisplayId)
            .Should().Be((sound, 70, 20, true, false, true, monitor));
        var second = Played(2);
        (second.Source, second.Volume, second.Balance, second.IsMuted, second.IsRepeatEnabled, second.IsWidescreen, second.OutputDisplayId)
            .Should().Be((clip, 60, 20, false, true, true, monitor));

        await sut.SaveWorshipListAsync("송구영신");
        ServiceListDocument.ReadJson(await File.ReadAllTextAsync(path)).Items.Should().Equal(ServiceListDocument.ReadJson(list).Items);
    }

    [Fact]
    public async Task ServerMediaRow_WithOptionsPlaysWithTheListsOtherSettings()
    {
        using var cases = JsonDocument.Parse(File.ReadAllText(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus.Mcp.Tests", "MediaRowCases.json")));
        foreach (var c in cases.RootElement.EnumerateArray())
        {
            if (c.TryGetProperty("app", out var app) && app.GetString() != "Axicultus") continue;
            using var folder = TempSettingsFolder.Create();
            var (settings, lists) = SharedListFolder(folder);
            Directory.CreateDirectory(lists);
            string clip = Path.Combine(folder.Root, "clip.mp4");
            await File.WriteAllTextAsync(clip, "x");
            new ServiceListDocument(2, "x", c.GetProperty("header").GetString(), "", [new ServiceListEntry("M1", clip, "", c.GetProperty("format").GetString()!)])
                .SaveNew(Path.Combine(lists, "list.json"));
            var playback = new MediaPlaybackService(new NoOpMediaPlaybackBackend(), settings);
            using var sut = CreateSut(seedSampleQueue: false, settings: settings, playback: playback,
                display: new FixedDisplayService(OperatorDisplay, UsualDisplay, MediaDisplay), // (a123, as above)
                worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
            await sut.LoadWorshipListAsync("list");
            sut.OutputItem = sut.Queue[0];
            sut.PlayOutputMediaCommand.Execute(null);
            var played = playback.Current;
            (played.Source, played.Volume, played.Balance, played.IsMuted, played.IsRepeatEnabled, played.IsWidescreen, played.OutputDisplayId ?? "").Should().Be(
                (clip, c.GetProperty("volume").GetInt32(), c.GetProperty("balance").GetInt32(), c.GetProperty("mute").GetBoolean(),
                    c.GetProperty("repeat").GetBoolean(), c.GetProperty("widescreen").GetBoolean(), c.GetProperty("monitor").GetString()!), c.GetProperty("case").GetString());
        }
    }
}
