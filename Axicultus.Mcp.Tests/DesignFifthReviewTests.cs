using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>The drafts of the fifth review of WP4 (wp4-review5.txt): other numbers and letters before the paragraphs.</summary>
public static class BulletDrafts
{
    private const string Ns = "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";
    public const string No = "<a:buFont typeface=\"+mj-lt\"/><a:buAutoNum type=\"arabicPeriod\"/>", None = "<a:buNone/>", Dot = "<a:buFont typeface=\"Arial\"/><a:buChar char=\"•\"/>";
    public const string Break = "<a:br><a:rPr lang=\"ko-KR\" sz=\"1000\"/></a:br>", Empty = "<a:endParaRPr lang=\"ko-KR\" sz=\"2000\"/>";

    public static string In(string font, string sign) => $"<a:buFont typeface=\"{font}\"/><a:buChar char=\"{sign}\"/>";
    public static string Run(string text) => $"<a:r><a:rPr lang=\"ko-KR\" sz=\"2400\"/><a:t>{text}</a:t></a:r>";
    public static string Line(string bullet, string inside, int level = 0) => $"<a:p><a:pPr marL=\"900000\" indent=\"-900000\"{(level > 0 ? $" lvl=\"{level}\"" : "")}>{bullet}</a:pPr>{inside}</a:p>";

    /// <summary>A text box, or the placeholder <paramref name="holder"/> says, with these paragraphs.</summary>
    public static string Box(string lines, string holder = "", string list = "", int id = 71) => $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"새 상자 {id}\"/><p:cNvSpPr/><p:nvPr>{holder}</p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"3000000\" y=\"1800000\"/><a:ext cx=\"6000000\" cy=\"3000000\"/></a:xfrm>" +
        $"<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr/><a:lstStyle>{list}</a:lstStyle>{lines}</p:txBody></p:sp>";
    public static string Holder(string type, int index) => $"<p:ph{(type.Length > 0 ? $" type=\"{type}\"" : "")}{(index > 0 ? $" idx=\"{index}\"" : "")}/>";
    public static string Table(string lines) => "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"81\" name=\"새 표\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"3000000\" y=\"2600000\"/><a:ext cx=\"6000000\" cy=\"800000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">" +
        $"<a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"6000000\"/></a:tblGrid><a:tr h=\"800000\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/>{lines}</a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
    public static string Group(string inside) => $"<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"70\" name=\"묶음\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{inside}</p:grpSp>";

    /// <summary>A deck with these shapes on slide 3, its layout and its master (whose own placeholders go), and with these styles. The other slides are cleared.</summary>
    public static byte[] Deck(byte[] church, string slide, string layout = "", string master = "", string title = "", string body = "", string other = "", string usual = "", string box = "", string shape = "") => DesignDecks.Edit(HiddenDrafts.InTree(church, slide), d =>
    {
        void Put(P.ShapeTree tree, string shapes)
        {
            foreach (var old in tree.Elements<P.Shape>().Where(s => s.Descendants<P.PlaceholderShape>().Any()).ToList()) old.Remove();
            foreach (var one in new P.ShapeTree($"<p:spTree {Ns}>{shapes}</p:spTree>").ChildElements.ToList()) { one.Remove(); tree.Append(one); }
        }
        foreach (var other in d.PresentationPart!.SlideParts.Where(s => s != d.Slide(3))) // (their texts and tables take the same styles)
        {
            if (other.NotesSlidePart is { } notes) other.DeletePart(notes);
            other.Slide!.CommonSlideData!.ShapeTree!.RemoveAllChildren<P.Shape>();
            other.Slide!.CommonSlideData!.ShapeTree!.RemoveAllChildren<P.GraphicFrame>();
            other.Slide!.Timing = null;
        }
        Put(d.Slide(3).SlideLayoutPart!.SlideLayout!.CommonSlideData!.ShapeTree!, layout);
        Put(d.Master().CommonSlideData!.ShapeTree!, master);
        var styles = d.Master().TextStyles ??= new();
        styles.TitleStyle = new P.TitleStyle($"<p:titleStyle {Ns}>{title}</p:titleStyle>");
        styles.BodyStyle = new P.BodyStyle($"<p:bodyStyle {Ns}>{body}</p:bodyStyle>");
        styles.OtherStyle = new P.OtherStyle($"<p:otherStyle {Ns}>{other}</p:otherStyle>");
        d.PresentationPart!.Presentation!.DefaultTextStyle = new P.DefaultTextStyle($"<p:defaultTextStyle {Ns}>{usual}</p:defaultTextStyle>");
        if (box.Length + shape.Length == 0) return;
        var theme = d.Master().SlideMasterPart!.ThemePart!.Theme!;
        theme.RemoveAllChildren<A.ObjectDefaults>();
        theme.InsertAfter(new A.ObjectDefaults($"<a:objectDefaults {Ns}><a:spDef><a:spPr/><a:bodyPr/><a:lstStyle>{shape}</a:lstStyle></a:spDef><a:txDef><a:spPr/><a:bodyPr/><a:lstStyle>{box}</a:lstStyle></a:txDef></a:objectDefaults>"), theme.ThemeElements);
    });

    /// <summary>What a style says at one level.</summary>
    public static string Level(string bullet, int level = 1) => $"<a:lvl{level}pPr>{bullet}</a:lvl{level}pPr>";

    /// <summary>The drafts PowerPoint draws with another number or letter, by the reviewer's names.</summary>
    public static Dictionary<string, (byte[] From, byte[] Draft)> OtherBullets(byte[] church)
    {
        var all = new Dictionary<string, (byte[], byte[])>();
        const string wingdings = "<a:buFont typeface=\"Wingdings\"/>", bare = "<a:buChar char=\"n\"/>";
        string word = In("맑은 고딕", "아멘");
        byte[] On(string shape) => HiddenDrafts.InTree(church, shape);
        foreach (var (name, inside) in new[] { ("E1", Empty), ("E2", Break) })
        {
            byte[] List(string between) => On(Box(string.Join(Line(between, inside), new[] { "믿음", "소망", "사랑" }.Select(t => Line(No, Run(t))))));
            all[name + "a"] = (List(No), List(None));
            all[name + "b"] = (List(None), List(No));
        }
        byte[] Cell(string style) => Deck(church, Table($"<a:p>{Run("칸글")}</a:p>"), other: Level(style));
        all["T1"] = (Cell(None), Cell(word));
        all["E3"] = (Cell(None), Cell(No.Replace("Period\"", "Period\" startAt=\"7\"")));
        foreach (string type in new[] { "pic", "tbl" })
        {
            byte[] Of(string style) => Deck(church, Box($"<a:p>{Run("글자")}</a:p>", Holder(type, 15)), Box("<a:p/>", Holder(type, 15)), body: Level(style));
            all["T8" + type] = (Of(None), Of(word));
        }
        byte[] Lines(string bullet, string inside) => On(Box(Line(None, Run("첫째")) + Line(bullet, inside) + Line(None, Run("끝"))));
        all["T9"] = (Lines(None, Break), Lines(word, Break));
        const string field = "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr lang=\"en-US\" sz=\"2400\"/><a:t></a:t></a:fld>";
        all["a field without text"] = (Lines(None, field), Lines(word, field));
        all["a field that holds nothing"] = (Lines(None, field.Replace("<a:t></a:t>", "")), Lines(word, field.Replace("<a:t></a:t>", "")));
        foreach (string type in new[] { "pic", "tbl", "chart", "dgm", "media", "clipArt", "sldNum", "ftr", "dt" })
        {
            byte[] Of(string bullet, string master = "") => Deck(church, Box(Line(bullet, Run("글자")), Holder(type, 15)), Box("<a:p/>", Holder(type, 15)), master, other: Level(wingdings));
            all["H-" + type] = (Of(None), Of(bare));
            if (type is "sldNum" or "ftr" or "dt") all["E4" + type] = (Of(None, Box("<a:p/>", Holder(type, 4))), Of(bare, Box("<a:p/>", Holder(type, 4))));
        }
        byte[] Three(string font, params string[] signs) => On(Box(string.Concat(new[] { "믿음", "소망", "사랑" }.Zip(signs, (text, sign) => Line(In(font, sign), Run(text))))));
        all["E5"] = (Three("Arial", "•", "•", "•"), Three("Symbol", "\uF031", "\uF032", "\uF033"));
        all["K1"] = (Three("Wingdings", "\uF081", "\uF082", "\uF083"), Three("Wingdings", "\uF083", "\uF081", "\uF082"));
        return all;
    }
}

