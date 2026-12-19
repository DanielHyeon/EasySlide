using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf.Rendering;
using Xunit;

namespace Axicultus.Wpf.Tests.Rendering;

public sealed class PowerPointAheadTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("Axicultus_Ahead_");

    public void Dispose() => _directory.Delete(true);

    private string Deck(string name, string content = "PK")
    {
        string path = Path.Combine(_directory.FullName, name);
        File.WriteAllText(path, content);
        return path;
    }

    private sealed class Render(int slides) : IPowerPointRenderService
    {
        public List<string> Asked { get; } = [];

        public Task<PowerPointRenderResult> RenderSlideAsync(PowerPointRenderRequest request, CancellationToken cancellationToken = default)
        {
            Asked.Add($"{Path.GetFileName(request.FilePath)} {request.SlideNumber} {request.PixelWidth}x{request.PixelHeight}");
            return Task.FromResult(new PowerPointRenderResult(PowerPointRenderErrorKind.None, new(request.FilePath, request.SlideNumber, slides,
                640, 480, [1], "image/png", DateTimeOffset.UtcNow), null, false, TimeSpan.Zero));
        }

        public void ClearCache() { }
    }

    [Fact]
    public async Task EveryPresentationOfTheListIsRenderedOnceAndAgainAfterASave()
    {
        string a = Deck("a.pptx"), b = Deck("b.pptx");
        string?[] list = [a, null, b, Deck("password.pptx", "\u00d0\u00cf"), Path.Combine(_directory.FullName, "missing.pptx")];
        var render = new Render(2);
        var sut = new PowerPointAhead(render, () => true);

        for (int turn = 0; turn < 3 * list.Length; turn++) await sut.RenderNextAsync(list);
        Assert.Equal(["a.pptx 1 640x480", "a.pptx 2 640x480", "b.pptx 1 640x480", "b.pptx 2 640x480"], render.Asked.Order());

        render.Asked.Clear();
        File.WriteAllText(a, "PK saved again");
        for (int turn = 0; turn < list.Length; turn++) await sut.RenderNextAsync(list);
        Assert.Equal(["a.pptx 1 640x480", "a.pptx 2 640x480"], render.Asked);
    }

    [Fact]
    public async Task ItStopsBeforeTheNextSlideWhenTheOperatorWorksAndComesBack()
    {
        string?[] list = [Deck("a.pptx")];
        var render = new Render(3);
        bool idle = true;
        var sut = new PowerPointAhead(render, () => idle && render.Asked.Count != 1);

        await sut.RenderNextAsync(list);
        Assert.Single(render.Asked);

        idle = false;
        render.Asked.Clear();
        await sut.RenderNextAsync(list);
        Assert.Empty(render.Asked);
    }

    [Fact]
    public void TheSizeSetByTheOperatorIsTheOnlyLimitOfTheStoredPictures()
    {
        for (int i = 0; i < 600; i++) Deck($"{i}.slide");
        var cache = new PowerPointDiskCache(_directory.FullName);

        cache.Trim(1200);
        Assert.Equal(600, _directory.GetFiles("*.slide").Length);
        cache.Trim(1000);
        Assert.Equal(500, _directory.GetFiles("*.slide").Length);
    }
}
