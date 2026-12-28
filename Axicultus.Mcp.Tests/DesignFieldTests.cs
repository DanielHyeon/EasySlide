using DocumentFormat.OpenXml.Packaging;
using Xunit;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>Fields without their letters (a122, after the fifth review): PowerPoint draws the number or date all the same.</summary>
public static class FieldDrafts
{
    public static string Field(string type, string? letters = null, string lang = "ko-KR") =>
        $"<a:fld id=\"{{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}}\" type=\"{type}\"><a:rPr lang=\"{lang}\" sz=\"2400\"/>{(letters is null ? "" : $"<a:t>{letters}</a:t>")}</a:fld>";

    public static string Line(string inside) => BulletDrafts.Line(BulletDrafts.None, inside);

    /// <summary>The church's deck with these lines in the place that is named.</summary>
    public static byte[] In(byte[] church, string where, string lines) => where switch
    {
        "box" => HiddenDrafts.InTree(church, BulletDrafts.Box(lines)),
        "table" => HiddenDrafts.InTree(church, BulletDrafts.Table(lines)),
        "group" => HiddenDrafts.InTree(church, BulletDrafts.Group(BulletDrafts.Box(lines))),
        "placeholder" => HiddenDrafts.InTree(church, BulletDrafts.Box(lines, BulletDrafts.Holder("sldNum", 12))),
        "notes" => RawDrafts.Part(church, "사회자 준비", x => RawDrafts.InTree(x, BulletDrafts.Box(lines))),
        _ => DesignDecks.Edit(church, d =>
        {
            var tree = where == "layout" ? d.Slide(3).SlideLayoutPart!.SlideLayout!.CommonSlideData!.ShapeTree! : d.Master().CommonSlideData!.ShapeTree!;
            tree.Append(new P.Shape(DesignDecks.Rooted(BulletDrafts.Box(lines))));
        })
    };

    /// <summary>The drafts whose field has no letters: PowerPoint draws another number or date than for the deck.</summary>
    public static Dictionary<string, (byte[] From, byte[] Draft)> OtherFields(byte[] church)
    {
        string one = BulletDrafts.Run("하나"), two = BulletDrafts.Run("둘"), number = Field("slidenum"), date = Field("datetime1");
        (byte[], byte[]) Box(string was, string now) => (In(church, "box", was), In(church, "box", now));
        var all = new Dictionary<string, (byte[] From, byte[] Draft)>
        {
            ["new after a word"] = Box(Line(one), Line(one + number)),
            ["new in an empty line"] = Box(Line(one) + Line(""), Line(one) + Line(number)),
            ["gone"] = Box(Line(one + number), Line(one)),
            ["other type"] = Box(Line(one + number), Line(one + date)),
            ["other line"] = Box(Line(one + number) + Line(two), Line(one) + Line(two + number)),
            ["before the word"] = Box(Line(one + number), Line(number + one)),
            ["twice"] = Box(Line(one + number), Line(one + number + number)),
            ["new box"] = (church, In(church, "box", Line(number))),
            ["box gone"] = (In(church, "box", Line(date)), church),
            ["other box"] = (HiddenDrafts.InTree(church, BulletDrafts.Box(Line(one + number)) + BulletDrafts.Box(Line(two), id: 72)), HiddenDrafts.InTree(church, BulletDrafts.Box(Line(one)) + BulletDrafts.Box(Line(two + number), id: 72)))
        };
        foreach (string where in new[] { "table", "group", "layout", "master" }) all[$"new in the {where}"] = (In(church, where, Line(one)), In(church, where, Line(one + number)));
        return all;
    }
}

public sealed partial class DesignTests
{
    [Fact]
    public void AFieldWithoutLettersIsAField()
    {
        var drafts = FieldDrafts.OtherFields(original);
        drafts["new in the notes"] = (FieldDrafts.In(original, "notes", FieldDrafts.Line(BulletDrafts.Run("하나"))), FieldDrafts.In(original, "notes", FieldDrafts.Line(BulletDrafts.Run("하나") + FieldDrafts.Field("slidenum"))));
        Assert.Multiple([.. drafts.Select(kind => (Action)(() => Assert.True(Refusal(kind.Value.From, kind.Value.Draft).Contains(Rule, StringComparison.Ordinal), kind.Key)))]);
    }

    // A slide number, whatever letters the file holds for it: PowerPoint writes its own.
    [Fact]
    public void TheLettersOfASlideNumberSayNothing()
    {
        foreach (string where in new[] { "box", "table", "group", "placeholder", "layout", "master" })
        {
            byte[] With(string? letters) => FieldDrafts.In(original, where, FieldDrafts.Line(BulletDrafts.Run("하나") + FieldDrafts.Field("slidenum", letters)));
            byte[][] all = [With(null), With(""), With("3"), With("12")];
            foreach (byte[] from in all) foreach (byte[] draft in all.Where(d => d != from)) Assert.Empty(Told(from, draft));
        }
    }

