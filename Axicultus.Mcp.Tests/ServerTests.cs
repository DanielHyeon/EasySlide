using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Tests that set AXICULTUSS_SETTINGS_FILE (process-wide); their collection runs alone.</summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class AppSettingsTests
{
    private static T WithSettingsFile<T>(string path, Func<T> test)
    {
        string? previous = Environment.GetEnvironmentVariable("AXICULTUSS_SETTINGS_FILE");
        Environment.SetEnvironmentVariable("AXICULTUSS_SETTINGS_FILE", path);
        try { return test(); }
        finally { Environment.SetEnvironmentVariable("AXICULTUSS_SETTINGS_FILE", previous); }
    }

    [Fact]
    public void TheWorkingFolderIsTheArgumentElseTheOneAxicultussSaved()
    {
        using var folder = new TempFolder();
        string settings = folder.File("settings.json", """{ "Config": { "root_directory": { "kind": "String", "value": "D:\\예배 폴더\\" } } }""");
        Assert.Equal(@"E:\x", WithSettingsFile(settings, () => DataRoot.Resolve(["--data-root", @"E:\x"])));
        Assert.Equal(@"D:\예배 폴더\", WithSettingsFile(settings, () => DataRoot.Resolve([])));
        Assert.Equal(@"E:\x", WithSettingsFile(settings, () => DataRoot.Resolve([@"--data-root=E:\x"])));
        Assert.Throws<ArgumentException>(() => DataRoot.Resolve(["--data-root"]));
    }

    [Fact]
    public void WithoutSettingsTheLibraryFoldersAreFoundBesideThePowerPointSourceFolder()
    {
        using var folder = new TempFolder();
        string hymns = folder.File(@"찬송가\새찬송가-wide\268장_x.pptx", "");
        folder.File(@"찬송가\복음성가-wide\부르심.pptx", "");
        string settings = folder.File("settings.json",
            $$"""{ "options": { "PowerPointSourceFolder": { "kind": "String", "value": "{{Path.GetDirectoryName(hymns)!.Replace(@"\", @"\\")}}" } } }""");
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName, machineSettings: true);
        var result = WithSettingsFile(settings, () => Library.Find(root, "부르심"));
        Assert.Empty(result.Missing);
        Assert.Equal("song", Assert.Single(result.Files).Folder);
        Assert.Equal(268, WithSettingsFile(settings, () => Library.Find(root, "268")).Files.Single().HymnNumber);

        string none = folder.File("none.json", "{}");
        var missing = WithSettingsFile(none, () => Library.Find(root, "268")).Missing;
        Assert.Equal(2, missing.Count);
        Assert.Contains(missing, m => m.Contains("hymnFolder") && m.Contains("새찬송가-wide"));
        Assert.False(Directory.Exists(Path.Combine(root.Path, "Admin")));
    }

    // With --data-root the machine's settings are not looked at, even when they would name library folders.
    [Fact]
    public void AnExplicitWorkingFolderUsesOnlyItsOwnSettings()
    {
        using var folder = new TempFolder();
        string hymns = folder.File(@"찬송가\새찬송가-wide\268장_x.pptx", "");
        folder.File(@"찬송가\복음성가-wide\부르심.pptx", "");
        string settings = folder.File("settings.json",
            $$"""{ "options": { "PowerPointSourceFolder": { "kind": "String", "value": "{{Path.GetDirectoryName(hymns)!.Replace(@"\", @"\\")}}" } } }""");
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var result = WithSettingsFile(settings, () => Library.Find(root, "268"));
        Assert.Empty(result.Files);
        Assert.Equal(2, result.Missing.Count);
        Assert.All(result.Missing, m => Assert.Contains("--data-root", m));
        Assert.False(Directory.Exists(Path.Combine(root.Path, "Admin")));
    }
}

public class ArgumentTests
{
    // Only --data-root <folder> and --data-root=<folder>, once: a mistyped option must not serve the real working folder.
    [Theory]
    [InlineData("Unknown argument '--dataroot'", "--dataroot", @"C:\copy")]
    [InlineData("Unknown argument 'C:\\copy'", @"C:\copy")]
    [InlineData("Unknown argument 'extra'", "--data-root", @"C:\copy", "extra")]
    [InlineData("needs a folder", "--data-root")]
    [InlineData("needs a folder", "--data-root=")]
    [InlineData("needs a folder", "--data-root", "--other")]
    [InlineData("more than once", "--data-root", @"C:\a", "--data-root", @"C:\b")]
    [InlineData("more than once", @"--data-root=C:\a", "--data-root", @"C:\b")]
    public void AnythingButOneDataRootIsRefused(string message, params string[] args) =>
        Assert.Contains(message, Assert.Throws<ArgumentException>(() => DataRoot.DataRootArgument(args)).Message);

