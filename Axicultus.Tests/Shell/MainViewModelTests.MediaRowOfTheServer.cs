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
// list's own flags say widescreen. Axicultuss.Tests holds the same file against the WinForms app.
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
            sut.Queue[1] with { FormatData = new ItemMediaOptions(Volume: 60, Flags: 2 | 4).ApplyTo("") },
            sut.Queue[2] with { FormatData = new ItemMediaOptions(Flags: 1 | 4).ApplyTo("") }]);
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
        var playback = new MediaPlaybackService();
        using var sut = CreateSut(seedSampleQueue: false, settings: settings, playback: playback,
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        await sut.LoadWorshipListAsync("송구영신");

        sut.Queue.Skip(1).Select(i => (i.Kind, i.ContentPath)).Should().Equal(
            (LiveItemKinds.Media, clip), (LiveItemKinds.Media, clip), (LiveItemKinds.Media, sound));

        MediaPlaybackSnapshot Played(int row)
        {
            sut.OutputItem = sut.Queue[row];
            sut.PlayOutputMediaCommand.Execute(null);
            return playback.Current;
        }
        var plain = Played(1);
        (plain.Source, plain.IsMuted, plain.IsRepeatEnabled, plain.IsWidescreen).Should().Be((clip, false, false, true), "the list's own flags say widescreen");
        // (the clip again only after the sound: the button plays a file that is already loaded on, with the options it has)
        var third = Played(3);
        (third.Source, third.IsMuted, third.IsRepeatEnabled, third.IsWidescreen).Should().Be((sound, true, false, true));
        var second = Played(2);
        (second.Source, second.Volume, second.IsMuted, second.IsRepeatEnabled, second.IsWidescreen).Should().Be((clip, 60, false, true, true));

        await sut.SaveWorshipListAsync("송구영신");
        ServiceListDocument.ReadJson(await File.ReadAllTextAsync(path)).Items.Should().Equal(ServiceListDocument.ReadJson(list).Items);
    }
}
