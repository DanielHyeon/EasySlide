using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Axicultus.Licensing;
using Axicultus.Module;
using Axicultus.Util;
using Xunit;
using Timer = System.Windows.Forms.Timer;

namespace Axicultus.Tests;

/// <summary>
/// a114: a refusal is the last thing a handler does. The real methods of the main form are called on a form whose own
/// constructor did not run (it reads the profile and the databases): only the Form part and the designer's parts are made.
/// </summary>
public sealed class LicenceRefusalTests : IDisposable
{
    internal const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private readonly LicenceSession _session = FrmMain.LicenceSession;
    private readonly string _output = Gf.Monitors.OutputName;
    private readonly List<string> _told = [];

    public LicenceRefusalTests()
    {
        FrmMain.Licence.Refused += _told.Add;
        Gf.Monitors.OutputName = MonitorLayout.None; // (a test that fails must not start a show on this PC)
    }

    public void Dispose()
    {
        FrmMain.Licence.Refused -= _told.Add;
        FrmMain.LicenceSession = _session;
        Gf.Monitors.OutputName = _output;
        Gf.Show.Running = Gf.Show.Black = Gf.ShowLiveCam = Gf.WMP_Present = false;
        Gf.Show.StartPresAt = Gf.OutputItem.CurItemNo = Gf.PreviewItem.CurItemNo = 0;
        Gf.OutputItem.ItemID = Gf.PreviewItem.ItemID = "";
        Gf.OutputItem.Source = Gf.PreviewItem.Source = default;
        Gf.OpenLists.Mode = default;
    }

    private static void Set(LicenceGateKind kind) => FrmMain.LicenceSession = LicenceSession.Fixed(LicenceDeskTests.Gate(kind));

    internal static T Bare<T>() where T : Form
    {
        var form = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        typeof(Form).GetConstructor(Type.EmptyTypes)!.Invoke(form, null);
        foreach (var field in typeof(T).GetFields(All).Where(f => !f.IsStatic && f.DeclaringType == typeof(T) && typeof(IComponent).IsAssignableFrom(f.FieldType)))
            if (!field.Name.StartsWith("_licence", StringComparison.Ordinal) && !typeof(Form).IsAssignableFrom(field.FieldType) && field.FieldType.GetConstructor(Type.EmptyTypes) is { } make)
                field.SetValue(form, make.Invoke(null));
        return form;
    }

    internal static FieldInfo Field(object owner, string name) => owner.GetType().GetField(name, All) ?? throw new MissingFieldException(name);
    internal static T Get<T>(object owner, string name) => (T)Field(owner, name).GetValue(owner);

    internal static void Call(object owner, string name, params object[] args) => owner.GetType().GetMethods(All)
        .Single(m => m.Name == name && m.GetParameters().Length == args.Length && m.GetParameters().Zip(args).All(p => p.First.ParameterType.IsInstanceOfType(p.Second)))
        .Invoke(owner, args);

    private static ListView Order(FrmMain form, int rows)
    {
        var list = Get<ListView>(form, "WorshipListItems");
        for (int i = 0; i < rows; i++) list.Items.Add(new ListViewItem(["t" + i, "D1", "", "", "", "", "", ""]));
        list.View = View.Details;
        list.Columns.Add("", 200);
        _ = list.Handle;
        return list;
    }

    private static void Drop(FrmMain form, ListView list, string from, int y)
    {
        var data = from == DataFormats.FileDrop ? new DataObject(DataFormats.FileDrop, new[] { "none.txt" }) : new DataObject("System.Windows.Forms.ListView+SelectedListViewItemCollection", "x");
        Field(form, "DragListView").SetValue(form, from);
        var at = list.PointToScreen(new Point(5, y));
        Call(form, "WorshipList_DragDrop", list, new DragEventArgs(data, 0, at.X, at.Y, DragDropEffects.All, DragDropEffects.Copy));
    }

    // A show runs, another order without rows was opened, and something is dropped on it.
    [Theory]
    [InlineData("SongsList")]
    [InlineData("InfoScreenList")]
    [InlineData("PowerpointList")]
    [InlineData("MediaList")]
    [InlineData("FileDrop")]
    public void ARefusedDropOnAnEmptyOrderLeavesTheShowOn(string from) => MonitorPresentationTests.RunOnSta(() =>
    {
        Set(LicenceGateKind.Grace);
        var form = Bare<FrmMain>();
        var list = Order(form, 0);
        Gf.Show.Running = true;
        Gf.OutputItem.CurItemNo = 3;
        Drop(form, list, from, 20);
        Assert.Single(_told);
        Assert.True(Gf.Show.Running);
        Assert.Equal(3, Gf.OutputItem.CurItemNo);
        Assert.Empty(list.Items);
    });