    [Fact]
    public void BothFormsGiveTheFolder()
    {
        Assert.Equal(@"C:\copy", DataRoot.DataRootArgument(["--data-root", @"C:\copy"]));
        Assert.Equal(@"C:\copy", DataRoot.DataRootArgument([@"--data-root=C:\copy"]));
        Assert.Null(DataRoot.DataRootArgument([]));
    }

    // --app names the app whose settings give the working folder (a112); without it Axicultuss, as before.
    [Theory]
    [InlineData("Axicultus", "--app", "Axicultus")]
    [InlineData("Axicultus", "--app=axicultus")]
    [InlineData("Axicultuss", "--app", "AXICULTUSS", "--data-root", @"C:\copy")]
    [InlineData("Axicultuss")]
    [InlineData("Axicultuss", "--data-root", @"C:\copy")]
    public void TheAppIsTheOneNamedElseAxicultuss(string app, params string[] args) => Assert.Equal(app, DataRoot.Arguments(args).App);

    [Theory]
    [InlineData("'EasiSlides' is not an app", "--app", "EasiSlides")]
    [InlineData("needs an app", "--app")]
    [InlineData("needs an app", "--app=")]
    [InlineData("needs an app", "--app", "--data-root", @"C:\copy")]
    [InlineData("more than once", "--app", "Axicultus", "--app=Axicultuss")]
    [InlineData("Unknown argument '--apps'", "--apps", "Axicultus")]
    public void ABadAppIsRefused(string message, params string[] args) =>
        Assert.Contains(message, Assert.Throws<ArgumentException>(() => DataRoot.Arguments(args)).Message);
}

/// <summary>The setting designTools of service-prep.json (a122): JSON true alone turns the design tools on.</summary>
public class DesignToolsSettingTests
{
    [Theory]
    [InlineData(true, """{ "designTools": true }""")]
    [InlineData(true, """{ "bibleVersion": "개역개정", /* a note */ "DesignTools": true, }""")] // names, notes and commas as for the other settings
    [InlineData(false, null)]
    [InlineData(false, "")]
    [InlineData(false, "{}")]
    [InlineData(false, """{ "designTools": false }""")]
    [InlineData(false, """{ "designTools": null }""")]
    [InlineData(false, """{ "designTools": "true" }""")]
    [InlineData(false, """{ "designTools": 1 }""")]
    [InlineData(false, """{ "designTools": True }""")]
    [InlineData(false, """{ "designTools": TRUE }""")]
    [InlineData(false, """{ "designTools": [true] }""")]
    [InlineData(false, """{ "design_tools": true }""")]
    [InlineData(false, """{ "designTools": true""")]
    [InlineData(false, "[]")]
    [InlineData(false, "null")]
    public void OnlyJsonTrueTurnsTheDesignToolsOn(bool on, string? settings)
    {
        using var folder = new TempFolder();
        if (settings is not null) folder.File(@"Admin\Mcp\service-prep.json", settings);
        Assert.Equal(on, new DataRoot(folder.Path).DesignToolsOn());
    }

    [Fact]
    public void AFileThatCannotBeOpenedLeavesThemOff()
    {
        using var folder = new TempFolder();
        string file = folder.File(@"Admin\Mcp\service-prep.json", """{ "designTools": true }""");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) Assert.False(new DataRoot(folder.Path).DesignToolsOn());
        Assert.True(new DataRoot(folder.Path).DesignToolsOn());
    }

    // A wrong value of this one setting stops no other tool.
    [Fact]
    public void AWrongValueLeavesTheOtherSettingsReadable()
    {
        using var folder = new TempFolder();
        folder.File(@"Admin\Mcp\service-prep.json", """{ "designTools": "yes", "backupDays": 40 }""");
        Assert.Equal(40, new DataRoot(folder.Path).ReadSettings()!.BackupDays);
    }
}

