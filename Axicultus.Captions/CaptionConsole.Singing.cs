using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Axicultus.Wpf.Captions;

// Following the singing (a056): with "follow the singing" on, the tab listens to the recording device and, when 80% of the
// caption's lyrics were sung, turns to the next caption as the operator would; a band over the steps says so with the part
// sung, and the recording chip says whether it listens (a077). Off when the tab is made (never kept): a service starts with
// the operator turning the captions.
public partial class CaptionConsole
{
    /// <summary>The part of a caption's lyrics sung at which the next caption comes.</summary>
    internal const double SungToTurn = 0.8;

    /// <summary>
    /// Starts the listening: the models fetched if need be (the part fetched is told), the recognizer loaded, the
    /// recording device opened. A test puts a stand-in here.
    /// </summary>
    internal Func<IProgress<double>, CancellationToken, Task<ISingingListener>> StartSinging { get; set; } = async (fetched, cancellation) =>
    {
        await SingingModels.EnsureAsync(fetched, cancellation);
        return await Task.Run(() => new SingingListener(SingingModels.Folder), cancellation);
    };

    private ISingingListener? _singing;
    private CancellationTokenSource? _singingStart; // the start under way (the models fetched, the recognizer loaded)
    private (object? Step, string Lyrics, string Next) _sung; // what the listener follows now
    private int _sungCaption; // how many captions the listener was told (its progress says which one it is of)
    private bool _turned; // this caption was turned from already

    private async void AutoNextChanged(object sender, RoutedEventArgs e)
    {
        StopSinging();
        if (AutoNext.IsChecked != true || _closed) return;
        _recordProblem = null;
        ShowRecordChip();
        var start = _singingStart = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        try
        {
            Status.Text = CaptionText.Get("CaptionConsole", "SingingStarting");
            var fetched = new Progress<double>(part =>
            {
                if (ReferenceEquals(start, _singingStart)) Status.Text = CaptionText.Format("CaptionConsole", "SingingFetching", (int)(part * 100));
            });
            var listener = await StartSinging(fetched, start.Token);
            if (!ReferenceEquals(start, _singingStart)) { listener.Dispose(); return; } // (turned off meanwhile)
            _singing = listener;
            listener.Progress += (sung, caption) => Dispatcher.BeginInvoke(() => Sung(listener, sung, caption));
            listener.Failed += error => Dispatcher.BeginInvoke(() => { if (ReferenceEquals(listener, _singing)) SingingFailed(error); });
            Status.Text = CaptionText.Get("CaptionConsole", "SingingOn");
            ShowSung(0);
            ShowRecordChip();
            TellSinging();
        }
        catch (OperationCanceledException) { }
        // (no recording device, no internet for the models, a model file that cannot be read: told, never left to end the app)
        catch (Exception error) { if (ReferenceEquals(start, _singingStart)) SingingFailed(error); }
    }

    private void SingingFailed(Exception error)
    {
        _host.WriteError("follow the singing", error);
        // (Windows' sound devices answer with COM errors: none to record from, or the one there cannot be opened)
        _recordProblem = error is System.Runtime.InteropServices.COMException ? CaptionText.Get("CaptionConsole", "NoRecordingDevice") : error.Message;
        AutoNext.IsChecked = false; // (stops what was started)
        if (_closed) return;
        Status.Text = ""; // (the why is the recording chip's)
        ShowRecordChip();
    }

    private void StopSinging()
    {
        _singingStart?.Cancel();
        _singingStart?.Dispose();
        _singingStart = null;
        _singing?.Dispose();
        _singing = null;
        (_sung, _sungCaption) = (default, 0); // (the next listener counts its captions from the first)
        ListeningBand.Visibility = Visibility.Collapsed;
        if (!_closed) ShowRecordChip();
    }

    // The caption on air now and the one after it, told to the listener when either is another (or the step is: two
    // steps may say the same).
    private void TellSinging()
    {
        if (_singing is not { } singing) return;
        var now = SungStep();
        if (Equals(now, _sung)) return;
        _sung = now;
        _turned = false;
        _sungCaption++;
        singing.Listen(now.Lyrics, now.Next);
        ShowSung(0);
    }

    private (object? Step, string Lyrics, string Next) SungStep()
    {
        if (ScreenMode.IsChecked != true) return default; // (a typed caption is not sung through)
        if (_captions.Following && _captions.Deck is { } deck)
        {
            int slide = _captions.CurrentSlide;
            // A score row has its own line of the lyrics, when they were read; a row of several without one is not followed.
            string lyrics = !_rowShown ? _captions.ReadyText
                : RowLyrics(deck, slide, _scoreRow, _scoreRows) ?? (_scoreRows == 1 ? _captions.TextFor(slide, _captions.BoxKey) : "");
            string next = _rowShown && _scoreRow + 1 < _scoreRows ? RowLyrics(deck, slide, _scoreRow + 1, _scoreRows) ?? ""
                : _captions.TextFor(slide + 1, _captions.BoxKey);
            return ((deck.Path, slide, _rowShown ? _scoreRow : -1), lyrics, next);
        }
        if (!_captions.Mirroring) return default;
        var pages = _host.OutputPages;
        int at = pages.TakeWhile(page => !page.IsCurrent).Count();
        return ((_host.OutputItem?.Id, at), _captions.ReadyText, at + 1 < pages.Count ? pages[at + 1].Text : "");
    }

    private void ShowSung(double sung)
    {
        ListeningText.Text = CaptionText.Format("CaptionConsole", "Listening", (int)(sung * 100));
        ListeningBand.Visibility = Visibility.Visible;
    }

    // caption: which of the captions told to the listener the progress is of (one of a caption left is not this one's).
    private void Sung(ISingingListener from, double sung, int caption)
    {
        if (_closed || !ReferenceEquals(from, _singing) || caption != _sungCaption) return;
        ShowSung(sung);
        if (sung < SungToTurn || _turned) return;
        _turned = true;
        // A deck: as the next button (its rows, then its slides; with sync the output screen turns). A song, passage or
        // text: the output panel turns to its next page, as a picked step does, and the caption follows.
        if (_captions.Following) { Step(1, asked: false); return; }
        var pages = _host.OutputPages;
        int at = pages.TakeWhile(page => !page.IsCurrent).Count();
        if (_captions.Mirroring && at + 1 < pages.Count) _host.GoToOutputPage(pages[at + 1].Index);
    }
}