    // The same with an order that has rows: the place of the show stays; so does the order when a row of it is moved.
    [Theory]
    [InlineData("SongsList")]
    [InlineData("WorshipList")]
    public void ARefusedDropOnAnotherOrderLeavesThePlaceOfTheShow(string from) => MonitorPresentationTests.RunOnSta(() =>
    {
        Set(LicenceGateKind.Grace);
        var form = Bare<FrmMain>();
        var list = Order(form, 4);
        list.Items[0].Selected = true;
        list.Items[2].BackColor = Color.Red; // (the mark of the drag)
        Gf.OutputItem.CurItemNo = 3;
        Drop(form, list, from, 2000);
        Assert.Single(_told);
        Assert.Equal((3, 0), (Gf.OutputItem.CurItemNo, Gf.Show.StartPresAt));
        Assert.Equal(["t0", "t1", "t2", "t3"], list.Items.Cast<ListViewItem>().Select(row => row.Text));
        Assert.All(list.Items.Cast<ListViewItem>(), row => Assert.Equal("", row.SubItems[6].Text));
        Assert.NotEqual(Color.Red, list.Items[2].BackColor);
    });

    // No row selected, a passage outside the order on the output column, no show: "go live, next".
    [Fact]
    public void ARefusedGoLiveNextMovesNothing() => MonitorPresentationTests.RunOnSta(() =>
    {
        Set(LicenceGateKind.Grace);
        var form = Bare<FrmMain>();
        Field(form, "_nextGuard").SetValue(form, new SendRepeatGuard(() => Environment.TickCount64));
        var list = Order(form, 3);
        (Gf.OutputItem.ItemID, Gf.OutputItem.Source) = ("x", ItemSource.HolyBible);
        Call(form, "Menu_PreviewGoLiveNext_Click", form, EventArgs.Empty);
        Assert.Single(_told);
        Assert.False(Gf.Show.Running);
        Assert.Empty(list.SelectedItems);
    });

    // What a refused start leaves as it was: the place of the show, the black screen and the camera's window; the buttons go back.
    [Theory]
    [InlineData("GoLive")]
    [InlineData("PreviewItemToLive")]
    [InlineData("SetLiveCamera")]
    public void ARefusedStartChangesNothing(string way) => MonitorPresentationTests.RunOnSta(() =>
    {
        Set(LicenceGateKind.Locked);
        var form = Bare<FrmMain>();
        Order(form, 3);
        var camera = Bare<FrmLaunchMediaPlayer>();
        Field(form, "_cameraWindow").SetValue(form, camera);
        var button = Get<CheckBox>(form, "cbGoLive");
        Gf.WMP_Present = Gf.Show.Black = true;
        Gf.Show.StartPresAt = 2;
        (Gf.OutputItem.ItemID, Gf.OutputItem.Source, Gf.OutputItem.CurItemNo) = ("x", ItemSource.WorshipList, 2);
        (Gf.PreviewItem.ItemID, Gf.PreviewItem.Source, Gf.PreviewItem.CurItemNo) = ("y", ItemSource.WorshipList, 1);
        if (way == "GoLive") button.Checked = true; // (the click did it)
        if (way == "PreviewItemToLive") Call(form, way); else Call(form, way, true);
        Assert.Single(_told);
        Assert.False(Gf.Show.Running || Gf.ShowLiveCam || button.Checked || Get<ToolStripMenuItem>(form, "Menu_StartShow").Checked);
        Assert.True(Gf.Show.Black);
        Assert.Equal((2, 2, "x"), (Gf.Show.StartPresAt, Gf.OutputItem.CurItemNo, Gf.OutputItem.ItemID));
        Assert.Same(camera, form.CameraWindow);
    });