/// <summary>The server for the WPF app (--app Axicultus, a112): the working folder and the PowerPoint folder come from its settings.</summary>
public class WpfAppTests
{
    private static string Json(string path) => path.Replace(@"\", @"\\");

    [Fact]
    public void TheWorkingFolderIsTheOneTheWpfSettingsNameElseTheAppsOwnFallback()
    {
        using var folder = new TempFolder();
        string documents = Path.Combine(folder.Path, "Documents"), drive = Path.Combine(folder.Path, "drive");
        string saved = folder.File("settings.json", """{ "SchemaVersion": 1, "General": { "WorkingFolder": "D:\\예배 폴더" } }""");
        string none = Path.Combine(folder.Path, "none.json");
        string usual = Path.Combine(documents, "Axicultus");
        string asDefault = folder.File("default.json", $$"""{ "General": { "WorkingFolder": " {{Json(usual.ToUpperInvariant())}} " } }""");
        string withSlash = folder.File("slash.json", $$"""{ "General": { "WorkingFolder": "{{Json(usual)}}\\" } }""");
        Assert.Equal(@"D:\예배 폴더", DataRoot.WpfWorkingFolder(saved, documents, drive));
        // Nothing saved and no folder on the drive: the app's default under Documents.
        Assert.Equal(usual, DataRoot.WpfWorkingFolder(none, documents, drive));
        // The folder on the drive is there: the app takes it while the saved one is the default (SettingsService).
        Directory.CreateDirectory(Path.Combine(drive, "Axicultus"));
        Assert.Equal(Path.Combine(drive, "Axicultus"), DataRoot.WpfWorkingFolder(none, documents, drive));
        Assert.Equal(Path.Combine(drive, "Axicultus"), DataRoot.WpfWorkingFolder(asDefault, documents, drive));
        Assert.Equal(@"D:\예배 폴더", DataRoot.WpfWorkingFolder(saved, documents, drive));
        // ... unless the saved default holds a song database: it is the one in use and stays (a120, SettingsService).
        folder.File(@"Documents\Axicultus\Admin\Database\AxicultusDb.db", "songs");
        Assert.Equal(usual.ToUpperInvariant(), DataRoot.WpfWorkingFolder(asDefault, documents, drive));
        Assert.Equal(Path.Combine(drive, "Axicultus"), DataRoot.WpfWorkingFolder(none, documents, drive));
        // As the app compares (SettingsService.PathsEqual: full paths, case ignored, nothing trimmed off the end): the
        // default written with a backslash at its end is another folder to it, and stays.
        Assert.Equal(usual + @"\", DataRoot.WpfWorkingFolder(withSlash, documents, drive));
        // A file of another settings version is one the app does not use (it starts from its defaults): no guess.
        string other = folder.File("other.json", """{ "SchemaVersion": 3, "General": { "WorkingFolder": "D:\\예배 폴더" } }""");
        Assert.Contains("SchemaVersion 3", Assert.Throws<InvalidOperationException>(() => DataRoot.WpfWorkingFolder(other, documents, drive)).Message);
    }

    // Before Axicultus has started once it has no settings file. Its first start takes over earlier settings (the
    // working folder Axicultuss saved, an earlier profile's file), so the folder is not known yet: no guess.
    [Fact]
    public void BeforeAxicultusHasStartedTheFolderItWillTakeOverIsNotGuessed()
    {
        using var folder = new TempFolder();
        string documents = Path.Combine(folder.Path, "Documents"), drive = Path.Combine(folder.Path, "drive");
        string none = Path.Combine(folder.Path, "Roaming", "Axicultus", "settings.json");
        string winForms = Directory.CreateDirectory(Path.Combine(folder.Path, "Axicultuss 작업")).FullName;
        Assert.Contains("Start Axicultus once", Assert.Throws<InvalidOperationException>(() => DataRoot.WpfWorkingFolder(none, documents, drive, winForms)).Message);
        // Axicultuss' saved folder is gone (an unplugged drive): the import leaves it out, so the app's default stands.
        Assert.Equal(Path.Combine(documents, "Axicultus"), DataRoot.WpfWorkingFolder(none, documents, drive, Path.Combine(folder.Path, "gone")));
        folder.File(@"Roaming\AxicultusNext\settings.json", "{}");
        Assert.Throws<InvalidOperationException>(() => DataRoot.WpfWorkingFolder(none, documents, drive));
        // Once it has its own settings file, that file counts.
        folder.File(@"Roaming\Axicultus\settings.json", """{ "General": { "WorkingFolder": "D:\\예배 폴더" } }""");
        Assert.Equal(@"D:\예배 폴더", DataRoot.WpfWorkingFolder(none, documents, drive, winForms));
    }

    // No --app and nothing of Axicultuss on the PC: its fallback gives C:\Axicultus, which is the WPF app's folder on a PC
    // set up with Axicultus alone. Serving it under Axicultuss' name would be a guess that changes when Axicultuss arrives.
    [Fact]
    public void WithoutAppAndWithoutAxicultussTheWpfAppsFolderIsNotServedByGuess()
    {
        using var folder = new TempFolder();
        string drive = Path.Combine(folder.Path, "drive"), wpfSettings = Path.Combine(folder.Path, "settings.json");
        string own = Path.Combine(drive, "Axicultuss"), other = Directory.CreateDirectory(Path.Combine(drive, "Axicultus")).FullName;
        Assert.Equal(@"D:\저장한 폴더\", DataRoot.WinFormsWorkingFolder(@"D:\저장한 폴더\", drive, named: false, wpfSettings));
        // An earlier install's data folder, no trace of the WPF app: the fallback as before.
        Assert.Equal(other, DataRoot.WinFormsWorkingFolder(null, drive, named: false, wpfSettings));
        folder.File(@"drive\Axicultus\Axicultus.exe", "");
        Assert.Contains("--app Axicultus", Assert.Throws<ArgumentException>(() => DataRoot.WinFormsWorkingFolder(null, drive, named: false, wpfSettings)).Message);
        Assert.Equal(other, DataRoot.WinFormsWorkingFolder("", drive, named: true, wpfSettings)); // --app Axicultuss: said, not guessed
        File.Delete(Path.Combine(other, "Axicultus.exe"));
        File.WriteAllText(wpfSettings, "{}");
        Assert.Throws<ArgumentException>(() => DataRoot.WinFormsWorkingFolder(null, drive, named: false, wpfSettings));
        // Axicultuss' own folder is there: that one, whatever the WPF app has.
        Directory.CreateDirectory(own);
        Assert.Equal(own, DataRoot.WinFormsWorkingFolder(null, drive, named: false, wpfSettings));
    }

    [Fact]
    public void TheLibraryFoldersAreFoundBesideTheWpfAppsPowerPointSourceFolder()
    {
        using var folder = new TempFolder();
        string hymns = folder.File(@"찬송가\새찬송가-wide\268장_x.pptx", "");
        folder.File(@"찬송가\복음성가-wide\부르심.pptx", "");
        string settings = folder.File("settings.json", $$"""{ "PowerPoint": { "SourceFolder": "{{Json(Path.GetDirectoryName(hymns)!)}}" } }""");
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName, machineSettings: true, DataRoot.Wpf) { WpfSettingsFile = settings };
        var result = Library.Find(root, "부르심");
        Assert.Empty(result.Missing);
        Assert.Equal("song", Assert.Single(result.Files).Folder);
        Assert.Equal(268, Library.Find(root, "268").Files.Single().HymnNumber);

        // No source folder chosen in the WPF app: said so, as for Axicultuss.
        var bare = new DataRoot(root.Path, machineSettings: true, DataRoot.Wpf) { WpfSettingsFile = folder.File("bare.json", """{ "PowerPoint": { "SourceFolder": "" } }""") };
        Assert.Equal(2, Library.Find(bare, "268").Missing.Count);
    }

    // The WPF app shows a list's songs from the database chosen in its settings while that file is there, else from the
    // working folder's own (MainViewModel.ResolveSongDetailDatabasePath); a song id from another database would be
    // another song in the app.
    [Fact]
    public void TheSongDatabaseIsTheOneChosenInTheWpfAppsSettingsElseTheWorkingFoldersOwn()
    {
        using var folder = new TempFolder();
        string chosen = Path.Combine(folder.Path, "다른 곳", "Songs.db");
        string settings = folder.File("settings.json", $$"""{ "Data": { "AdminDatabasePath": "{{Json(chosen)}}" } }""");
        string work = Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName;
        string own = ProductStorage.SongDatabase(work);
        // The chosen file is not there (an unplugged drive): the app falls back, and so does the server.
        Assert.Equal(own, new DataRoot(work, machineSettings: true, DataRoot.Wpf) { WpfSettingsFile = settings }.SongDatabase());
        folder.File(@"다른 곳\Songs.db", "");
        Assert.Equal(chosen, new DataRoot(work, machineSettings: true, DataRoot.Wpf) { WpfSettingsFile = settings }.SongDatabase());
        // None chosen, no settings file, Axicultuss, or a folder given with --data-root: the working folder's own.
        string bare = folder.File("bare.json", """{ "Data": { "AdminDatabasePath": "" } }""");
        Assert.Equal(own, new DataRoot(work, machineSettings: true, DataRoot.Wpf) { WpfSettingsFile = bare }.SongDatabase());
        Assert.Equal(own, new DataRoot(work, machineSettings: true, DataRoot.Wpf) { WpfSettingsFile = Path.Combine(folder.Path, "none.json") }.SongDatabase());
        Assert.Equal(own, new DataRoot(work, machineSettings: true) { WpfSettingsFile = settings }.SongDatabase());
        Assert.Equal(own, new DataRoot(work, machineSettings: false, DataRoot.Wpf) { WpfSettingsFile = settings }.SongDatabase());
    }

    // (a113) The apps keep the program that reads a score's words beside their exe, and a working folder need not be
    // the install folder: the Setup records where it installed the apps.
    [Fact]
    public void TheOcrHelperIsFoundInTheWorkingFolderElseWhereTheSetupInstalledTheApps()
    {
        using var folder = new TempFolder();
        string work = Directory.CreateDirectory(Path.Combine(folder.Path, "작업 폴더")).FullName;
        string wpf = Path.Combine(folder.Path, "Axicultus"), winForms = Path.Combine(folder.Path, "Axicultuss");
        string record = folder.File("installed.json", $$"""{ "apps": { "Axicultuss": { "folder": "{{Json(winForms)}}" }, "Axicultus": { "folder": "{{Json(wpf)}}" } } }""");
        DataRoot Root(string app, bool machine = true, string? file = null) => new(work, machine, app) { SetupRecordFile = file ?? record };

        // Nowhere: every place looked in is named.
        var missing = Assert.Throws<ModelContextProtocol.McpException>(() => ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf)));
        Assert.Contains(Path.Combine(work, "ocr"), missing.Message);
        Assert.Contains(Path.Combine(wpf, "ocr"), missing.Message);
        Assert.Contains(Path.Combine(winForms, "ocr"), missing.Message);

        // The other app's helper serves too (the same program); the served app's own comes first.
        string other = folder.File(@"Axicultuss\ocr\Axicultus.Ocr.exe", "");
        Assert.Equal(other, ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf)));
        string own = folder.File(@"Axicultus\ocr\Axicultus.Ocr.exe", "");
        Assert.Equal(own, ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf)));
        Assert.Equal(other, ScoreTranscriber.OcrHelper(Root(DataRoot.WinForms)));

        // With --data-root only that folder counts; a record that is not there or cannot be read is none.
        Assert.Throws<ModelContextProtocol.McpException>(() => ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf, machine: false)));
        Assert.Empty(Root(DataRoot.Wpf, file: Path.Combine(folder.Path, "none.json")).InstallFolders());
        Assert.Empty(Root(DataRoot.Wpf, file: folder.File("cut.json", """{ "apps": { "Axicultus": """)).InstallFolders());
        Assert.Empty(Root(DataRoot.Wpf, file: folder.File("relative.json", """{ "apps": { "Axicultus": { "folder": "Axicultus" } } }""")).InstallFolders());
        Assert.Empty(Root(DataRoot.Wpf, file: folder.File("list.json", "[]")).InstallFolders());
        Assert.Empty(Root(DataRoot.Wpf, file: folder.File("text.json", """{ "apps": { "Axicultus": "C:\\Axicultus" } }""")).InstallFolders());
        Assert.Empty(Root(DataRoot.Wpf, file: folder.File("apps.json", """{ "apps": [ 1 ] }""")).InstallFolders());

        // The helper of the app that has the server's version first: a newer server kept under an older app must not
        // run that app's older helper (also where that app's install folder is the working folder), nor an older
        // server the helper of an app that was updated without it (-NoServer).
        string newerOther = folder.File("newer.json", $$"""{ "apps": { "Axicultuss": { "folder": "{{Json(winForms)}}", "commitTime": 3000 }, "Axicultus": { "folder": "{{Json(wpf)}}", "commitTime": 2000 } }, "server": { "commitTime": 3000 } }""");
        string olderServer = folder.File("older.json", $$"""{ "apps": { "Axicultuss": { "folder": "{{Json(winForms)}}", "commitTime": 2000 }, "Axicultus": { "folder": "{{Json(wpf)}}", "commitTime": 3000 } }, "server": { "commitTime": 2000 } }""");
        Assert.Equal(other, ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf, file: olderServer)));
        Assert.Equal(other, ScoreTranscriber.OcrHelper(Root(DataRoot.WinForms, file: olderServer)));
        Assert.Equal(own, ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf, file: folder.File("noserver.json", $$"""{ "apps": { "Axicultuss": { "folder": "{{Json(winForms)}}", "commitTime": 3000 }, "Axicultus": { "folder": "{{Json(wpf)}}", "commitTime": 2000 } } }"""))));
        Assert.Equal(other, ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf, file: newerOther)));
        Assert.Equal(other, ScoreTranscriber.OcrHelper(new DataRoot(wpf + @"\", true, DataRoot.Wpf) { SetupRecordFile = newerOther }));
        Assert.Equal(own, ScoreTranscriber.OcrHelper(new DataRoot(wpf, true, DataRoot.Wpf) { SetupRecordFile = record }));

        // The working folder's own helper comes before the install folders, and ocrFolder is the only place when given.
        string inWork = folder.File(@"작업 폴더\ocr\Axicultus.Ocr.exe", "");
        Assert.Equal(inWork, ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf)));
        string named = Path.Combine(folder.Path, "다른 ocr");
        folder.File(@"작업 폴더\Admin\Mcp\service-prep.json", $$"""{ "ocrFolder": "{{Json(named)}}" }""");
        var onlyNamed = Assert.Throws<ModelContextProtocol.McpException>(() => ScoreTranscriber.OcrHelper(Root(DataRoot.Wpf)));
        Assert.Contains(named, onlyNamed.Message);
        Assert.DoesNotContain(Path.Combine(wpf, "ocr"), onlyNamed.Message);
    }
}

