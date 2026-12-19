using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OfficeLib;

namespace Axicultus.Wpf.Rendering;

/// <summary>
/// Renders the worship list's presentations into the render service's cache while the operator does nothing (a093, as
/// FrmMain.PowerPointAhead of Axicultuss), so their slides are there at the first click. One row a turn, one slide after
/// another; it ends before the next slide when <paramref name="mayRender"/> says no, and is started again later.
/// </summary>
internal sealed class PowerPointAhead(IPowerPointRenderService render, Func<bool> mayRender)
{
    // The file versions done, or that could not be rendered: not tried again in this session.
    private readonly HashSet<string> _done = new(StringComparer.OrdinalIgnoreCase);
    private int _row;
    private bool _running;

    /// <summary>The next row of the list; <paramref name="decks"/> holds each row's presentation, null for another kind.</summary>
    public async Task RenderNextAsync(IReadOnlyList<string?> decks)
    {
        if (_running || decks.Count == 0 || !mayRender()) return;
        _row = (_row + 1) % decks.Count;
        if (decks[_row] is not { Length: > 0 } path) return;
        var source = SlideImageManifest.ReadSource(path);
        string version = source == null ? path : $"{path}|{source.LastWriteTicks}|{source.Length}";
        if (_done.Contains(version)) return;

        _running = true;
        try
        {
            int count = source != null && SlideImageManifest.IsZipFile(path) ? 1 : 0;
            for (int slide = 1; slide <= count; slide++)
            {
                if (!mayRender()) return;
                // The size of the preview and its thumbnails (PowerPointPreviewViewModel), or the cache would not serve them.
                var result = await render.RenderSlideAsync(new(path, slide, LegacyPowerPointImageSize.Width,
                    LegacyPowerPointImageSize.Height, TimeSpan.FromSeconds(60))).ConfigureAwait(true);
                count = result.Slide?.SlideCount ?? 0;
            }
            _done.Add(version);
        }
        finally { _running = false; }
    }
}