    // A refused alert: its text is neither the next alert's nor in the history file. Stop asks nothing.
    [Theory]
    [InlineData("cbMessageAlert", "MessageShow_Click")]
    [InlineData("cbParentalAlert", "ParentalShow_Click")]
    public void ARefusedAlertIsNotKept(string box, string button) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (alerts, parental, message, details) = (Gf.Paths.AlertsFile, Gf.Paths.ParentalFile, Gf.Alert.MessageDetails, Gf.Alert.ParentalDetails);
        string file = Path.Combine(Path.GetTempPath(), "LicenceRefusalTests-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            Gf.Paths.AlertsFile = Gf.Paths.ParentalFile = file;
            Gf.Alert.MessageDetails = Gf.Alert.ParentalDetails = "before";
            Set(LicenceGateKind.Grace);
            using var window = new FrmShowAlert();
            int sent = 0;
            window.OnMessage += (_, _) => sent++;
            Get<ComboBox>(window, box).Text = "refused alert";
            Call(window, button, window, EventArgs.Empty);
            Assert.Single(_told);
            Assert.Equal(("before", "before", 0, false), (Gf.Alert.MessageDetails, Gf.Alert.ParentalDetails, sent, File.Exists(file)));
            Call(window, "BtnStop_Click", window, EventArgs.Empty);
            Assert.Single(_told);

            Set(LicenceGateKind.Valid);
            Call(window, button, window, EventArgs.Empty);
            Assert.Equal((1, true), (sent, File.Exists(file)));
        }
        finally
        {
            (Gf.Paths.AlertsFile, Gf.Paths.ParentalFile, Gf.Alert.MessageDetails, Gf.Alert.ParentalDetails) = (alerts, parental, message, details);
            File.Delete(file);
        }
    });

    // The quick find: a song or verses that may not be added leave the results, the text typed and the open tab.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARefusedSearchHitLeavesTheSearchOpen(bool adds) => MonitorPresentationTests.RunOnSta(() =>
    {
        Set(LicenceGateKind.Grace);
        var form = Bare<FrmMain>();
        var (results, text, tabs) = (Get<ListBox>(form, "_searchResults"), Get<ToolStripTextBox>(form, "Main_UnifiedSearch"), Get<TabControl>(form, "tabControlLists"));
        var worship = Get<TabPage>(form, "tabWorshipList");
        tabs.TabPages.AddRange([new TabPage(), worship]);
        text.Text = "query";
        int opened = 0;
        var hit = typeof(FrmMain).GetNestedType("SearchHit", All)!;
        results.Items.Add(Activator.CreateInstance(hit, "hit", (Func<bool>)(() => { opened++; return true; }), false, adds)!);
        results.SelectedIndex = 0;
        form.OpenSearchHit(send: false);
        Assert.Equal(adds ? (1, 0, "query") : (0, 1, ""), (_told.Count, opened, text.Text));
        Assert.Equal(adds, tabs.SelectedTab != worship);
    });

    // Bible, "add and show": the passage picked before stays.
    [Fact]
    public void ARefusedPassageLeavesTheOnePickedBefore() => MonitorPresentationTests.RunOnSta(() =>
    {
        Set(LicenceGateKind.Grace);
        var form = Bare<FrmMain>();
        Field(form, "HB_CurSelectedPassages").SetValue(form, "before");
        Call(form, "CMenuBible_AddShow_Click", form, EventArgs.Empty);
        Assert.Single(_told);
        Assert.Equal("before", Get<string>(form, "HB_CurSelectedPassages"));
    });

    // ---- the list window ----

    private static readonly string[] OnTheTrash = ["RestoreBtn", "DeletePermanentlyBtn", "EmptyTrashBtn"];

    public static TheoryData<string, UsageMode, LicenceGateKind> ListActions()
    {
        var rows = new TheoryData<string, UsageMode, LicenceGateKind>();
        foreach (string button in (string[])["AddBtn", "DelBtn", "RenameBtn", "SaveAsBtn", "SaveToBtn", "SaveTemplateBtn", .. OnTheTrash])
            foreach (var mode in new[] { UsageMode.Worship, UsageMode.PraiseBook })
                foreach (var kind in new[] { LicenceGateKind.Grace, LicenceGateKind.Locked }) rows.Add(button, mode, kind);
        return rows;
    }

    // Refused is what writes a service order; praise books and a template of a list are free. An action that is let through
    // ends at its own first step here: the other tab is open (for "new" its window is closed at once).
    [Theory]
    [MemberData(nameof(ListActions))]
    public void TheListWindowRefusesOnlyWhatWritesAnOrder(string button, UsageMode mode, LicenceGateKind kind) => MonitorPresentationTests.RunOnSta(() =>
    {
        bool refused = button != "SaveTemplateBtn" && (button == "SaveToBtn" ? mode == UsageMode.PraiseBook : mode == UsageMode.Worship);
        Set(kind);
        Gf.OpenLists.Mode = mode;
        using var window = new FrmManageItemLists();
        if (!OnTheTrash.Contains(button)) Get<TabControl>(window, "MainTabControl").SelectedTab = Get<TabPage>(window, "TrashTab");
        int height = window.ClientSize.Height, opened = 0;
        using var closer = new Timer { Interval = 20 };
        closer.Tick += (_, _) => { foreach (var asked in Application.OpenForms.OfType<FrmUpdateFileName>().ToList()) { opened++; asked.Close(); } };
        closer.Start();
        Call(window, button + "_Click", window, EventArgs.Empty);
        closer.Stop();

        Assert.Equal(refused ? 1 : 0, _told.Count);
        Assert.Equal(button == "AddBtn" && !refused, opened > 0);
        var label = window.Controls.Find("licenceRefusal", true).SingleOrDefault();
        Assert.Equal(refused, label != null);
        if (label == null) return;
        // The sentence is in the window itself, below everything else, and leaves after the banner's time.
        Assert.Equal(LicenceText.Refusal(FrmMain.Licence.Gate, LicenceAction.EditLists), label.Text);
        AssertNotCut(window, label);
        Assert.True(window.ClientSize.Height > height && label.Top >= window.Controls.Cast<Control>().Where(c => c != label).Max(c => c.Bottom));
        Assert.Contains(window.Controls.Cast<Control>(), c => c == label);
        var timer = Get<Timer>(window, "licenceRefusalTimer");
        Assert.True(timer.Enabled);
        Assert.Equal(FrmMain.LicenceRefusalTime, timer.Interval);
        int grown = window.ClientSize.Height;
        Call(window, button + "_Click", window, EventArgs.Empty); // (a second refusal: the same place)
        Assert.Equal(grown, window.ClientSize.Height);
        Tick(timer);
        Assert.Equal(("", false), (label.Text, timer.Enabled));
    });

    // A template is a new file: no list changes.
    [Theory]
    [InlineData(LicenceGateKind.Grace)]
    [InlineData(LicenceGateKind.Locked)]
    public void TheListWindowSavesATemplateInEveryState(LicenceGateKind kind) => MonitorPresentationTests.RunOnSta(() =>
    {
        var folder = Directory.CreateTempSubdirectory();
        var (lists, templates, open) = (Gf.Paths.WorshipDir, Gf.Paths.WorshipTemplatesDir, Gf.OpenLists.WorshipList);
        try
        {
            Gf.Paths.WorshipDir = Path.Combine(folder.FullName, "lists") + Path.DirectorySeparatorChar;
            Gf.Paths.WorshipTemplatesDir = folder.CreateSubdirectory("templates").FullName + Path.DirectorySeparatorChar;
            string list = Path.Combine(folder.CreateSubdirectory("lists").FullName, "sunday.json");
            File.WriteAllText(list, "the list");
            Set(kind);
            Gf.OpenLists.Mode = UsageMode.Worship;
            using var window = new FrmManageItemLists();
            Call(window, "FrmManageItemLists_Load", window, EventArgs.Empty);
            var items = Get<ListView>(window, "ItemList");
            _ = items.Handle;
            items.Items[0].Selected = true;

            Call(window, "SaveTemplateBtn_Click", window, EventArgs.Empty);

            Assert.Empty(_told);
            Assert.Equal("the list", File.ReadAllText(Path.Combine(Gf.Paths.WorshipTemplatesDir, "sunday.est")));
            Assert.Equal("the list", File.ReadAllText(list));
        }
        finally
        {
            (Gf.Paths.WorshipDir, Gf.Paths.WorshipTemplatesDir, Gf.OpenLists.WorshipList) = (lists, templates, open);
            folder.Delete(recursive: true);
        }
    });

    // The name comes from a file dialog, so it can be a service order: a list document without rows would take its place.
    [Theory]
    [InlineData(LicenceGateKind.Grace, "x.json", false)]
    [InlineData(LicenceGateKind.Grace, "x.esw", false)]
    [InlineData(LicenceGateKind.Grace, "x.esp", false)]
    [InlineData(LicenceGateKind.Grace, "x.est.json", false)]
    [InlineData(LicenceGateKind.Grace, "x", false)]
    [InlineData(LicenceGateKind.Grace, "x.est", true)]
    [InlineData(LicenceGateKind.Grace, "x.EST", true)]
    [InlineData(LicenceGateKind.Locked, "x.json", false)]
    [InlineData(LicenceGateKind.Locked, "x.est", true)]
    [InlineData(LicenceGateKind.Off, "x.json", true)]
    [InlineData(LicenceGateKind.Valid, "x.json", true)]
    public void ATemplateReplacesNoServiceOrderWhileEditsAreRefused(LicenceGateKind kind, string name, bool saved) => MonitorPresentationTests.RunOnSta(() =>
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(folder.FullName, name);
            using var list = new ListView();
            list.Items.Add(new ListViewItem(["Song one", "D1", "", "", "", "", "", ""]));
            string order = Path.Combine(folder.FullName, "order.json");
            Assert.True(gfFileHelpers.SaveIndexFile(order, list, UsageMode.Worship, SaveAllItems: true, "", ""));
            string before = File.ReadAllText(order);
            Assert.Contains("Song one", before);
            File.Move(order, path);
            Set(kind);

            if (FrmMain.Licence.AllowsTemplateFile(path)) gfFileHelpers.SaveIndexFile(path, list, UsageMode.Worship, SaveAllItems: false, "", ""); // (as the two saves do)

            Assert.Equal(saved, File.ReadAllText(path) != before);
            Assert.Equal(saved ? [] : [LicenceText.Refusal(FrmMain.Licence.Gate, LicenceAction.EditLists)], _told);
        }
        finally { folder.Delete(recursive: true); }
    });

    [Theory]
    [InlineData(LicenceGateKind.Off)]
    [InlineData(LicenceGateKind.Valid)]
    [InlineData(LicenceGateKind.Warning)]
    public void WhileEditsAreAllowedTheNameOfATemplateIsNotLookedAt(LicenceGateKind kind)
    {
        Set(kind);
        Assert.True(FrmMain.Licence.AllowsTemplateFile(null)); // (looked at, it would throw)
        Assert.Empty(_told);
    }

    // ---- the format panels ----

    // Off with the edits, but for the button that saves a template. What the item allows comes back with the licence.
    [Theory]
    [InlineData(LicenceGateKind.Grace)]
    [InlineData(LicenceGateKind.Locked)]
    public void TheFormatPanelsKeepOnlyTheSaveOfATemplate(LicenceGateKind kind) => MonitorPresentationTests.RunOnSta(() =>
    {
        bool useDefault = Gf.PreviewItem.UseDefaultFormat;
        try
        {
            using var form = Bare<FrmMain>();
            Control Part(string name) => Get<Control>(form, name);
            string[] look = ["DefgroupBox1", "DefgroupBox2", "DefgroupBox3", "DefApplyDefaultsBtn"];
            string[] own = ["IndgroupBox1", "IndgroupBox2", "IndgroupBox3", "IndgroupBox4"];
            Part("DefPanel").Controls.AddRange([.. look.Select(Part), Part("panelDefTemplate")]);
            Part("IndPanel").Controls.AddRange([.. own.Select(Part), Part("panelIndTemplate"), Part("Ind_checkBox")]);
            foreach (string side in new[] { "Def", "Ind" })
            {
                Part($"panel{side}Template").Controls.Add(Part($"toolStrip{side}Templates"));
                Get<ToolStrip>(form, $"toolStrip{side}Templates").Items.AddRange([Get<ToolStripItem>(form, side + "_LoadTemplate"), Get<ToolStripItem>(form, side + "_SaveTemplate")]);
            }
            void Is(bool worship, bool edits, bool takes, bool hasOwn)
            {
                Assert.All(look, name => Assert.Equal(worship && edits, Part(name).Enabled));
                Assert.All(own, name => Assert.Equal(worship && edits && hasOwn, Part(name).Enabled));
                Assert.Equal(worship && edits && takes, Part("Ind_checkBox").Enabled);
                bool Button(string name) => Get<ToolStripItem>(form, name).Enabled;
                Assert.Equal((worship && edits, worship), (Button("Def_LoadTemplate"), Button("Def_SaveTemplate")));
                Assert.Equal((worship && edits && hasOwn, worship && hasOwn), (Button("Ind_LoadTemplate"), Button("Ind_SaveTemplate")));
            }

            Set(LicenceGateKind.Valid);
            Call(form, "AllowIndividualFormat", true, true);
            Call(form, "EnableFormatPanels", true);
            Is(worship: true, edits: true, takes: true, hasOwn: true);
            Set(kind);
            Call(form, "EnableFormatPanels", true);
            Is(worship: true, edits: false, takes: true, hasOwn: true);
            Call(form, "AllowIndividualFormat", true, true); // (the next item is picked)
            Is(worship: true, edits: false, takes: true, hasOwn: true);
            Call(form, "EnableFormatPanels", false); // (the praise book mode)
            Is(worship: false, edits: false, takes: true, hasOwn: true);
            Set(LicenceGateKind.Valid);
            Call(form, "EnableFormatPanels", true);
            Is(worship: true, edits: true, takes: true, hasOwn: true);
            Call(form, "AllowIndividualFormat", true, false);
            Is(worship: true, edits: true, takes: true, hasOwn: false);
            Call(form, "AllowIndividualFormat", false, false);
            Is(worship: true, edits: true, takes: false, hasOwn: false);
        }
        finally { Gf.PreviewItem.UseDefaultFormat = useDefault; }
    });

    private static void AssertNotCut(Form window, Control label)
    {
        int height = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width - label.Padding.Horizontal, 0), TextFormatFlags.WordBreak).Height;
        Assert.True(height <= label.Height && label.Bottom <= window.ClientSize.Height, $"the sentence is cut: {label.Bounds} in {window.ClientSize}, text {height}");
    }

    // The longest sentence, after a short one: the window grows again.
    [Fact]
    public void TheListWindowShowsALongRefusalInFull() => MonitorPresentationTests.RunOnSta(() =>
    {
        Gf.OpenLists.Mode = UsageMode.Worship;
        using var window = new FrmManageItemLists();
        Set(LicenceGateKind.Grace);
        Call(window, "DelBtn_Click", window, EventArgs.Empty);
        FrmMain.LicenceSession = LicenceSession.Fixed(LicenceGate.Of(new LicenceCheckResult(LicenceCheckKind.Locked) { ClockSetBack = true }));
        Call(window, "DelBtn_Click", window, EventArgs.Empty);
        var label = Assert.Single(window.Controls.Find("licenceRefusal", true));
        Assert.Equal(LicenceText.Get("Licence", "Refuse_Locked_Clock"), label.Text);
        AssertNotCut(window, label);
    });

    // ---- the banner ----

    private static void Tick(Timer timer) => typeof(Timer).GetMethod("OnTick", All)!.Invoke(timer, [EventArgs.Empty]);

    private static void Raise(Control control, string name) => typeof(Form).GetMethod(name, All)!.Invoke(control, [EventArgs.Empty]);

    [Fact]
    public void TheBannerShowsTheStateFromTheStartAndARefusalForItsTime() => MonitorPresentationTests.RunOnSta(() =>
    {
        Set(LicenceGateKind.Grace);
        using var form = Bare<FrmMain>();
        form.Controls.Add(Get<MenuStrip>(form, "menuStripMain"));
        // The Visible of a control on a form that is not shown is always false: its own flag is read.
        bool Shown() => Get<Panel>(form, "_licenceBanner") is { } banner && (bool)typeof(Control).GetMethod("GetState", All)!.Invoke(banner, [Enum.ToObject(typeof(Control).GetMethod("GetState", All)!.GetParameters()[0].ParameterType, 2)])!;
        string Text() => Get<Label>(form, "_licenceBannerText").Text;
        Call(form, "WatchLicence");
        try
        {
            Assert.False(Shown());
            Raise(form, "OnShown");
            Application.RaiseIdle(EventArgs.Empty); // the first paint is done
            string state = LicenceText.Banner(FrmMain.Licence.Gate);
            Assert.True(Shown());
            Assert.Equal(state, Text());

            Assert.False(FrmMain.Licence.Allows(LicenceAction.EditLists));
            Assert.Equal(_told.Single(), Text());
            var timer = Get<Timer>(form, "_licenceRefusalTimer");
            Assert.Equal((true, FrmMain.LicenceRefusalTime, 10_000), (timer.Enabled, timer.Interval, FrmMain.LicenceRefusalTime));
            Tick(timer);
            Assert.Equal((true, state, false), (Shown(), Text(), timer.Enabled));

            Set(LicenceGateKind.Valid);
            form.ApplyLicence();
            Assert.False(Shown());
        }
        finally { form.Dispose(); }
    });
}
