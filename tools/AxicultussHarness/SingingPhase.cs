// The singing phase (a056): the caption tab's "auto next" with the PC's own recording device and loudspeakers. A
// recording of a song (HARNESS_SINGING_AUDIO) is played through Windows' default output while its lyrics
// (HARNESS_SINGING_LYRICS: a text file, a blank line between pages) are in the output column, and the pages must turn by
// what the microphone hears. The lyrics go in as the text item of a worship list made in the copy for this run. Each
// progress and turn is logged with the place in the recording, the microphone's level and what was heard. No show.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Wpf.Captions;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Harness;

internal static partial class Program
{
    private static async Task SingingPhase(FrmMain form)
    {
        Stage("singing");
        void Sing(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("SINGING", (pass ? "PASS " : "FAIL ") + what);
        }
        string audio = Environment.GetEnvironmentVariable("HARNESS_SINGING_AUDIO") ?? "", lyrics = Environment.GetEnvironmentVariable("HARNESS_SINGING_LYRICS") ?? "";
        if (!File.Exists(audio) || !File.Exists(lyrics))
        {
            Sing(false, $"HARNESS_SINGING_AUDIO ('{audio}') and HARNESS_SINGING_LYRICS ('{lyrics}') name files");
            return;
        }
        if (!await Until(() => form.CaptionTab != null, 15_000)) { Sing(false, "the caption tab was made within 15 s"); return; }

        // The lyrics as the text item of a list of their own, both in the copy (CheckIsolation: the root is in iso\work).
        const string name = "99.singing";
        string text = Path.Combine(Gf.Paths.Root, "singing.txt");
        File.WriteAllText(text, File.ReadAllText(lyrics), new UTF8Encoding(true));
        new ServiceListDocument(ServiceListDocument.CurrentVersion, Gf.Registration.SystemId, Gf.GetListFormat(""), "", [new ServiceListEntry("T1", text, "", "")])
            .Save(Gf.Paths.WorshipDir + name + ".json");
        var list = Field<ListView>(form, "WorshipListItems")!;
        Call(form, "PopulateWorshipList");
        Field<ComboBox>(form, "SessionList")!.SelectedItem = name;
        await Until(() => Gf.OpenLists.WorshipList == name && list.Items.Count == 1, 15_000);
        await Settle(2000); // (another list: another caption tab)
        if (Gf.OpenLists.WorshipList != name || list.Items.Count != 1) { Sing(false, $"the list '{name}' of one row is open (now '{Gf.OpenLists.WorshipList}', {list.Items.Count} row(s))"); return; }
        list.Items[0].Selected = true;
        Call(form, "WorshipListIndexChanged");
        form.CopyPreviewToOutput();
        await Settle(1500);
        form.ShowCaptionTab(true);
        await Settle(1500);
        var console = form.CaptionTab!;
        var host = form.CaptionHost!;
        int pages = host.OutputPages.Count;
        Sing(pages > 1 && Gf.OutputItem.CurSlide == 1 && console.IsVisible && console.ScreenMode.IsChecked == true,
            $"the lyrics are in the output column ({pages} pages, on page {Gf.OutputItem.CurSlide}), the caption tab shown, following the screen: '{Trim(host.OutputText)}'");
        if (pages < 2) return;

        using var devices = new MMDeviceEnumerator();
        MMDevice? found = null;
        try { found = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console); }
        catch (Exception error) { Sing(false, "Windows has a default recording device: " + error.Message); }
        if (found == null) return;
        using var microphone = found;
        using var speakers = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        Log("SINGING", $"NOTE microphone '{microphone.FriendlyName}' level {microphone.AudioEndpointVolume.MasterVolumeLevelScalar:P0} mute {microphone.AudioEndpointVolume.Mute}; " +
            $"speakers '{speakers.FriendlyName}' level {speakers.AudioEndpointVolume.MasterVolumeLevelScalar:P0} mute {speakers.AudioEndpointVolume.Mute}");

        // what the tracker heard for the caption on air (read under the listener's own gate: the worker thread writes it)
        string Heard()
        {
            if (Field<ISingingListener>(console, "_singing") is not SingingListener listener) return "";
            using (Field<Lock>(listener, "_gate")!.EnterScope()) return Field<SingingTracker>(listener, "_tracker")!.Heard.Trim();
        }

        console.AutoNext.IsChecked = true;
        string on = CaptionText.Get("CaptionConsole", "SingingOn");
        await Until(() => console.Status.Text == on || console.AutoNext.IsChecked != true, 120_000);
        Sing(console.AutoNext.IsChecked == true && console.Status.Text == on, $"\"auto next\" turned on listens to the recording device: '{console.Status.Text}'");
        if (console.AutoNext.IsChecked != true) return;

        var turns = new List<string>();
        try
        {
            using var reader = new MediaFoundationReader(audio);
            using var output = new WasapiOut();
            output.PlaybackStopped += (_, e) => { if (e.Exception != null) Log("SINGING", "NOTE the playing stopped by an error: " + e.Exception.Message); };
            output.Init(reader);
            output.Play();
            int page = Gf.OutputItem.CurSlide;
            string shown = "";
            float peak = 0, loudest = 0;
            while (output.PlaybackState == PlaybackState.Playing)
            {
                if (console.AutoNext.IsChecked != true) // (the listening ended by itself: no reason to play on)
                {
                    Sing(false, $"the listening went on to the end of the recording (ended at {reader.CurrentTime.TotalSeconds:0.0} s: '{console.Status.Text}')");
                    break;
                }
                peak = Math.Max(peak, microphone.AudioMeterInformation.MasterPeakValue); // (reads while a capture is open: the app's)
                string place = $"{reader.CurrentTime.TotalSeconds,6:0.0} s";
                if (Gf.OutputItem.CurSlide != page)
                {
                    page = Gf.OutputItem.CurSlide;
                    turns.Add(place.Trim());
                    Log("SINGING", $"TURN {place} to page {page}/{pages}: '{Trim(host.OutputText)}'");
                }
                string now = console.ListeningText.Text; // (a077: the "listening" band's progress)
                if (now != shown)
                {
                    Log("SINGING", $"     {place} page {page}/{pages} '{shown = now}' microphone peak {peak:0.000} heard '{Heard()}'");
                    loudest = Math.Max(loudest, peak);
                    peak = 0;
                }
                await Settle(100);
            }
            Log("SINGING", $"NOTE the playing ended at {reader.CurrentTime.TotalSeconds:0.0} s; the microphone's loudest peak {Math.Max(loudest, peak):0.000} (1 is full scale)");
            output.Stop();
        }
        finally { console.AutoNext.IsChecked = false; }
        Sing(Gf.OutputItem.CurSlide == pages, $"the singing heard through the microphone turned the pages to the last: on page {Gf.OutputItem.CurSlide}/{pages}, " +
            $"turns at {string.Join(", ", turns)}");
        Sing(Field<ISingingListener>(console, "_singing") == null && console.AutoNext.Content?.ToString() == CaptionText.Get("CaptionConsole", "AutoNextShort"),
            $"\"auto next\" turned off stops the listening: '{console.AutoNext.Content}'");
    }
}