/// <summary>The built server over standard input/output, as Claude starts it.</summary>
public class ServerProcessTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static Process Start(params string[] args)
    {
        string server = Path.Combine(AppContext.BaseDirectory, "Axicultus.Mcp.dll");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false), StandardInputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false) };
        foreach (string arg in args.Prepend(server)) start.ArgumentList.Add(arg);
        return Process.Start(start)!;
    }

    // Through the real process: the server stops with code 2 and the reason on standard error, writes nothing on standard
    // output and never starts serving.
    [Theory]
    [InlineData("Unknown argument '--dataroot'", "--dataroot", "{0}")]
    [InlineData("Unknown argument 'extra'", "--data-root", "{0}", "extra")]
    [InlineData("needs a folder", "--data-root")]
    [InlineData("needs a folder", "--data-root=")]
    [InlineData("more than once", "--data-root", "{0}", "--data-root={0}")]
    [InlineData("'EasiSlides' is not an app", "--data-root", "{0}", "--app", "EasiSlides")]
    public async Task ABadArgumentStopsTheServerBeforeItStarts(string message, params string[] args)
    {
        using var folder = new TempFolder();
        using var process = Start(args.Select(a => string.Format(System.Globalization.CultureInfo.InvariantCulture, a, folder.Path)).ToArray());
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill();
            Assert.Fail("The server did not stop.");
        }
        Assert.Equal(2, process.ExitCode);
        Assert.Contains(message, await error);
        Assert.Equal("", await output);
    }

    // The design tools are off (a122) unless service-prep.json has designTools as true: not listed, and unknown when called
    // by name. Every other tool is there either way, also with a settings file that is no JSON.
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, """{ "designTools": true }""", true)]
    [InlineData(false, """{ "designTools": "true" }""", false)]
    [InlineData(false, """{ "designTools": tr""", false)]
    public void TheServerListsItsToolsWithTheirHintsAndWritesOnlyProtocolMessages(bool equalsForm, string? settings, bool designTools)
    {
        using var folder = new TempFolder();
        if (settings is not null) folder.File(@"Admin\Mcp\service-prep.json", settings);
        folder.File(@"Admin\WorshipLists\Json\a.json", """{ "version": 2, "items": [ { "itemId": "T1", "title": "C:\\x.txt", "folder": "", "formatData": "" } ] }""");
        using var process = equalsForm ? Start("--data-root=" + folder.Path, "--app=Axicultus") : Start("--data-root", folder.Path);
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        bool exited = false;
        try
        {
            JsonNode Send(string message)
            {
                process.StandardInput.WriteLine(message);
                process.StandardInput.Flush();
                if (JsonNode.Parse(message)!["id"] is null) return null!;
                string line = process.StandardOutput.ReadLine() ?? throw new Xunit.Sdk.XunitException("The server closed its output.");
                var reply = JsonNode.Parse(line)!; // anything but a JSON-RPC message on stdout fails here
                Assert.Equal("2.0", reply["jsonrpc"]!.GetValue<string>());
                return reply;
            }

            var hello = Send("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
            // The instructions name the folder whose lists this server changes: a PC with both apps has a server for each.
            Assert.Contains($"the working folder {folder.Path}", hello["result"]!["instructions"]!.GetValue<string>());
            Send("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            var tools = Send("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""")["result"]!["tools"]!.AsArray();
            string[] reading = ["backups", "bible_lookup", "hwp_read", "library_find", "pptx_pictures", "pptx_read", "pptx_render", "recipe_get", "score_deck_get", "score_read", "service_list_get", "service_lists", "text_read"];
            string[] changing = ["backup_restore", "pptx_edit", "service_list_save", "text_write"];
            string[] adding = ["download_fetch", "library_add", "picture_deck_create", "score_deck_create", "score_transcribe", "service_file_add"]; // they make new files and never overwrite one
            if (designTools) (changing, adding) = ([.. changing, "design_apply"], [.. adding, "design_draft"]);
            // It writes its own check record into the data root (the newest replaces an older one for the same bytes).
            string[] recording = ["score_compare"];
            var named = tools.ToDictionary(t => t!["name"]!.GetValue<string>(), t => t!["annotations"]!);
            Assert.Equal(reading.Concat(changing).Concat(adding).Concat(recording).Order(), named.Keys.Order());
            Assert.All(recording, name =>
            {
                Assert.False(named[name]["readOnlyHint"]!.GetValue<bool>(), name);
                Assert.False(named[name]["destructiveHint"]!.GetValue<bool>(), name);
                Assert.True(named[name]["idempotentHint"]!.GetValue<bool>(), name);
            });
            Assert.All(reading, name =>
            {
                Assert.True(named[name]["readOnlyHint"]!.GetValue<bool>(), name);
                Assert.False(named[name]["destructiveHint"]!.GetValue<bool>(), name);
            });
            Assert.All(changing, name =>
            {
                Assert.False(named[name]["readOnlyHint"]!.GetValue<bool>(), name);
                Assert.True(named[name]["destructiveHint"]!.GetValue<bool>(), name);
            });
            Assert.All(adding, name =>
            {
                Assert.False(named[name]["readOnlyHint"]!.GetValue<bool>(), name);
                Assert.False(named[name]["destructiveHint"]!.GetValue<bool>(), name);
            });
            Assert.True(named["download_fetch"]["openWorldHint"]!.GetValue<bool>());
            // The descriptions tell of shrinkOnOverflow, scoreWordGap and scoreWordPull with their defaults and an order pass's transpose.
            var described = tools.ToDictionary(t => t!["name"]!.GetValue<string>(), t => t!);
            string edit = described["pptx_edit"]!["description"]!.GetValue<string>(), deck = described["score_deck_create"]!["description"]!.GetValue<string>();
            Assert.Contains("shrinkOnOverflow", edit);
            Assert.Contains($"setting scoreWordGap (hundredths of an em from 0 to 100, default {ScoreLyrics.DefaultWordGap}, 0 off)", deck);
            Assert.Contains($"setting scoreWordPull (hundredths of an em from 0 to 55, default {ScoreLyrics.DefaultWordPull}, 0 off)", deck);
            Assert.Equal(15, ScoreLyrics.DefaultWordPull);
            var orderSchema = described["score_deck_create"]!["inputSchema"]!["properties"]!["order"]!;
            Assert.Contains("transpose", orderSchema["description"]!.GetValue<string>());
            Assert.Contains("\"transpose\"", orderSchema.ToJsonString()); // a property of each pass
            var call = Send("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"service_list_get","arguments":{"name":"a"}}}""");
            string text = call["result"]!["content"]![0]!["text"]!.GetValue<string>();
            Assert.Contains("\"kind\":\"text\"", text);
            var refused = Send("""{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"service_list_get","arguments":{"name":"없음"}}}""");
            Assert.True(refused["result"]!["isError"]!.GetValue<bool>());
            Assert.Contains("없음", refused["result"]!["content"]![0]!["text"]!.GetValue<string>());
            // A design tool by name: off, the same answer as any name the server does not have; on, the tool's own.
            string Called(string name) => Send($$"""{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"{{name}}","arguments":{"list":"a","deck":"C:\\x.pptx","job":"j","operatorApproved":false} } }""").ToJsonString();
            string unknown = Called("no_such_tool");
            Assert.Contains("no_such_tool", unknown);
            Assert.All(["design_draft", "design_apply"], name => Assert.Equal(!designTools, Called(name) == unknown.Replace("no_such_tool", name)));
        }
        finally
        {
            process.StandardInput.Close();
            exited = process.WaitForExit(10000);
            if (!exited) process.Kill();
        }
        Assert.True(exited, "The server did not exit after its input closed.");
        Assert.Equal(0, process.ExitCode);
    }

    // The SDK makes a ScoreTools for each call: the real server's decks drawn one after another without a look (and no
    // scoreLook setting) are each picked at random, never in the look of the deck before.
    [MuseScoreFact]
    public void TheRealServerNeverDrawsTwoDecksInARowInTheSameRandomLook()
    {
        using var folder = new TempFolder();
        string root = Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName;
        string xml = folder.File("melody.musicxml", Scores.Xml("4/4", ScoreToolsTests.Melody));
        using var process = Start("--data-root", root);
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        bool exited = false;
        var looks = new List<string>();
        try
        {
            JsonNode Send(int? id, string method, JsonObject? parameters = null)
            {
                var message = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method };
                if (id is not null) message["id"] = id;
                if (parameters is not null) message["params"] = parameters;
                process.StandardInput.WriteLine(message.ToJsonString());
                process.StandardInput.Flush();
                if (id is null) return null!;
                while (true) // a notification may come first
                {
                    var read = process.StandardOutput.ReadLineAsync();
                    if (!read.Wait(TimeSpan.FromMinutes(3))) throw new Xunit.Sdk.XunitException($"No answer to {method} in 3 minutes.");
                    var reply = JsonNode.Parse(read.Result ?? throw new Xunit.Sdk.XunitException("The server closed its output."))!;
                    if (reply["id"]?.GetValue<int>() == id) return reply;
                }
            }

            Send(1, "initialize", new JsonObject { ["protocolVersion"] = "2025-06-18", ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "test", ["version"] = "1" } });
            Send(null, "notifications/initialized");
            for (int call = 0; call < 5; call++) // without the memory, 5 picks repeat one at least 80% of the time
            {
                var result = Send(10 + call, "tools/call", new JsonObject { ["name"] = "score_deck_create",
                    ["arguments"] = new JsonObject { ["musicXmlPath"] = xml, ["fileName"] = "시험 곡 (C) 콘티.pptx" } })["result"]!;
                string text = result["content"]![0]!["text"]!.GetValue<string>();
                Assert.False(result["isError"]?.GetValue<bool>() ?? false, text);
                var look = JsonNode.Parse(text)!["look"]!;
                Assert.Equal("picked at random (default)", look["from"]!.GetValue<string>());
                looks.Add(look["name"]!.GetValue<string>());
            }
        }
        finally
        {
            process.StandardInput.Close();
            exited = process.WaitForExit(30000);
            if (!exited) process.Kill(entireProcessTree: true);
        }
        output.WriteLine("Looks drawn by the real server: " + string.Join(", ", looks));
        Assert.All(looks, name => Assert.Contains(name, ScoreLook.All.Select(l => l.Name)));
        Assert.All(looks.Zip(looks.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
        Assert.True(exited, "The server did not exit after its input closed.");
    }
}
