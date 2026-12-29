using System;
using System.Collections.Generic;
using System.IO;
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
/// The length of the file asked for last, read off the UI thread once it has stayed the last for a while (settle, in ms):
/// stepping through a list opens nothing. Reads do not wait for each other (a network share may not answer for long), but no
/// more than four run at once. An answer for another file than the last is dropped. Used on the UI thread only.
/// </summary>
internal sealed class MediaLengthReader(Func<string, MediaLength> read, Action answered, int settle = 200)
{
    private readonly HashSet<string> _reading = [];
    private string _file, _wanted; // asked for last; the same once it has stayed
    private int _asked;

    /// <summary>The answer for the file asked for last; null while it is not known.</summary>
    internal MediaLength? Length { get; private set; }

    /// <summary>Asks for a file's length; the same file again asks nothing, null forgets the file.</summary>
    internal async void Ask(string file)
    {
        if (file == _file) return;
        (_file, _wanted, Length) = (file, null, null);
        int asked = ++_asked;
        if (file == null) return;
        await Task.Delay(settle);
        if (asked != _asked) return;
        _wanted = file;
        ReadWanted();
    }

    private async void ReadWanted()
    {
        if (_wanted is not { } file || Length != null || _reading.Contains(file) || _reading.Count == 4) return; // (the end of a read comes back here)
        _reading.Add(file);
        var length = await Task.Run(() => read(file));
        _reading.Remove(file);
        if (file == _wanted)
        {
            Length = length;
            answered();
        }
        else ReadWanted();
    }
}
