using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120, the user's decision of 2026-12-25: a crash draft is kept per working folder.
[Collection("WPF Application")] // loads caption XAML the caption tab tests load too (see WpfApplicationCollection)
public sealed class CaptionRecoveryFolderTests : IDisposable
{
    private const string Plan = "주일", One = @"X:\church\one", Two = @"X:\church\two"; // (neither is there: the name alone counts)
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();

    public void Dispose() => _folder.Delete(true);

    private static CaptionRecovery Draft(string text, string? folder = null) => new(1, 1, Plan, text, null, 1, "", [], [], [], Folder: folder);

    // Each call is a start of the app of its own.
    private string? Read(string? folder)
    {
        using var store = new CaptionRecoveryStore(_folder.FullName);
        return store.Read(Plan, folder)?.Draft;
    }

    private async Task Save(CaptionRecovery draft)
    {
        using var store = new CaptionRecoveryStore(_folder.FullName);
        await store.SaveAsync(draft);
    }

    /// <summary>The file of every build before this one: the plan's name alone.</summary>
    private string OldFile => Path.Combine(_folder.FullName, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Plan))) + ".json");

    [Theory]
    [InlineData(One, Two)]
    [InlineData(Two, One)]
    public async Task EachFolderHasItsOwnDraft_InBothOrders(string first, string second)
    {
        await Save(Draft("first", first));
        Assert.Null(Read(second));
        await Save(Draft("second", second));

        Assert.Equal(("first", "second"), (Read(first), Read(second)));
        Assert.Equal(("second", "first"), (Read(second), Read(first)));
        Assert.Null(Read(null));
    }

    // The draft an earlier build left (none names a folder): the first folder that opens the list has it, and it alone.
    [Theory]
    [InlineData(One, Two)]
    [InlineData(Two, One)]
    public async Task ADraftWithoutAFolder_IsTheFirstFoldersOnly(string first, string second)
    {
        await Save(Draft("before"));
        await Save(Draft("old"));
        Assert.True(File.Exists(OldFile) && File.Exists(OldFile + ".bak"));
        var bytes = await File.ReadAllBytesAsync(OldFile);

        Assert.Equal("old", Read(first));
        Assert.Equal("old", Read(first));
        Assert.Null(Read(second));
        Assert.Equal(2, _folder.GetFiles().Length); // (moved with its backup, not copied and not lost)
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_folder.GetFiles("*.json").Single().FullName));
        await Save(Draft("second", second));
        Assert.Equal(("old", "second"), (Read(first), Read(second)));
        await File.WriteAllTextAsync(_folder.GetFiles("*.json").Single(file => File.ReadAllText(file.FullName).Contains("\"old\"")).FullName, "{");
        Assert.Equal("before", Read(first)); // (its backup is the folder's too)
    }

    // The order is journalled before the caption tab was ever opened: the old draft's text stays with it.
    [Fact]
    public async Task ADraftWithoutAFolder_IsKeptWhenTheOrderIsSavedFirst()
    {
        await Save(Draft("old"));
        using (var store = new CaptionRecoveryStore(_folder.FullName)) await store.SaveQueueAsync(Plan, [], 3, One);
        Assert.Equal("old", Read(One));
        Assert.Null(Read(Two));
    }

    [Fact]
    public async Task ADraftUnderTheOldFileName_ThatNamesAnotherFolder_WaitsForThatOne()
    {
        await Save(Draft("old", One));
        File.Move(_folder.GetFiles("*.json").Single().FullName, OldFile);

        Assert.Null(Read(Two));
        await Save(Draft("second", Two));
        Assert.True(File.Exists(OldFile));
        Assert.Equal(("old", "second"), (Read(One), Read(Two)));
    }

    // The earlier build ran again in between: the later draft is on offer, the one before it is its backup.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OfTwoDraftsForAFolder_TheLaterOneCounts(bool oldIsLater)
    {
        await Save(Draft("own", One));
        string own = _folder.GetFiles("*.json").Single().FullName;
        await Save(Draft("old"));
        File.SetLastWriteTimeUtc(OldFile, File.GetLastWriteTimeUtc(own).AddMinutes(oldIsLater ? 5 : -5));

        Assert.Equal(oldIsLater ? "old" : "own", Read(One));

        Assert.Equal(!oldIsLater, File.Exists(OldFile));
        await File.WriteAllTextAsync(own, "{");
        if (oldIsLater) Assert.Equal("own", Read(One));
    }

    [Theory]
    [InlineData(true)] // damaged, and no backup
    [InlineData(false)] // held by another program
    public async Task AnOldDraftThatCannotBeRead_IsToldAndStays(bool damaged)
    {
        await Save(Draft("old"));
        if (damaged) await File.WriteAllTextAsync(OldFile, "{");
        using (damaged ? null : new FileStream(OldFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<InvalidDataException>(() => Read(One));
            await Save(Draft("new", One));
            Assert.Equal("new", Read(One));
        }
        Assert.True(File.Exists(OldFile));
    }

    [Theory]
    [InlineData(@"x:\Church\ONE")]
    [InlineData(@"X:\church\one\")]
    [InlineData(@"X:/church/two/../one")]
    [InlineData(@" X:\church\one ")]
    public async Task OneFolderWrittenInAnotherWay_HasOneDraft(string other)
    {
        await Save(Draft("draft", One));
        Assert.Equal("draft", Read(other));
        await Save(Draft("next", other));
        Assert.Equal("next", Read(One));
        Assert.Single(_folder.GetFiles("*.json"));
    }

    [Theory]
    [InlineData(@"Z:\one", @"\\NAS\CHURCH\ONE")] // mapped
    [InlineData(@"\\nas\church\one\", @"\\NAS\CHURCH\ONE")]
    [InlineData(@"S:\one", @"\\NAS\CHURCH\SUB\ONE")] // substituted for a folder of the mapped drive
    [InlineData("S:\\", @"\\NAS\CHURCH\SUB")]
    [InlineData(@"C:\one", @"C:\ONE")]
    [InlineData(@"L:\one", @"L:\ONE")] // a drive that stands for itself does not hang
    public void AFolderIsKnownBehindItsDrive(string folder, string identity) => Assert.Equal(identity, CaptionRecoveryStore.FolderIdentity(folder,
        drive => drive.ToUpperInvariant() switch { "Z:" => @"\\nas\church", "S:" => @"Z:\sub\", "L:" => "L:", _ => null }));

    [Fact]
    public void TheSystemDriveStandsForNoOther() => Assert.Null(Axicultus.Interop.DriveTargets.Of(Environment.SystemDirectory[..2]));

    private sealed class RowsOfFolderOne : ICaptionQueueRecovery
    {
        public string? Folder => One;
        public (System.Text.Json.JsonElement[] Items, int Selected) Capture() => ([], -1);
        public void Restore(System.Collections.Generic.IReadOnlyList<System.Text.Json.JsonElement> items, string plan, int selected) { }
        public event Action? Replacing { add { } remove { } }
    }

    // The caption tab offers the draft of the host's folder, not another folder's and not none.
    [Fact]
    public Task TheTabOffersTheDraftOfItsFolder() => FakeCaptionHost.WithConsole(async (console, _, host, directory) =>
    {
        using (var store = new CaptionRecoveryStore(Path.Combine(directory.FullName, "CaptionRecovery")))
            foreach (var folder in new[] { One, Two })
                await store.SaveAsync(new CaptionRecovery(1, 1, host.PlanName, "draft of " + folder, null, 1, "", [], [], [], Folder: folder));
        console.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.FrameworkElement.LoadedEvent));
        var offered = typeof(CaptionConsole).GetField("_recoverable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        for (int i = 0; i < 100 && offered.GetValue(console) == null; i++) await Task.Delay(50);
        Assert.Equal("draft of " + One, ((CaptionRecovery?)offered.GetValue(console))?.Draft);
        Assert.True(console.Settings.RecoverButton.IsEnabled);
    }, show: false, setUp: host => host.Recovery = new RowsOfFolderOne());
}