public partial class DesignTests
{
    private const string OtherNumbers = "holds the same letters, but not the same numbers, bullets and levels", OtherLetters = "holds the same letters, but not the same bullets of letters or digits";

    [Theory]
    [InlineData("E1a", "[line 2: 1. (arabicPeriod), level 1][line 4: 1. (arabicPeriod), level 1] in the deck, [line 2: no bullet, level 1][line 4: no bullet, level 1] in the draft")]
    [InlineData("E1b", OtherNumbers)]
    [InlineData("E2a", OtherNumbers)]
    [InlineData("E2b", OtherNumbers)]
    [InlineData("T1", "none in the deck, [bullet \"아멘\" (U+C544 U+BA58) in line 1] in the draft")]
    [InlineData("E3", "none in the deck, [line 1: 7. (arabicPeriod), level 1] in the draft")]
    [InlineData("T8pic", OtherLetters)]
    [InlineData("T8tbl", OtherLetters)]
    [InlineData("T9", "[bullet \"아멘\" (U+C544 U+BA58) in line 2]")]
    [InlineData("a field without text", "[bullet \"아멘\" (U+C544 U+BA58) in line 2]")] // (the mutation nothing noticed)
    [InlineData("a field that holds nothing", "[bullet \"아멘\" (U+C544 U+BA58) in line 2]")]
    [InlineData("H-pic", "[bullet \"n\" (U+006E) in line 1]")]
    [InlineData("H-tbl", OtherLetters)]
    [InlineData("H-chart", OtherLetters)]
    [InlineData("H-dgm", OtherLetters)]
    [InlineData("H-media", OtherLetters)]
    [InlineData("H-clipArt", OtherLetters)]
    [InlineData("H-sldNum", OtherLetters)]
    [InlineData("H-ftr", OtherLetters)]
    [InlineData("H-dt", OtherLetters)]
    [InlineData("E4sldNum", OtherLetters)]
    [InlineData("E4ftr", OtherLetters)]
    [InlineData("E4dt", OtherLetters)]
    [InlineData("E5", "[bullet U+F031 of Symbol in line 1][bullet U+F032 of Symbol in line 2]")]
    [InlineData("K1", "[bullet U+F081 of Wingdings in line 1]")]
    public void AnotherNumberOrLetterBeforeAParagraphIsRefused(string name, string said)
    {
        var (from, draft) = BulletDrafts.OtherBullets(original)[name];
        string message = Refusal(from, draft);
        Assert.Contains(said, message);
        Assert.Contains(Rule, message);
        Assert.Contains(Rule, Refusal(draft, from));
        Assert.Empty(Told(from, DesignDecks.Redesigned(from)));
        Assert.Empty(Told(draft, DesignDecks.Redesigned(draft)));
    }

