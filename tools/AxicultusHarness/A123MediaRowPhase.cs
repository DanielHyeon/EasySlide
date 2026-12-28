using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Controls;
using Axicultus.Wpf;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;

namespace Harness;

// a123: two rows of the same sound file with their own options, played with the output's play button: the real player's
// element has each row's volume, balance and mute; then a row whose file is gone, with a default media set: nothing plays
// and the status names the file. A Windows sound at 3 % and less, no output window. Results are [A123] PASS/FAIL lines.
internal static partial class Program
{
    private static void A123(bool pass, string what) => Log("A123", (pass ? "PASS " : "FAIL ") + what);

    private static async Task A123Phase()
    {
        Ctx("a123 media rows");
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static object? Get(object? of, string field) => of?.GetType().GetField(field, Hidden)?.GetValue(of);
        var settings = (ISettingsService)Get(_vm, "_settings")!;
        object backend = Get(Get(_vm.Media, "_playback"), "_backend")!;
        MediaElement? Element() => Get(backend.GetType().GetProperty("Active", Hidden)!.GetValue(backend), "_element") as MediaElement;
        string Player() => Element() is { } e ? $"{Path.GetFileName(e.Source?.LocalPath)} volume {e.Volume:0.##} balance {e.Balance:0.##} muted {e.IsMuted}, {_vm.Media.State}, repeat {_vm.Media.IsRepeatEnabled}, at {e.Position.TotalSeconds:0.0} s" : $"no element, {_vm.Media.State}";
        string sounds = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
        LiveQueueItem Row(string file, string format) => new($"media:{file}", Path.GetFileName(file), LiveItemKinds.Media)
            { ContentPath = file, FormatData = format, UseIndividualFormatting = true };
        string clip = Path.Combine(sounds, "Alarm01.wav"), gone = Path.Combine(sounds, "a123-gone.wav");

        var queue = System.Linq.Enumerable.ToList(_vm.Queue);
        string before = settings.Get(AxicultusSettingKeys.DefaultMediaFormat);
        try
        {
            settings.Set(AxicultusSettingKeys.DefaultMediaFormat, $"50=2>51={Path.Combine(sounds, "ring01.wav")}>52=2>");
            _vm.LoadQueue([Row(clip, "52=3>53=20>54=4>"), Row(clip, "52=1>53=-20>54=2>"), Row(gone, "")]);
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(500);
            _vm.OutputItem = _vm.Queue[0];
            await Exec("PlayOutputMediaCommand", null, 1500);
            A123(Element() is { IsMuted: false } a && Math.Abs(a.Volume - 0.03) < 0.001 && Math.Abs(a.Balance - 0.2) < 0.001 && a.Position > TimeSpan.Zero
                && !_vm.Media.IsRepeatEnabled, "the first row plays with its options: " + Player());
            await Exec("PlayOutputMediaCommand", null, 500); // (pause)

            _vm.OutputItem = _vm.Queue[1];
            await Exec("PlayOutputMediaCommand", null, 1500);
            A123(Element() is { IsMuted: false } b && Math.Abs(b.Volume - 0.01) < 0.001 && Math.Abs(b.Balance + 0.2) < 0.001
                && _vm.Media is { State: MediaPlaybackState.Playing, IsRepeatEnabled: true }, "the next row, the same file, plays with its own: " + Player());
            _vm.Media.StopCommand.Execute(null);
            await Settle(500);

            _vm.OutputItem = _vm.Queue[2];
            await Exec("PlayOutputMediaCommand", null, 1000);
            A123(_vm.Media.State != MediaPlaybackState.Playing && _vm.StatusText == UiText.Format("MainViewModel", "OutputMediaNotFound", gone),
                $"a row whose file is gone, a default media set: '{_vm.StatusText}', {Player()}");
        }
        finally
        {
            _vm.Media.Unload();
            settings.Set(AxicultusSettingKeys.DefaultMediaFormat, before);
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
            await Settle(300);
        }
    }
}
