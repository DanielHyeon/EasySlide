using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Axicultus.Localization;
using DirectShowLib;

namespace Axicultus;

/// <summary>a140: a media file's length in seconds, or why it cannot be opened (then Problem is not empty; Missing: it is not there).</summary>
internal readonly record struct MediaLength(double Seconds, string Problem, bool Missing = false)
{
    /// <summary>
    /// Opens the file in a graph of its own, as the player would, and lets it go: the graph never runs, so nothing is seen or
    /// heard, and no player is asked. It can take long (a slow disk, a network path): not for the UI thread.
    /// </summary>
    internal static MediaLength Read(string file)
    {
        IGraphBuilder graph = null;
        try
        {
            if (!File.Exists(file)) return new(0, UiText.Format(nameof(FrmMain), "MediaFileNotFound", Path.GetFileName(file)), Missing: true);
            graph = (IGraphBuilder)new FilterGraph();
            DsError.ThrowExceptionForHR(graph.RenderFile(file, null));
            ((IMediaPosition)graph).get_Duration(out double seconds);
            return new(seconds, "");
        }
        catch (Exception ex) { return new(0, ex.Message); }
        finally
        {
            if (graph != null) Marshal.ReleaseComObject(graph);
        }
    }
}

/// <summary>
/// The length of the file asked for last, read off the UI thread, one file at a time: the files asked for while one is read are
/// passed over but the last, and an answer for another file than the last is dropped. A read that takes longer than slow (in ms;
/// a network share that does not answer) lets one more start beside it: two at most. Used on the UI thread only.
/// </summary>
internal sealed class MediaLengthReader(Func<string, MediaLength> read, Action answered, int slow = 2000)
{
    private readonly Dictionary<string, long> _reading = []; // the files being read, and since when
    private string _file;

    /// <summary>The answer for the file asked for last; null while it is not known.</summary>
    internal MediaLength? Length { get; private set; }

    /// <summary>Asks for a file's length, again and again until it is known (a slow read gives way then); null forgets the file.</summary>
    internal async void Ask(string file)
    {
        if (file != _file) (_file, Length) = (file, null);
        if (file == null || Length != null || _reading.ContainsKey(file)) return;
        long now = Environment.TickCount64;
        if (_reading.Count == 2 || _reading.Values.Any(since => now - since < slow)) return; // (asked for again when it is done, or by the next Ask)
        _reading[file] = now;
        var length = await Task.Run(() => read(file));
        _reading.Remove(file);
        if (file == _file) Length = length;
        else if (_file != null)
        {
            Ask(_file);
            return;
        }
        answered();
    }
}