    private byte[] Listed(params string[] lines) => HiddenDrafts.InTree(original, BulletDrafts.Box(string.Concat(lines)));

    // In a text with a number every paragraph's bullet and level counts, before and after; its colour, size and font do not.
    [Fact]
    public void InANumberedTextEveryBulletAndLevelStays()
    {
        const string no = BulletDrafts.No, none = BulletDrafts.None, dot = BulletDrafts.Dot;
        static string L(string bullet, string text, int level = 0) => BulletDrafts.Line(bullet, text.Length > 0 ? BulletDrafts.Run(text) : BulletDrafts.Empty, level);
        byte[] list = Listed(L(no, "하나"), L(none, ""), L(dot, "둘"), L(no, "셋"));
        foreach (byte[] draft in new[]
        {
            Listed(L(no, "하나"), L(none, "", 1), L(dot, "둘"), L(no, "셋")),                                                       // the level of the empty line
            Listed(L(no, "하나"), L(none, ""), L(dot, "둘", 1), L(no, "셋")),
            Listed(L(no, "하나"), L(dot, ""), L(dot, "둘"), L(no, "셋")),
            Listed(L(no, "하나"), L(none, ""), L(dot.Replace('•', '–'), "둘"), L(no, "셋")),
            Listed(L(no, "하나"), L(none, ""), L(dot, "둘"), L(no.Replace("arabicPeriod", "romanUcPeriod"), "셋")),
            Listed(L(no, "하나"), L(none, ""), L(dot, "둘"), L(no.Replace("Period\"", "Period\" startAt=\"2\""), "셋")),
            Listed(L(dot, "하나"), L(none, ""), L(dot, "둘"), L(dot, "셋")),                                                         // no number any more
            Listed(L(none, "하나"), L(no, ""), L(none, "둘"), L(none, "셋"))
        })
        {
            Assert.Contains(OtherNumbers, Refusal(list, draft));
            Assert.Contains(OtherNumbers, Refusal(draft, list));
        }
        Assert.Empty(Told(list, Listed(L("<a:buClr><a:srgbClr val=\"FF0000\"/></a:buClr>" + no.Replace("+mj-lt", "Arial").Replace("Period\"", "Period\" startAt=\"1\""), "하나"), L(none, ""), L(dot, "둘"), L(no, "셋"))));
        // a heading without a number before the list
        byte[] Headed(string between) => Listed(L(none, "제목"), L(no, "하나"), L(between, ""), L(no, "둘"));
        Assert.Contains("[line 3: 1. (arabicPeriod), level 1] in the deck, [line 3: no bullet, level 1] in the draft", Refusal(Headed(no), Headed(none)));
        // the numbers of one box are nothing to another
        byte[] Two(string bullet) => HiddenDrafts.InTree(original, BulletDrafts.Box(L(no, "하나")) + BulletDrafts.Box(L(bullet, "둘"), id: 72));
        Assert.Equal(["[3] bullet or number '• (U+2022)': gone from a paragraph"], Told(Two(dot), Two(none)));
        // of many lines the first few are named
        byte[] Many(string bullet) => Listed([.. Enumerable.Range(1, 6).Select(n => L(bullet, $"줄{n}"))]);
        Assert.Contains("[line 3: 1. (arabicPeriod), level 1] and 3 more in the deck, none in the draft", Refusal(Many(no), Many(none)));
    }

