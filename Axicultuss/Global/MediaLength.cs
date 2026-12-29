using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Axicultus.Localization;
using DirectShowLib;

namespace Axicultus;

/// <summary>a140: a media file's length in seconds, or why it cannot be opened (then Problem is not empty).</summary>
internal readonly record struct MediaLength(double Seconds, string Problem)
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
            if (!File.Exists(file)) return new(0, UiText.Format(nameof(FrmMain), "MediaFileNotFound", Path.GetFileName(file)));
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
/// The length of the file asked for last, read off the UI thread, one read at a time: the files asked for while one is read are
/// passed over but the last, and an answer for another file than the last is dropped. Used on the UI thread only.
/// </summary>
internal sealed class MediaLengthReader(Func<string, MediaLength> read, Action answered)
{
    private string _file;
    private bool _reading;

    /// <summary>The answer for the file asked for last; null while it is not known.</summary>
    internal MediaLength? Length { get; private set; }

    /// <summary>Asks for a file's length; the same file again asks nothing, null forgets the file.</summary>
    internal async void Ask(string file)
    {
        if (file == _file) return;
        (_file, Length) = (file, null);
        if (_reading) return; // (that read goes on to this file)
        _reading = true;
        while (_file is { } next && Length == null)
        {
            var length = await Task.Run(() => read(next));
            if (next == _file) Length = length;
        }
        _reading = false;
        answered();
    }
}