    // PowerPoint draws the letters of any other field, and those of a date sometimes; what it draws of a number in the notes nobody has seen.
    [Theory]
    [InlineData("box", "footer")]
    [InlineData("box", "unknown")]
    [InlineData("box", "SLIDENUM")]
    [InlineData("box", "datetime2")]
    [InlineData("table", "unknown")]
    [InlineData("notes", "slidenum")]
    public void TheLettersOfAnyOtherFieldAreWords(string where, string type)
    {
        byte[] With(string? letters) => FieldDrafts.In(original, where, FieldDrafts.Line(BulletDrafts.Run("하나") + FieldDrafts.Field(type, letters)));
        Assert.Contains("하나3", Refusal(With(null), With("3")));
        Assert.Contains(Rule, Refusal(With("3"), With(null)));
        Assert.Contains(Rule, Refusal(With("3"), With("4")));
        Assert.Empty(Told(With(null), With("")));
        Assert.Contains($"[{type}{(type == "datetime2" ? " ko-KR" : "")} at ", Refusal(FieldDrafts.In(original, where, FieldDrafts.Line(BulletDrafts.Run("하나"))), With(null)));
    }

    // The language of a date is how it is written.
    [Theory]
    [InlineData("datetime4", true)]
    [InlineData("datetimeFigureOut", true)]
    [InlineData("slidenum", false)]
    [InlineData("footer", false)]
    public void TheLanguageOfADateStays(string type, bool stays)
    {
        byte[] With(string lang) => FieldDrafts.In(original, "box", FieldDrafts.Line(FieldDrafts.Field(type, "오늘", lang)));
        byte[] none = FieldDrafts.In(original, "box", FieldDrafts.Line(FieldDrafts.Field(type, "오늘").Replace(" lang=\"ko-KR\"", "")));
        foreach (byte[] draft in new[] { With("en-US"), none })
            if (stays) Assert.Contains($"[{type} ko-KR at 0, 2] in the deck, [{type} {(draft == none ? "in no language" : "en-US")} at 0, 2] in the draft", Refusal(With("ko-KR"), draft));
            else Assert.Empty(Told(With("ko-KR"), draft));
    }

    // It is hidden and shown as words are.
    [Fact]
    public void AFieldWithoutLettersIsHiddenAsAWordIs()
    {
        byte[] With(string hidden, string color = "") => HiddenDrafts.InTree(original, BulletDrafts.Box(FieldDrafts.Line(FieldDrafts.Field("slidenum").Replace("sz=\"2400\"/>", $"sz=\"2400\">{color}</a:rPr>"))).Replace("<p:cNvPr id=\"71\"", $"<p:cNvPr id=\"71\"{hidden}"));
        Assert.Contains("is hidden in the draft", Refusal(With(""), With(" hidden=\"1\"")));
        Assert.Contains("was hidden", Refusal(With(" hidden=\"1\""), With("")));
        Assert.Contains(Told(With(""), With("", "<a:noFill/>")), line => line.Contains("text \"[slidenum]\": letters one can see through", StringComparison.Ordinal));
    }

    // In a text that a chart's part holds as a format.
    [Fact]
    public void AFieldWithoutLettersInAChartIsRefused()
    {
        byte[] chart = HiddenDrafts.Chart(original);
        Assert.Contains(Rule, Refusal(chart, HiddenDrafts.InChart(chart, x => x.Replace("</c:chart>", $"</c:chart><c:txPr><a:bodyPr/><a:p>{FieldDrafts.Field("slidenum")}</a:p></c:txPr>"))));
        Assert.Contains(Rule, Refusal(chart, HiddenDrafts.InChart(chart, x => x.Replace("출석</a:t></a:r>", $"출석</a:t></a:r>{FieldDrafts.Field("slidenum")}"))));
    }
}

public partial class DesignPowerPointTests
{
    // Each of the refused fields is seen; and the letters in the file are not.
    [PowerPointFact]
    public void PowerPointDrawsAFieldWithoutLetters()
    {
        using var folder = new TempFolder();
        byte[] church = DesignDecks.Church(folder.File("1부.pptx"));
        static byte[] Shown(byte[] deck)
        {
            var drawn = new Dictionary<int, byte[]>();
            PptxPicturePowerPointTests.Ask(deck, drawn);
            return drawn[3];
        }
        byte[] With(string type, string? letters, string lang = "ko-KR") => FieldDrafts.In(church, "box", FieldDrafts.Line(BulletDrafts.Run("하나") + FieldDrafts.Field(type, letters, lang)));
        Assert.Multiple([
            .. FieldDrafts.OtherFields(church).Select(kind => (Action)(() => Assert.False(Shown(kind.Value.From).SequenceEqual(Shown(kind.Value.Draft)), kind.Key))),
            () => Assert.True(Shown(With("slidenum", null)).SequenceEqual(Shown(With("slidenum", "zz")))),
            () => Assert.False(Shown(With("datetime4", null)).SequenceEqual(Shown(With("datetime4", null, "en-US")))),
            .. new[] { "unknown", "footer", "SLIDENUM" }.Select(type => (Action)(() => Assert.False(Shown(With(type, null)).SequenceEqual(Shown(With(type, "zz"))), type)))]);
    }
}