    // Without a number an empty paragraph draws nothing, so its bullet is told; a box that draws nothing at all may come and go as before.
    [Fact]
    public void TheBulletOfAnEmptyParagraphIsTold()
    {
        static string L(string bullet, string inside) => BulletDrafts.Line(bullet, inside);
        byte[] With(string bullet, string inside) => Listed(L(BulletDrafts.None, BulletDrafts.Run("하나")), L(bullet, inside));
        string word = BulletDrafts.In("맑은 고딕", "아멘");
        foreach (string inside in new[] { "", BulletDrafts.Empty, BulletDrafts.Run("") })
        {
            Assert.Equal(["[3] bullet or number '아멘 (U+C544 U+BA58)': new, the paragraph had none"], Told(With(BulletDrafts.None, inside), With(word, inside)));
            Assert.Equal(["[3] bullet or number '아멘 (U+C544 U+BA58)': gone from a paragraph"], Told(With(word, inside), With(BulletDrafts.None, inside)));
        }
        foreach (string inside in new[] { BulletDrafts.Break, BulletDrafts.Run(" ") }) Assert.Contains(OtherLetters, Refusal(With(BulletDrafts.None, inside), With(word, inside)));
        byte[] blank = Listed(L(BulletDrafts.No, BulletDrafts.Empty), L(word, ""));
        Assert.DoesNotContain(Told(original, blank), line => line.Contains("bullet", StringComparison.Ordinal));
    }

    // Where a bullet and its font come from, as measured in PowerPoint: each source speaks at a level of its own, and only what a carrier takes says anything.
    private static readonly string[] Sources = ["own", "layout", "master", "title", "body", "other", "default"];

