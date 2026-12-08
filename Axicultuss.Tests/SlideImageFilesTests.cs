using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

public class SlideImageFilesTests
{
    [Fact]
    public void NumberedPrefixesCountUpToTheMaximumThenStartAgain()
    {
        var files = new SlideImageFiles { Prefix = @"C:\temp\~OUTPPPreview" };
        var item = new SongSettings();
        Assert.Equal(@"C:\temp\~OUTPPPreview1", files.Next(item, useTitlePrefix: false));
        for (int i = 2; i <= SlideImageFiles.MaxSequence; i++) files.Next(item, useTitlePrefix: false);
        Assert.Equal(@"C:\temp\~OUTPPPreview" + SlideImageFiles.MaxSequence, files.FullPath);
        Assert.Equal(@"C:\temp\~OUTPPPreview1", files.Next(item, useTitlePrefix: false));
    }

    [Fact]
    public void TheTitlePrefixIsKeptAsTheFullPathAndLeavesTheNumberAlone()
    {
        var files = new SlideImageFiles { Prefix = @"C:\temp\~PREPPPreview" };
        var item = new SongSettings { Title = "설교:1", Path = @"D:\예배자료\설교.pptx" };
        files.Next(item, useTitlePrefix: false);
        string titled = files.Next(item, useTitlePrefix: true);
        Assert.Equal(Gf.PowerpointImagePrefix(item, @"C:\temp\~PREPPPreview"), titled);
        Assert.Equal(titled, files.FullPath);
        Assert.Equal(@"C:\temp\~PREPPPreview2", files.Next(item, useTitlePrefix: false));
    }
}