    [Theory]
    [InlineData("box", "own default")]
    [InlineData("grouped", "own default")]
    [InlineData("table", "other")]
    [InlineData("title 0: title 0", "own layout master title")]
    [InlineData("ctrTitle 0: ctrTitle 0", "own layout master title")]
    [InlineData("subTitle 7: subTitle 7", "own layout master body")]
    [InlineData("body 7: body 7", "own layout master body")]
    [InlineData(" 7: 7", "own layout master body")]
    [InlineData("pic 7: pic 7", "own layout master body")]
    [InlineData("tbl 7: tbl 7", "own layout master body")]
    [InlineData("chart 7: chart 7", "own layout master body")]
    [InlineData("body 7: title 7", "own layout master title")]  // the layout's type decides
    [InlineData("body 7: body 8", "own body")]                  // the layout has none of its number: not the master's either
    [InlineData("title 0: ", "own title")]
    [InlineData("pic 7: ", "own body")]
    [InlineData("dt 7: ", "own default")]
    [InlineData("sldNum 7: ", "own default")]
    [InlineData("ftr 7: ", "own default")]
    [InlineData("dt 7: dt 7", "own layout master default")]
    [InlineData("ftr 7: ftr 7", "own layout master default")]
    [InlineData("sldNum 7: sldNum 7", "own layout master default")]
    [InlineData("body 7: dt 7", "own layout master default")]
    [InlineData("dt 7: title 7", "own layout master title")]
    [InlineData("dt 7: dt 8", "own default")]                   // (by the number alone, also for these)
    [InlineData("title 7: title 0", "own title")]
    [InlineData("dgm 7: dgm 7", "own layout master body")]
    [InlineData("media 7: media 7", "own layout master body")]
    [InlineData("clipArt 7: clipArt 7", "own layout master body")]
    public void ABulletComesFromWherePowerPointTakesIt(string carrier, string takes)
    {
        const string sign = "<a:buFont typeface=\"Wingdings\"/>", text = "<a:buFont typeface=\"Arial\"/>";
        string[] parts = carrier.Split(": ");
        static string Named(string s) => s.Trim().Split(' ') is [var type, var index] ? BulletDrafts.Holder(type, int.Parse(index, System.Globalization.CultureInfo.InvariantCulture)) : BulletDrafts.Holder("", int.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
        byte[] With(string changed, string usual, string now, string own)
        {
            string Of(string source) => BulletDrafts.Level(source == changed ? now : usual, Array.IndexOf(Sources, source) + 1);
            string lines = string.Concat(Sources.Select((s, i) => BulletDrafts.Line(own, BulletDrafts.Run(s), i)));
            string slide = carrier switch
            {
                "box" => BulletDrafts.Box(lines, list: Of("own")),
                "grouped" => BulletDrafts.Group(BulletDrafts.Box(lines, list: Of("own"))),
                "table" => BulletDrafts.Table(lines),
                _ => BulletDrafts.Box(lines, Named(parts[0]), Of("own"))
            };
            string layout = parts.Length > 1 && parts[1].Length > 0 ? BulletDrafts.Box("<a:p/>", Named(parts[1]), Of("layout"), 91) : "";
            string master = string.Concat(new[] { "title", "body", "dt", "ftr", "sldNum" }.Select((t, i) => BulletDrafts.Box("<a:p/>", BulletDrafts.Holder(t, i), Of("master"), 92 + i)));
            return BulletDrafts.Deck(original, slide, layout, master, Of("title"), Of("body"), Of("other"), Of("default"));
        }
        foreach (string source in Sources)
        {
            // a letter, and a font that makes a sign of a letter
            foreach (var (from, draft, said) in new[] { (With("", BulletDrafts.None, "", ""), With(source, BulletDrafts.None, BulletDrafts.In("Arial", "가"), ""), "[bullet \"가\" (U+AC00) in line"), (With("", text, "", "<a:buChar char=\"n\"/>"), With(source, text, sign, "<a:buChar char=\"n\"/>"), "[bullet \"n\" (U+006E) in line") })
                if (takes.Split(' ').Contains(source)) Assert.Contains(said, Refusal(from, draft));
                else if (!from.SequenceEqual(draft)) Assert.Empty(Told(from, draft)); // (the same: nothing of the deck says it)
        }
    }

    // The words that stand on the layout and the master take theirs from the same styles.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWordOnTheLayoutOrMasterTakesTheBulletOfTheStyles(bool layout)
    {
        byte[] With(string bullet)
        {
            string words = BulletDrafts.Box(BulletDrafts.Line("", BulletDrafts.Run("아래글")), id: 91);
            return BulletDrafts.Deck(original, BulletDrafts.Box("<a:p/>"), layout ? words : "", layout ? "" : words, usual: BulletDrafts.Level(bullet));
        }
        Assert.Contains(Told(With(BulletDrafts.None), With(BulletDrafts.Dot)), line => line.EndsWith($"bullets changed: {(layout ? "2 in the layout (text \"산소망 예배\"" : "1 in the master (text \"아래글\"")}: none before, '• (U+2022)' now)", StringComparison.Ordinal));
        foreach (string bullet in new[] { BulletDrafts.No, BulletDrafts.In("Arial", "가") }) Assert.Contains(layout ? "산소망 예배" : "아래글", Refusal(With(BulletDrafts.None), With(bullet)));
    }

    // A chart and a SmartArt take bullets from none of them.
    [Fact]
    public void AChartAndASmartArtTakeNoBulletFromTheMaster()
    {
        foreach (byte[] deck in new[] { HiddenDrafts.Chart(original), DesignTricks.SmartArt(original, "원래 글") })
        {
            byte[] With(string style) => BulletDrafts.Deck(deck, BulletDrafts.Box("<a:p/>"), title: style, body: style, other: style);
            Assert.DoesNotContain(Told(With(BulletDrafts.Level(BulletDrafts.None)), With(BulletDrafts.Level(BulletDrafts.In("Arial", "가")))), line => line.Contains("가", StringComparison.Ordinal));
        }
    }

    // What this server does not read may not change: the theme's object defaults, and what the notes may take.
    [Fact]
    public void AStyleNobodyReadsKeepsItsBullets()
    {
        string first = BulletDrafts.Level(BulletDrafts.None), other = BulletDrafts.Level(BulletDrafts.Dot);
        byte[] Theme(string box, string shape) => BulletDrafts.Deck(original, BulletDrafts.Box("<a:p/>"), box: box, shape: shape);
        foreach (byte[] draft in new[] { Theme(other, first), Theme(first, other), Theme(BulletDrafts.Level(BulletDrafts.None, 2), first) })
            Assert.StartsWith("The object defaults of the theme (of the master of slide 1) say something else about bullets", Refusal(Theme(first, first), draft));
        Assert.Empty(Told(Theme(first, first), Theme(first.Replace("pPr>", "pPr marL=\"5\">").Replace("</a:lvl1pPr marL=\"5\">", "</a:lvl1pPr>"), first)));

        byte[] Notes(string style, string holder, uint shape = 1, bool words = true, string type = "body", string bullet = "") => DesignDecks.Edit(words ? original : RawDrafts.Part(original, "사회자 준비", x => x.Replace("사회자 준비", "")), d =>
        {
            foreach (var notes in d.PresentationPart!.SlideParts.Select(s => s.NotesSlidePart).OfType<NotesSlidePart>())
            {
                var master = notes.NotesMasterPart!.NotesMaster!;
                master.NotesStyle = new P.NotesStyle($"<p:notesStyle {Main}>{style}</p:notesStyle>");
                foreach (var old in master.Descendants<P.Shape>().ToList()) old.Remove();
                master.CommonSlideData!.ShapeTree!.Append(new P.Shape(DesignDecks.Rooted(BulletDrafts.Box("<a:p/>", BulletDrafts.Holder(type, 1), holder))));
                if (notes.NotesSlide!.Descendants<P.Shape>().LastOrDefault() is not { } text) continue;
                text.NonVisualShapeProperties!.ApplicationNonVisualDrawingProperties!.PlaceholderShape = new P.PlaceholderShape { Type = P.PlaceholderValues.Body, Index = shape };
                if (bullet.Length > 0) text.Descendants<A.Paragraph>().First().ParagraphProperties = new A.ParagraphProperties($"<a:pPr {Main}>{bullet}</a:pPr>");
            }
        });
        foreach (byte[] draft in new[] { Notes(other, first), Notes(first, other), Notes(first, first, shape: 77), Notes(first, first, type: "hdr") }) Assert.Contains("The styles of the notes master or the default text style", Refusal(Notes(first, first), draft));
        byte[] Usual(string style) => DesignDecks.Edit(original, d => d.PresentationPart!.Presentation!.DefaultTextStyle = new P.DefaultTextStyle($"<p:defaultTextStyle {Main}>{style}</p:defaultTextStyle>"));
        Assert.Contains("The styles of the notes master or the default text style", Refusal(Usual(BulletDrafts.Level(BulletDrafts.None, 9)), Usual(BulletDrafts.Level(BulletDrafts.Dot, 9))));
        foreach (var (style, holder) in new[] { (BulletDrafts.Level(BulletDrafts.No), ""), ("", BulletDrafts.Level(BulletDrafts.No)) }) // a number that is inherited there is one
            Assert.Contains("[line 1: 1. (arabicPeriod), level 1]", Refusal(Notes(style, holder, bullet: BulletDrafts.None), Notes(style, holder)));
        Assert.Empty(Told(Notes(first, first, words: false), Notes(other, first, words: false)));
        Assert.Empty(Told(Notes("", ""), Notes("<a:lvl1pPr marL=\"5\"/>", "")));
    }

    private const string Main = "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";

    // A sign is told with its code, for a private-use character cannot be seen. One that shows a number or letter is a word, in every spelling.
    [Theory]
    [InlineData("Wingdings", "l", "l (U+006C, Wingdings)")]   // K2: a circle in place of a dot
    [InlineData("Wingdings", "\uF0A7", "\uF0A7 (U+F0A7, Wingdings)")]
    [InlineData("wingdings", "ü", "ü (U+00FC, Wingdings)")]
    [InlineData("Wingdings 2", "h", "h (U+0068, Wingdings 2)")]
    [InlineData("Wingdings 3", "7", "7 (U+0037, Wingdings 3)")]
    [InlineData("Webdings", "a", "a (U+0061, Webdings)")]
    [InlineData("Symbol", "·", "· (U+00B7, Symbol)")]
    [InlineData("Symbol", "\uF0DE", "\uF0DE (U+F0DE, Symbol)")]
    [InlineData("Arial", "■", null)]
    public void ASignIsToldWithItsCode(string font, string sign, string? said)
    {
        byte[] dots = Listed(BulletDrafts.Line(BulletDrafts.Dot, BulletDrafts.Run("하나"))), signs = Listed(BulletDrafts.Line(BulletDrafts.In(font, sign), BulletDrafts.Run("하나")));
        Assert.Equal([said is null ? "[3] bullet or number '• (U+2022)': '■ (U+25A0)' now" : $"[3] bullets changed: 1 (text \"하나\": '• (U+2022)' before, '{said}' now)"], Told(dots, signs));
    }

    [Theory]
    [InlineData("Wingdings", 0x80, 0x95)]
    [InlineData("Wingdings", 0x6A, 0x6B)]
    [InlineData("Wingdings", 0x5C, 0x5C)]
    [InlineData("Wingdings 2", 0x69, 0x7E)]
    [InlineData("Wingdings 2", 0x59, 0x5C)]
    [InlineData("Wingdings 2", 0x84, 0x84)]
    [InlineData("Webdings", 0x3E, 0x3E)]
    [InlineData("Webdings", 0x69, 0x69)]
    [InlineData("Webdings", 0xA6, 0xA6)]
    [InlineData("Webdings", 0xE8, 0xE8)]
    [InlineData("Symbol", 0x30, 0x39)]
    [InlineData("Symbol", 0x41, 0x5A)]
    [InlineData("Symbol", 0x61, 0x7A)]
    [InlineData("Symbol", 0xA1, 0xA1)]
    public void ASignThatShowsANumberOrLetterIsAWord(string font, int first, int last)
    {
        const string latin = "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F\u0090‘’“”•–—˜™š›œ\u009DžŸ";
        string Lines(Func<int, string> bullet) => string.Concat(Enumerable.Range(first, last - first + 1).Select(n => BulletDrafts.Line(bullet(n), BulletDrafts.Run($"{n}"))));
        byte[] dots = Listed(Lines(_ => BulletDrafts.Dot)), hidden = Listed(Lines(n => BulletDrafts.In(font, $"{(char)(0xF000 + n)}"))), plain = Listed(Lines(n => BulletDrafts.In(font, n is >= 0x80 and < 0xA0 ? $"{latin[n - 0x80]}" : $"&#{n};")));
        foreach (byte[] draft in new[] { hidden, plain })
        {
            string message = Refusal(dots, draft);
            Assert.Contains($"[bullet U+{0xF000 + first:X4} of {font} in line 1]", message);
            if (last > first + 2) Assert.Contains($" and {last - first - 2} more in the draft", message); // (every one of them)
        }
        Assert.DoesNotContain(Told(hidden, plain), line => line.Contains("REFUSED", StringComparison.Ordinal)); // the same picture
    }

    // The neighbours of the numbers are signs.
    [Theory]
    [InlineData("Wingdings", 0x7E, 0x96)]
    [InlineData("Wingdings 2", 0x68, 0x80)]
    [InlineData("Symbol", 0xA7, 0xAF)]
    [InlineData("Symbol", 0xDB, 0xDF)]
    public void TheSignsBesideTheNumbersAreTold(string font, int one, int other)
    {
        foreach (int n in new[] { one, other })
            Assert.Contains("bullets changed: 1 ", Assert.Single(Told(Listed(BulletDrafts.Line(BulletDrafts.Dot, BulletDrafts.Run("하나"))), Listed(BulletDrafts.Line(BulletDrafts.In(font, $"{(char)(0xF000 + n)}"), BulletDrafts.Run("하나"))))));
    }

    // What is on no sheet, and what only looks like a letter: read.
    [Theory]
    [InlineData("Wingdings", "■")]
    [InlineData("Symbol", "±")]
    [InlineData("Arial", "\uF0A7")]
    [InlineData("Arial", "ⓐ")]
    [InlineData("Arial", "㉠")]
    [InlineData("Arial", "㈜")]
    [InlineData("Arial", "㎏")]
    [InlineData("Arial", "№")]
    [InlineData("Arial", "🅐")]
    [InlineData("Arial", "🔢")]
    public void ASignNobodyKnowsIsAWord(string font, string sign) =>
        Assert.Contains(OtherLetters, Refusal(Listed(BulletDrafts.Line(BulletDrafts.Dot, BulletDrafts.Run("하나"))), Listed(BulletDrafts.Line(BulletDrafts.In(font, sign), BulletDrafts.Run("하나")))));

    // Two bullets that are pictures change over: no picture is new.
    [Fact]
    public void WhichPictureABulletIsIsTold()
    {
        byte[] With(string first, string second) => HiddenDrafts.InTree(DesignDecks.Edit(original, d =>
        {
            foreach (var (id, colour) in new[] { ("rIdRed", System.Windows.Media.Colors.Red), ("rIdBlue", System.Windows.Media.Colors.Blue) })
            {
                using var data = new MemoryStream(DesignDecks.Png(colour));
                d.Slide(3).AddNewPart<ImagePart>("image/png", id).FeedData(data);
            }
        }), BulletDrafts.Box(string.Concat(new[] { first, second }.Select(id => BulletDrafts.Line($"<a:buBlip><a:blip r:embed=\"{id}\"/></a:buBlip>", BulletDrafts.Run("글"))))));
        var told = Told(With("rIdRed", "rIdBlue"), With("rIdBlue", "rIdRed"));
        Assert.Equal(2, told.Count);
        Assert.All(told, line => Assert.Matches(@"^\[3\] bullet or number 'a picture \([0-9A-F]{8}\)': 'a picture \([0-9A-F]{8}\)' now$", line));
    }

    // The parts no other check reads: a block or an unknown element in the default text style, and a mark that lets a program skip the names of the text.
    [Fact]
    public void WhatCannotBeReadInTheDefaultStyleStays()
    {
        const string start = "Blocks or unknown elements in the presentation's default text style say something else", mc = "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"";
        byte[] With(string style) => DesignDecks.Edit(original, d => d.PresentationPart!.Presentation!.DefaultTextStyle = new P.DefaultTextStyle($"<p:defaultTextStyle {Main} {mc}><a:lvl1pPr>{style}</a:lvl1pPr></p:defaultTextStyle>"));
        byte[] plain = With("");
        Assert.StartsWith(start, Refusal(plain, With("<mc:AlternateContent><mc:Choice Requires=\"a\"><a:buNone/></mc:Choice></mc:AlternateContent>")));
        Assert.StartsWith(start, Refusal(plain, With("<a:buNothing/>")));
        // the same block at another level, and a block round the whole style
        const string block = "<mc:AlternateContent><mc:Choice Requires=\"a\"><a:buNone/></mc:Choice></mc:AlternateContent>";
        Assert.StartsWith(start, Refusal(With(block), RawDrafts.Part(With(block), "<p:defaultTextStyle", x => x.Replace("lvl1pPr", "lvl2pPr"))));
        byte[] Round(string bullet) => RawDrafts.Part(With(bullet), "<p:defaultTextStyle", x => x.Replace("<p:defaultTextStyle", $"<mc:AlternateContent {mc}><mc:Choice Requires=\"p\"><p:defaultTextStyle").Replace("</p:defaultTextStyle>", "</p:defaultTextStyle></mc:Choice></mc:AlternateContent>"));
        Assert.StartsWith(start, Refusal(Round("<a:buNone/>"), Round(BulletDrafts.Dot)));
        Assert.StartsWith(start, Refusal(plain, DesignDecks.Edit(plain, d =>
        {
            var root = d.PresentationPart!.Presentation!;
            root.AddNamespaceDeclaration("zz", "http://schemas.openxmlformats.org/drawingml/2006/main");
            root.MCAttributes = new() { Ignorable = "zz" };
        })));
    }

    [Fact]
    public void TheFontOfABulletInAChartStays()
    {
        byte[] With(string font) => HiddenDrafts.InChart(HiddenDrafts.Chart(original), x => x.Replace("<a:p><a:r>", $"<a:p><a:pPr>{BulletDrafts.In(font, "•")}</a:pPr><a:r>"));
        Assert.Contains(Rule, Refusal(With("Arial"), With("Wingdings")));
        Assert.Contains("the content of a chart changed", Refusal(With("Arial"), With("Courier New")));
        byte[] OfTheText(string font) => HiddenDrafts.InChart(HiddenDrafts.Chart(original), x => x.Replace("<a:p><a:r>", $"<a:p><a:pPr>{font}<a:buChar char=\"•\"/></a:pPr><a:r>"));
        Assert.Contains("the content of a chart changed", Refusal(OfTheText(""), OfTheText("<a:buFontTx/>")));
    }
}

public partial class DesignPowerPointTests
{
    // The drafts of the fifth review: PowerPoint draws another number or letter, and every one is refused.
    [PowerPointFact]
    public void PowerPointShowsOtherNumbersAndLettersForTheRefusedBullets()
    {
        using var folder = new TempFolder();
        string? keep = Environment.GetEnvironmentVariable("AXICULTUS_KEEP_PICTURES");
        byte[] Shown(byte[] deck, string name)
        {
            var drawn = new Dictionary<int, byte[]>();
            PptxPicturePowerPointTests.Ask(deck, drawn);
            if (keep is not null) File.WriteAllBytes(Path.Combine(keep, name + ".png"), drawn[3]);
            return drawn[3];
        }
        Assert.Multiple([.. BulletDrafts.OtherBullets(DesignDecks.Church(folder.File("1부.pptx"))).Select(kind => (Action)(() =>
        {
            Assert.Contains("A new design keeps every word as it is", Compared(kind.Value.From, kind.Value.Draft));
            Assert.False(Shown(kind.Value.From, kind.Key + "-before").SequenceEqual(Shown(kind.Value.Draft, kind.Key + "-after")), kind.Key);
        }))]);
    }
}
