using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>Pictures made by the tests: left half red, right half blue.</summary>
public static class TestPictures
{
    /// <summary>A picture file; <paramref name="orientation"/>: written as EXIF orientation, as a phone does (JPEG only).</summary>
    public static string Write(string path, int width, int height, bool jpeg = true, ushort orientation = 0, bool noise = false)
    {
        var pixels = new byte[width * height * 3];
        if (noise) new Random(1).NextBytes(pixels);
        else
            for (int i = 0; i < width * height; i++) pixels[i * 3 + (i % width < width / 2 ? 2 : 0)] = 255;
        BitmapMetadata? metadata = null;
        if (orientation > 0)
        {
            metadata = new BitmapMetadata("jpg");
            metadata.SetQuery("/app1/ifd/{ushort=274}", orientation);
        }
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 95 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, pixels, width * 3), null, metadata, null));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    /// <summary>Left half red, right half blue.</summary>
    public static BitmapSource Halves(int width, int height)
    {
        var pixels = new byte[width * height * 3];
        for (int i = 0; i < width * height; i++) pixels[i * 3 + (i % width < width / 2 ? 2 : 0)] = 255;
        return BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, pixels, width * 3);
    }

    public static byte[] Encode(BitmapSource picture, BitmapMetadata metadata, ColorContext[] profiles)
    {
        var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
        encoder.Frames.Add(BitmapFrame.Create(picture, null, metadata, new System.Collections.ObjectModel.ReadOnlyCollection<ColorContext>(profiles)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>A PNG chunk with its length and check sum.</summary>
    public static byte[] Chunk(string type, byte[] data)
    {
        byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        uint crc = uint.MaxValue;
        foreach (byte b in body)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ crc >> 1 : crc >> 1;
        }
        var (length, sum) = (new byte[4], new byte[4]);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(sum, ~crc);
        return [.. length, .. body, .. sum];
    }

    /// <summary>EXIF as a camera writes it, little or big endian: the turn, and Adobe RGB as colour space.</summary>
    public static byte[] Exif(ushort orientation, bool little = true, bool adobeRgb = false)
    {
        var made = new List<byte>(little ? "II"u8.ToArray() : "MM"u8.ToArray());
        void Put(params (uint Value, int Size)[] numbers)
        {
            foreach (var (value, size) in numbers)
            {
                byte[] bytes = [.. Enumerable.Range(0, size).Select(i => (byte)(value >> 8 * i))];
                made.AddRange(little ? bytes : bytes.Reverse());
            }
        }
        Put((42, 2), (8, 4), (2, 2));
        Put((274, 2), (3, 2), (1, 4), (orientation, 2), (0, 2));
        Put((0x8769, 2), (4, 2), (1, 4), (38, 4), (0, 4)); // the part at 38 with the colour space
        Put((1, 2), (0xA001, 2), (3, 2), (1, 4), (adobeRgb ? 2u : 1u, 2), (0, 2), (0, 4));
        return [.. made];
    }

    /// <summary>A grey JPEG, one block of 8 x 8 for each value, with a restart marker after every block, as some cameras write them.</summary>
    public static byte[] Restarts(byte[] greys)
    {
        List<byte> made = [0xFF, 0xD8, 0xFF, 0xDB, 0, 67, 0, .. Enumerable.Repeat((byte)1, 64),
            0xFF, 0xC0, 0, 11, 8, 0, 8, (byte)(greys.Length * 8 >> 8), (byte)(greys.Length * 8), 1, 1, 0x11, 0,
            0xFF, 0xC4, 0, 31, 0x00, 0, 0, 0, 12, .. new byte[12], .. Enumerable.Range(0, 12).Select(n => (byte)n), // sizes of 0 to 11 bits, each with a code of 4
            0xFF, 0xC4, 0, 20, 0x10, 1, .. new byte[15], 0, // "no more in this block" is one 0 bit
            0xFF, 0xDD, 0, 4, 0, 1, 0xFF, 0xDA, 0, 8, 1, 1, 0, 0, 63, 0];
        for (int i = 0; i < greys.Length; i++)
        {
            if (i > 0) made.AddRange([0xFF, (byte)(0xD0 + (i - 1) % 8)]);
            int value = 8 * (greys[i] - 128), size = value == 0 ? 0 : 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)Math.Abs(value));
            string bits = Convert.ToString(size, 2).PadLeft(4, '0') + (size == 0 ? "" : Convert.ToString(value < 0 ? value + (1 << size) - 1 : value, 2).PadLeft(size, '0')) + "0";
            bits = bits.PadRight((bits.Length + 7) / 8 * 8, '1');
            for (int at = 0; at < bits.Length; at += 8)
            {
                made.Add(Convert.ToByte(bits.Substring(at, 8), 2));
                if (made[^1] == 0xFF) made.Add(0);
            }
        }
        return [.. made, 0xFF, 0xD9];
    }

    public static byte[] Pixels(byte[] bytes)
    {
        var frame = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Bgr24, null, 0);
        var pixels = new byte[frame.PixelWidth * 3 * frame.PixelHeight];
        frame.CopyPixels(pixels, frame.PixelWidth * 3, 0);
        return pixels;
    }

    public static (int Width, int Height, Func<double, double, string> At) Read(byte[] bytes)
    {
        var frame = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Bgr24, null, 0);
        int stride = frame.PixelWidth * 3;
        var pixels = new byte[stride * frame.PixelHeight];
        frame.CopyPixels(pixels, stride, 0);
        return (frame.PixelWidth, frame.PixelHeight, (x, y) =>
        {
            int at = (int)(y * (frame.PixelHeight - 1)) * stride + (int)(x * (frame.PixelWidth - 1)) * 3;
            return pixels[at + 2] > 200 && pixels[at] < 60 ? "red" : pixels[at] > 200 && pixels[at + 2] < 60 ? "blue" : "other";
        });
    }
}

public class PptxPictureTests
{
    private static readonly ShapeBox Box = new(1_000_000, 500_000, 4_000_000, 4_000_000);

    private static (WriteRoot Root, string Deck, string Photo) Deck(string[]? slides = null, string layoutShapes = "")
    {
        var root = new WriteRoot();
        string deck = slides is null ? TestDecks.Sermon(root.Folder) : TestDecks.Build(root.Folder.File(@"주일예배\설교.pptx"), slides, layoutShapes);
        root.Recipe(deck);
        return (root, deck, TestPictures.Write(root.Folder.File(@"사진\풍경.jpg"), 400, 200));
    }

    private static void Alter(string deck, Action<System.IO.Compression.ZipArchive> change) => File.WriteAllBytes(deck, TestPackages.Change(File.ReadAllBytes(deck), change));

    private static void AlterText(string deck, string part, string from, string to) => Alter(deck, zip =>
    {
        string text = TestPackages.Read(zip, part);
        Assert.Contains(from, text);
        TestPackages.Put(zip, part, text.Replace(from, to));
    });

    private static T Slide<T>(string deck, int number, Func<SlidePart, T> read)
    {
        using var document = PresentationDocument.Open(deck, false);
        var presentation = document.PresentationPart!;
        return read((SlidePart)presentation.GetPartById(presentation.Presentation!.SlideIdList!.Elements<P.SlideId>().ElementAt(number - 1).RelationshipId!.Value!));
    }

    private static byte[] ImageOf(string deck, int slide, uint shape) => Slide(deck, slide, part =>
    {
        var picture = part.Slide!.Descendants<P.Picture>().Single(p => p.NonVisualPictureProperties!.NonVisualDrawingProperties!.Id!.Value == shape);
        using var data = part.GetPartById(picture.BlipFill!.Blip!.Embed!.Value!).GetStream();
        using var copy = new MemoryStream();
        data.CopyTo(copy);
        return copy.ToArray();
    });

    // What holds for a deck after every picture edit: nothing loose, no complaint of the validator that was not there, no
    // shape id twice on a slide, and every part named in same is byte for byte as before.
    private static void Sound(string deck, HashSet<string> problemsBefore, Dictionary<string, byte[]> before, Func<string, bool> same)
    {
        Assert.Empty(PptxEditor.LooseEnds(deck));
        Assert.Subset(problemsBefore, TestDecks.Problems(deck));
        var after = TestDecks.Entries(deck);
        foreach (var (name, bytes) in before.Where(e => same(e.Key))) Assert.True(after.TryGetValue(name, out var now) && now.AsSpan().SequenceEqual(bytes), name);
        for (int n = 1; n <= PptxReader.Read(deck).Slides.Count; n++)
        {
            var ids = Slide(deck, n, p => p.Slide!.Descendants<P.NonVisualDrawingProperties>().Select(d => d.Id!.Value).ToList());
            Assert.Equal(ids.Count, ids.Distinct().Count());
        }
    }

    // Masters, layouts, themes, notes, pictures, and every slide but those named.
    private static Func<string, bool> AllBut(params string[] slides) => name =>
        name.StartsWith("ppt/", StringComparison.Ordinal) && !name.Contains("presentation.xml") && !slides.Any(s => name.EndsWith($"/{s}.xml", StringComparison.Ordinal) || name.EndsWith($"/{s}.xml.rels", StringComparison.Ordinal));

    [Fact]
    public void AnInsertedPictureFitsItsBoxAndNothingElseChanges()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            var problems = TestDecks.Problems(deck);
            var before = TestDecks.Entries(deck);
            var result = root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo, Box: Box, AltText: "들판 \"사진\" & <하늘>")]);
            var picture = Assert.Single(result.Slides[0].Pictures!);
            Assert.Equal(new ShapeBox(1_000_000, 1_500_000, 4_000_000, 2_000_000), picture.Box); // 2:1, centred in the square
            Assert.Equal("들판 \"사진\" & <하늘>", picture.AltText);
            Assert.DoesNotContain(result.Slides[0].Shapes, s => s.Id == picture.ShapeId);
            Assert.Equal(File.ReadAllBytes(photo), ImageOf(deck, 1, picture.ShapeId)); // byte for byte
            Assert.IsType<P.Picture>(Slide(deck, 1, p => p.Slide!.CommonSlideData!.ShapeTree!.LastChild!)); // on top
            string change = Assert.Single(result.PictureChanges!);
            Assert.StartsWith($"slide 1, shape {picture.ShapeId}: inserted: 풍경.jpg (400 x 200 pixels) at x 1000000, y 1500000", change);
            Sound(deck, problems, before, AllBut("slide1", "slide"));
            Assert.Equal(["예 배"], result.Slides[0].Shapes.Single(s => s.Id == 5).Paragraphs);
            Assert.Null(result.Refitted);
        }
    }

    // Without a box: the whole slide (12192000 x 6858000) with a margin of 5% of its height.
    [Fact]
    public void WithoutABoxThePictureFillsTheSlideWithAMargin()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            var box = Assert.Single(root.Tools.PptxEdit(deck, [new("insert_picture", 3, Picture: photo)]).Slides[2].Pictures!).Box!;
            Assert.Equal((342_900L, 342_900L + (6_172_200 - 5_753_100) / 2, 11_506_200L, 5_753_100L), (box.X, box.Y, box.Width, box.Height));
        }
    }

    // Slide 2 and its duplicate share one picture part: replacing it on the duplicate leaves slide 2 and the old part alone.
    [Fact]
    public void ReplacingASharedPictureChangesOnlyTheNamedSlide()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            root.Tools.PptxEdit(deck, [new("duplicate_slide", 2, After: 2)]);
            var problems = TestDecks.Problems(deck);
            var before = TestDecks.Entries(deck);
            byte[] old = ImageOf(deck, 2, 7);
            string copy = Path.GetFileNameWithoutExtension(Slide(deck, 3, p => p.Uri.OriginalString));
            var result = root.Tools.PptxEdit(deck, [new("replace_picture", 3, 7, Picture: photo)]);
            Assert.Equal(old, ImageOf(deck, 2, 7));
            Assert.Equal(File.ReadAllBytes(photo), ImageOf(deck, 3, 7));
            Assert.Equal(new ShapeBox(0, 25_000, 100_000, 50_000), Assert.Single(result.Slides[2].Pictures!).Box);
            Assert.Contains("replaced; before: ", Assert.Single(result.PictureChanges!));
            Sound(deck, problems, before, AllBut(copy));
        }
    }

    // The old picture, a phone photo turned and mirrored by its shape, cropped, with an effect and an SVG twin: all that
    // belonged to its pixels goes; its line, link-free shape and name stay, and a picture used nowhere else is gone.
    [Fact]
    public void AReplacedPictureDropsWhatBelongedToTheOldPixels()
    {
        string turned = TestDecks.Picture.Replace("name=\"그림 6\"", "name=\"그림 6\" descr=\"옛 설명\"")
            .Replace("<a:blip r:embed=\"rIdImg\"/>", "<a:blip r:embed=\"rIdImg\"><a:grayscl/></a:blip><a:srcRect l=\"25000\"/>")
            .Replace("<a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100000\" cy=\"100000\"/>", "<a:xfrm rot=\"5400000\" flipH=\"1\"><a:off x=\"1000000\" y=\"2000000\"/><a:ext cx=\"4000000\" cy=\"2000000\"/>")
            .Replace("</a:prstGeom>", "</a:prstGeom><a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill></a:ln>");
        var (root, deck, photo) = Deck([turned]);
        using (root)
        {
            var seen = new ShapeBox(2_000_000, 1_000_000, 2_000_000, 4_000_000);
            var read = Assert.Single(PptxReader.Read(deck).Slides[0].Pictures!);
            Assert.Equal((seen, 90.0, "옛 설명"), (read.Box, read.Rotation, read.AltText));
            var after = Assert.Single(root.Tools.PptxEdit(deck, [new("replace_picture", 1, 7, Picture: photo)]).Slides[0].Pictures!);
            Assert.Equal(new PptxPicture(7, "그림 6", new ShapeBox(2_000_000, 2_500_000, 2_000_000, 1_000_000)), after);
            string xml = Slide(deck, 1, p => p.Slide!.Descendants<P.Picture>().Single().OuterXml);
            Assert.DoesNotContain("srcRect", xml);
            Assert.DoesNotContain("grayscl", xml);
            Assert.DoesNotContain("flipH", xml);
            Assert.Contains("a:ln", xml);
            Assert.Single(TestDecks.Entries(deck).Keys, k => k.StartsWith("ppt/media/", StringComparison.Ordinal));
            Assert.Empty(PptxEditor.LooseEnds(deck));
        }
    }

    // A picture turned by a quarter stays so when moved: its seen box is the one asked for, its proportions are kept.
    [Fact]
    public void AMovedPictureKeepsItsProportionsAndItsTurn()
    {
        var (root, deck, _) = Deck([TestDecks.Picture.Replace("<a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100000\" cy=\"100000\"/>", "<a:xfrm rot=\"16200000\"><a:off x=\"0\" y=\"0\"/><a:ext cx=\"200000\" cy=\"100000\"/>"), "", ""]);
        using (root)
        {
            var problems = TestDecks.Problems(deck);
            var before = TestDecks.Entries(deck);
            var result = root.Tools.PptxEdit(deck, [new("move_picture", 1, 7, Box: Box)]);
            Assert.Equal((new ShapeBox(2_000_000, 500_000, 2_000_000, 4_000_000), 270.0), (result.Slides[0].Pictures![0].Box, result.Slides[0].Pictures![0].Rotation));
            Assert.Equal("slide 1, shape 7: moved; before: x 50000, y -50000, width 100000, height 200000 EMU; after: x 2000000, y 500000, width 2000000, height 4000000 EMU", Assert.Single(result.PictureChanges!));
            Sound(deck, problems, before, AllBut("slide", "slide1"));
        }
    }

    // The part goes with its last use; while another slide (a duplicate) shows it, it stays byte for byte.
    [Fact]
    public void ARemovedPicturesPartGoesOnlyWithItsLastUse()
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            root.Tools.PptxEdit(deck, [new("duplicate_slide", 2, After: 2)]);
            var problems = TestDecks.Problems(deck);
            var before = TestDecks.Entries(deck);
            string slide = Path.GetFileNameWithoutExtension(Slide(deck, 2, p => p.Uri.OriginalString));
            var result = root.Tools.PptxEdit(deck, [new("remove_picture", 2, 7)]);
            Assert.Null(result.Slides[1].Pictures);
            Assert.Single(result.Slides[2].Pictures!);
            Assert.StartsWith("slide 2, shape 7: removed; before: image", Assert.Single(result.PictureChanges!));
            Sound(deck, problems, before, AllBut(slide));

            root.Tools.PptxEdit(deck, [new("remove_picture", 3, 7)]);
            Assert.DoesNotContain(TestDecks.Entries(deck).Keys, k => k.StartsWith("ppt/media/", StringComparison.Ordinal));
            Assert.Empty(PptxEditor.LooseEnds(deck));
        }
    }

    // One relationship shown twice on a slide: removing one picture leaves the other its part.
    [Fact]
    public void APictureShownTwiceOnASlideLosesOnlyTheOneRemoved()
    {
        var (root, deck, _) = Deck([TestDecks.Picture + TestDecks.Picture.Replace("id=\"7\"", "id=\"8\"")]);
        using (root)
        {
            byte[] old = ImageOf(deck, 1, 8);
            Assert.Equal(8u, Assert.Single(root.Tools.PptxEdit(deck, [new("remove_picture", 1, 7)]).Slides[0].Pictures!).ShapeId);
            Assert.Equal(old, ImageOf(deck, 1, 8));
        }
    }

    [Fact]
    public void APictureItsSlidesAnimationUsesIsNotRemovedButCanBeReplaced()
    {
        const string timing = """<p:timing><p:tnLst><p:par><p:cTn id="1" dur="indefinite" restart="never" nodeType="tmRoot"><p:childTnLst><p:set><p:cBhvr><p:cTn id="2" dur="1"/><p:tgtEl><p:spTgt spid="7"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val="visible"/></p:to></p:set></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing></p:sld>""";
        var (root, deck, photo) = Deck();
        using (root)
        {
            string part = Slide(deck, 2, p => p.Uri.OriginalString).TrimStart('/');
            AlterText(deck, part, "</p:sld>", timing);
            string sha = Bytes.Sha(deck);
            Assert.Contains("animation uses this picture", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("remove_picture", 2, 7)])).Message);
            Assert.Equal(sha, Bytes.Sha(deck));
            root.Tools.PptxEdit(deck, [new("replace_picture", 2, 7, Picture: photo)]);
            Assert.Contains("spid=\"7\"", Slide(deck, 2, p => p.Slide!.OuterXml));
        }
    }

    // A new slide after slide 2: the deck's blank layout, the picture, a caption in the deck's typeface under it; the text of
    // the caption reads back, and layouts, masters, theme and every other slide are byte for byte.
    [Fact]
    public void APictureSlideTakesTheDecksLayoutAndItsCaptionStandsUnderThePicture()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            var problems = TestDecks.Problems(deck);
            var before = TestDecks.Entries(deck);
            var result = root.Tools.PptxEdit(deck, [new("picture_slide", After: 2, Picture: photo, Caption: "갈릴리 호수"), new("picture_slide", After: 0, Picture: photo)]);
            Assert.Equal(5, result.SlideCount);
            var made = result.Slides[3];
            var picture = Assert.Single(made.Pictures!).Box!;
            Assert.Equal(["갈릴리 호수"], Assert.Single(made.Shapes).Paragraphs);
            var caption = PptxReader.Read(deck).Slides[3].Shapes[0];
            Assert.Equal(("다음_SemiBold", "다음_SemiBold", 2700, "FFFFFF"), (caption.Paragraphs[0].Format!.Latin, caption.Paragraphs[0].Format!.EastAsian, caption.Paragraphs[0].Format!.Size, caption.Paragraphs[0].Format!.Color!.Value));
            Assert.True(picture.Y + picture.Height < caption.Box!.Y, "the caption is under the picture");
            Assert.True(caption.Box.Y + caption.Box.Height <= 6_858_000 - 342_900);
            Assert.Empty(result.Slides[0].Shapes);
            Assert.Single(result.Slides[0].Pictures!);
            Assert.Equal(Slide(deck, 2, p => p.SlideLayoutPart!.Uri), Slide(deck, 4, p => p.SlideLayoutPart!.Uri));
            Assert.Contains("slide 4, shape 3: new slide with the layout \"Blank\" and a caption; inserted: 풍경.jpg", result.PictureChanges![0]);
            Assert.StartsWith("slide 1, shape 2: new slide", result.PictureChanges[1]);
            Sound(deck, problems, before, AllBut());

            Assert.Contains("two lines", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo, Caption: new string('가', 90))])).Message);
        }
    }

    // The neighbour's own background goes with it (a picture background shares its part), and so does one its layout gives.
    [Fact]
    public void APictureSlideHasTheBackgroundOfTheSlideBeforeIt()
    {
        var (root, deck, photo) = Deck([TestDecks.Picture + TestDecks.Category, ""]);
        using (root)
        {
            AlterText(deck, Slide(deck, 1, p => p.Uri.OriginalString).TrimStart('/'), "<p:spTree>", """<p:bg><p:bgPr><a:blipFill><a:blip r:embed="rIdImg"/><a:stretch><a:fillRect/></a:stretch></a:blipFill><a:effectLst/></p:bgPr></p:bg><p:spTree>""");
            root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]);
            Assert.Equal("rIdImg", Slide(deck, 2, p => p.Slide!.CommonSlideData!.Background!.Descendants<A.Blip>().Single().Embed!.Value));
            Assert.Equal(Slide(deck, 1, p => p.GetPartById("rIdImg").Uri), Slide(deck, 2, p => p.GetPartById("rIdImg").Uri));
            Assert.Empty(PptxEditor.LooseEnds(deck));
        }

        (root, deck, photo) = Deck([TestDecks.SlideBody], TestDecks.LayoutBody);
        using (root)
        {
            // Two layouts now: the used one, with a body placeholder and a background of its own, and a blank one without.
            using (var document = PresentationDocument.Open(deck, true))
            {
                var master = document.PresentationPart!.SlideMasterParts.Single();
                var used = master.SlideLayoutParts.Single();
                var blank = master.AddNewPart<SlideLayoutPart>("rId9");
                blank.SlideLayout = (P.SlideLayout)used.SlideLayout!.CloneNode(true);
                foreach (var shape in blank.SlideLayout.Descendants<P.Shape>().ToList()) shape.Remove();
                blank.SlideLayout.CommonSlideData!.Name = "Empty";
                blank.AddPart(master, "rId1");
                master.SlideMaster!.SlideLayoutIdList!.Append(new P.SlideLayoutId { Id = 2147483650, RelationshipId = "rId9" });
            }
            Assert.Contains("the layout \"Empty\"", root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]).PictureChanges![0]);
            AlterText(deck, Slide(deck, 1, p => p.SlideLayoutPart!.Uri.OriginalString).TrimStart('/'), "<p:spTree>", """<p:bg><p:bgPr><a:solidFill><a:srgbClr val="000080"/></a:solidFill><a:effectLst/></p:bgPr></p:bg><p:spTree>""");
            var result = root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]);
            Assert.Contains("the layout \"Empty\"", result.PictureChanges![0]);
            Assert.Contains("000080", Slide(deck, 2, p => p.Slide!.CommonSlideData!.Background!.OuterXml));
            Assert.Null(Slide(deck, 3, p => p.Slide!.CommonSlideData!.Background)); // made before, from the master's background
            Assert.Empty(result.Slides[1].Shapes);
        }
    }

    // As a phone writes them: the pixels lie on their side and the EXIF says how to turn them. Red is the left half of the
    // stored pixels; where it must be seen for each orientation is EXIF's own definition.
    [Theory]
    [InlineData(1, 400, 200, 0.1, 0.5)]
    [InlineData(2, 400, 200, 0.9, 0.5)]
    [InlineData(3, 400, 200, 0.9, 0.5)]
    [InlineData(4, 400, 200, 0.1, 0.5)]
    [InlineData(5, 200, 400, 0.5, 0.1)]
    [InlineData(6, 200, 400, 0.5, 0.1)]
    [InlineData(7, 200, 400, 0.5, 0.9)]
    [InlineData(8, 200, 400, 0.5, 0.9)]
    public void APhonePhotoIsTurnedUpright(int orientation, int width, int height, double redX, double redY)
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            string photo = TestPictures.Write(root.Folder.File("phone.jpg"), 400, 200, orientation: (ushort)orientation);
            var result = root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo, Box: Box)]);
            var picture = Assert.Single(result.Slides[0].Pictures!);
            byte[] put = ImageOf(deck, 1, picture.ShapeId);
            var (w, h, at) = TestPictures.Read(put);
            Assert.Equal((width, height), (w, h));
            Assert.Equal(("red", "blue"), (at(redX, redY), at(1 - redX, 1 - redY)));
            Assert.Equal(width > height, picture.Box!.Width > picture.Box.Height);
            Assert.Null(picture.Rotation);
            if (orientation == 1) Assert.True(put.Length < new FileInfo(photo).Length && put.AsSpan().EndsWith(File.ReadAllBytes(photo).AsSpan(^1000..)), "the same pixel data, without the EXIF");
            else Assert.Contains("turned upright", result.PictureChanges![0]);
        }
    }

    [Theory]
    [InlineData(true, 6000, 3000, 3840, 1920)]
    [InlineData(false, 2000, 5000, 1536, 3840)]
    public void AVeryLargePhotoIsMadeSmaller(bool jpeg, int width, int height, int madeWidth, int madeHeight)
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            string photo = TestPictures.Write(root.Folder.File(jpeg ? "large.jpg" : "large.png"), width, height, jpeg);
            var result = root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo)]);
            byte[] put = ImageOf(deck, 1, result.Slides[0].Pictures![0].ShapeId);
            var (w, h, at) = TestPictures.Read(put);
            Assert.Equal((madeWidth, madeHeight, "red", "blue"), (w, h, at(0.1, 0.5), at(0.9, 0.5)));
            Assert.Equal(jpeg, put[0] == 0xFF); // re-encoded in its own type
            Assert.Contains($"made smaller from {width} x {height}", result.PictureChanges![0]);
        }
    }

    // The type is what the bytes say: a PNG named .jpg goes in as a PNG; the others are refused by name, with what to do.
    [Fact]
    public void TheTypeIsTakenFromTheBytesNotTheName()
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            string png = TestPictures.Write(root.Folder.File("이름만.jpg"), 40, 20, jpeg: false);
            uint id = root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: png)]).Slides[0].Pictures![0].ShapeId;
            Assert.Equal("image/png", Slide(deck, 1, p => p.GetPartById(p.Slide!.Descendants<P.Picture>().Single(x => x.NonVisualPictureProperties!.NonVisualDrawingProperties!.Id!.Value == id).BlipFill!.Blip!.Embed!.Value!).ContentType));
            string sha = Bytes.Sha(deck);
            foreach (var (head, kind) in new (byte[], string)[]
            {
                ([0, 0, 0, 24, .. "ftypheic"u8], "HEIC"), ([.. "RIFF"u8, 1, 2, 3, 4, .. "WEBPVP8 "u8], "WebP"), ([.. "GIF89a"u8], "GIF"),
                ([.. "BM"u8, 0, 0, 0, 0], "BMP"), ([.. "II"u8, 42, 0], "TIFF"), ([], "not a JPEG"), ([.. "%PDF"u8], "not a JPEG")
            })
            {
                string file = root.Folder.File("photo.jpg");
                File.WriteAllBytes(file, [.. head, .. new byte[head.Length == 0 ? 0 : 100]]);
                string message = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: file)])).Message;
                Assert.Contains(kind, message);
                Assert.Contains("only JPEG and PNG", message);
            }
            File.WriteAllBytes(root.Folder.File("broken.jpg"), [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[200]]);
            Assert.Contains("damaged", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: root.Folder.File("broken.jpg"))])).Message);
            Assert.Equal(sha, Bytes.Sha(deck));
        }
    }

    [Fact]
    public void PicturesFromElsewhereAreRefused()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            string Refused(string? path) => Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: path)])).Message;
            Assert.Contains("needs picture", Refused(null));
            Assert.Contains("network", Refused(@"\\server\share\a.jpg"));
            Assert.Contains("not a full path", Refused("a.jpg"));
            Assert.Contains("no file", Refused(root.Folder.File("없음.jpg")));
            string download = root.Folder.File(@"Admin\Mcp\downloads\20261225-100000-aaaaaa\a.jpg");
            File.Copy(photo, download);
            Assert.Contains("server's own folder", Refused(download));
            Assert.Contains("server's own folder", Refused(root.Folder.File(@"Admin\Mcp\scores\..\downloads\20261225-100000-aaaaaa\a.jpg")));
            Assert.Equal(sha, Bytes.Sha(deck));
            Assert.False(Directory.Exists(root.Mcp + @"\backup"));
            // A picture of a drawn score is the server's own work and is taken.
            string score = root.Folder.File(@"Admin\Mcp\scores\20261225-100000-aaaaaa\slide-001.png");
            File.Copy(photo, score);
            Assert.Single(root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: score)]).Slides[0].Pictures!);
        }
    }

    [Fact]
    public void ThePptxEditProtectionHoldsForPictures()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            PptxOperation[] insert = [new("insert_picture", 1, Picture: photo)];
            using (root.OnAir()) Assert.Contains("on air", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, insert)).Message);
            root.Recipe();
            Assert.Contains("editableFiles", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, insert)).Message);
            root.Recipe(deck);
            using (new FileStream(deck, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Contains("open in another program", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, insert)).Message);
            Assert.Equal(sha, Bytes.Sha(deck));

            // The backup is the deck before the pictures; a restore gives it back.
            var result = root.Tools.PptxEdit(deck, insert);
            root.Tools.PptxEdit(deck, [new("remove_picture", 2, 7)], result.Job);
            root.Tools.BackupRestore(result.Job);
            Assert.Equal(sha, Bytes.Sha(deck));

            AlterText(deck, "ppt/presentation.xml", "<p:sldSz", """<p:custShowLst><p:custShow name="a" id="0"><p:sldLst/></p:custShow></p:custShowLst><p:sldSz""");
            Assert.Contains("custom shows", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)])).Message);
            Assert.Single(root.Tools.PptxEdit(deck, insert).Slides[0].Pictures!); // no slide added: allowed
        }
    }

    [Fact]
    public void AnOperationThatNamesNoUsablePictureOrPlaceIsRefused()
    {
        string media = TestDecks.Picture.Replace("<p:nvPr/>", "<p:nvPr><a:videoFile r:link=\"rIdVideo\"/></p:nvPr>");
        var (root, deck, photo) = Deck([TestDecks.Category + Grouped(TestDecks.Picture)]);
        using (root)
        {
            string sha = Bytes.Sha(deck);
            string Refused(PptxOperation operation) => Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [operation])).Message;
            Assert.Contains("not a picture", Refused(new("remove_picture", 1, 5)));
            Assert.Contains("no shape with that id", Refused(new("move_picture", 1, 99, Box: Box)));
            Assert.Contains("needs shapeId", Refused(new("replace_picture", 1, Picture: photo)));
            Assert.Contains("in a group", Refused(new("replace_picture", 1, 7, Picture: photo)));
            Assert.Contains("not a slide number", Refused(new("insert_picture", 2, Picture: photo)));
            Assert.Contains("not on the slide", Refused(new("insert_picture", 1, Picture: photo, Box: new(0, 0, 12_192_001, 100))));
            Assert.Contains("not on the slide", Refused(new("insert_picture", 1, Picture: photo, Box: new(-1, 0, 100, 100))));
            Assert.Contains("not on the slide", Refused(new("insert_picture", 1, Picture: photo, Box: new(0, 0, 0, 100))));
            Assert.Equal(sha, Bytes.Sha(deck));
        }

        (root, deck, photo) = Deck([media]);
        using (root)
        {
            Alter(deck, zip =>
            {
                string rels = Assert.Single(zip.Entries, e => e.FullName.StartsWith("ppt/slides/_rels/", StringComparison.Ordinal)).FullName;
                TestPackages.Put(zip, rels, TestPackages.Read(zip, rels).Replace("</Relationships>", """<Relationship Id="rIdVideo" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/video" Target="file:///C:/x.mp4" TargetMode="External"/></Relationships>"""));
            });
            Assert.True(Assert.Single(PptxReader.Read(deck).Slides[0].Pictures!).Media);
            Assert.Contains("sound or video", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("remove_picture", 1, 7)])).Message);
        }
    }

    // Edits after edits, in one call and in the next: a set_text beside a picture, a duplicate of the slide with the picture,
    // a replacement on the duplicate, and picture operations on what an earlier call made.
    [Fact]
    public void ADeckWithPicturesIsEditedAgain()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            var problems = TestDecks.Problems(deck);
            string other = TestPictures.Write(root.Folder.File("other.png"), 100, 300, jpeg: false);
            var first = root.Tools.PptxEdit(deck, [
                new("insert_picture", 1, Picture: photo, Box: Box),
                new("set_text", 1, 5, [JsonSerializer.SerializeToElement("모 임")]),
                new("duplicate_slide", 1, After: 1),
                new("replace_picture", 2, 3, Picture: other),
                new("move_slide", 1, To: 3)]);
            Assert.Equal(["slide 3, shape 3", "slide 1, shape 3"], first.PictureChanges!.Select(c => c.Split(':')[0])); // numbers of the saved deck
            Assert.Equal(File.ReadAllBytes(other), ImageOf(deck, 1, 3));
            Assert.Equal(File.ReadAllBytes(photo), ImageOf(deck, 3, 3));

            var before = TestDecks.Entries(deck);
            var second = root.Tools.PptxEdit(deck, [
                new("remove_picture", 1, 3), new("insert_picture", 1, Picture: photo), new("insert_picture", 1, Picture: photo, Box: Box),
                new("move_picture", 3, 3, Box: new(0, 0, 400_000, 400_000)), new("picture_slide", After: 4, Picture: other, Caption: "끝"), new("delete_slide", 5)], first.Job);
            Assert.Equal(2, second.Slides[0].Pictures!.Count);
            Assert.Equal(new ShapeBox(0, 100_000, 400_000, 200_000), second.Slides[2].Pictures!.Single().Box);
            Assert.Equal(4, second.SlideCount);
            Assert.Equal(4, second.PictureChanges!.Count); // the slide deleted again is not told of
            Sound(deck, problems, before, n => n.StartsWith("ppt/theme/", StringComparison.Ordinal) || n.StartsWith("ppt/slideLayouts/", StringComparison.Ordinal) || n.StartsWith("ppt/slideMasters/", StringComparison.Ordinal));
            Assert.DoesNotContain(TestDecks.Entries(deck).Values, b => b.AsSpan().SequenceEqual(File.ReadAllBytes(other)));
        }
    }

    private static string Refused(WriteRoot root, string deck, PptxOperation operation)
    {
        string sha = Bytes.Sha(deck);
        string message = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [operation])).Message;
        Assert.Equal(sha, Bytes.Sha(deck));
        return message;
    }

    // Another layout of the deck's master: what its shape tree holds, and its attributes ("type=\"blank\"").
    private static void AddLayout(string deck, string name, string shapes, string attributes = "", string background = "")
    {
        using var document = PresentationDocument.Open(deck, true);
        var master = document.PresentationPart!.SlideMasterParts.Single();
        int number = master.SlideLayoutParts.Count() + 1;
        var layout = master.AddNewPart<SlideLayoutPart>($"rId9{number}");
        string xml = master.SlideLayoutParts.First(l => l.SlideLayout is not null).SlideLayout!.OuterXml;
        int tree = xml.IndexOf("</p:grpSpPr>", StringComparison.Ordinal) + "</p:grpSpPr>".Length;
        layout.SlideLayout = new P.SlideLayout((xml[..tree] + shapes + xml[xml.IndexOf("</p:spTree>", StringComparison.Ordinal)..])
            .Replace("name=\"Blank\"", $"name=\"{name}\"").Replace("preserve=\"1\"", "preserve=\"1\" " + attributes).Replace("<p:spTree>", background + "<p:spTree>"));
        layout.AddPart(master, "rId1");
        master.SlideMaster!.SlideLayoutIdList!.Append(new P.SlideLayoutId { Id = 2147483649 + (uint)number, RelationshipId = $"rId9{number}" });
    }

    private const string Navy = """<p:bg><p:bgPr><a:solidFill><a:srgbClr val="000080"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>""";

    private static string Footer(string type) => $"""<p:sp><p:nvSpPr><p:cNvPr id="9" name="{type}"/><p:cNvSpPr/><p:nvPr><p:ph type="{type}" idx="10"/></p:nvPr></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody></p:sp>""";

    // A layout with words or shapes of its own is never taken by guess (the layouts are named and the operator decides); one
    // with date, footer and number is, and one the deck calls blank comes before it.
    [Fact]
    public void APictureSlideTakesOnlyAnEmptyLayout()
    {
        var (root, deck, photo) = Deck([TestDecks.SlideBody], TestDecks.LayoutBody);
        using (root)
        {
            AddLayout(deck, "Closing", TestDecks.Category);
            AddLayout(deck, "Photo", $"<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"20\" name=\"g\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{Footer("dt")}{TestDecks.Category}</p:grpSp>");
            string message = Refused(root, deck, new("picture_slide", After: 1, Picture: photo));
            Assert.Contains("no empty layout", message);
            foreach (string name in new[] { "\"Blank\"", "\"Closing\"", "\"Photo\"", "duplicate_slide" }) Assert.Contains(name, message);

            AddLayout(deck, "Plain", Footer("dt") + Footer("ftr") + Footer("sldNum"));
            Assert.Contains("the layout \"Plain\"", root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]).PictureChanges![0]);

            AddLayout(deck, "Typed", "", "type=\"blank\"", Navy);
            Assert.Contains("the layout \"Typed\"", root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]).PictureChanges![0]);
            Assert.Contains("bgRef", Slide(deck, 2, p => p.Slide!.CommonSlideData!.Background!.OuterXml)); // the master's, as slide 1 shows, not Typed's navy
        }
    }

    // PowerPoint leaves type="blank" on a copy of the blank layout that somebody decorated, and its part may come first.
    [Fact]
    public void ADecoratedLayoutThatIsCalledBlankIsNeverTaken()
    {
        var (root, deck, photo) = Deck([TestDecks.SlideBody], TestDecks.LayoutBody);
        using (root)
        {
            AddLayout(deck, "Copy1", TestDecks.Category, "type=\"blank\"");
            Assert.Contains("\"Copy1\"", Refused(root, deck, new("picture_slide", After: 1, Picture: photo)));

            AddLayout(deck, "Plain", Footer("dt"));
            Assert.Contains("the layout \"Plain\"", root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]).PictureChanges![0]);

            AddLayout(deck, "Empty", "", "type=\"blank\"");
            Assert.True(string.CompareOrdinal(PartOf(deck, "Copy1"), PartOf(deck, "Empty")) < 0);
            Assert.Contains("the layout \"Empty\"", root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]).PictureChanges![0]);
        }

        // slideLayout10 is before slideLayout2 when the names are sorted as text.
        (root, deck, photo) = Deck([TestDecks.SlideBody], TestDecks.LayoutBody);
        using (root)
        {
            AddLayout(deck, "Empty", "", "type=\"blank\"");
            for (int n = 3; n <= 10; n++) AddLayout(deck, $"Copy{n}", TestDecks.Category, "type=\"blank\"");
            Assert.Equal(("/ppt/slideLayouts/slideLayout2.xml", "/ppt/slideLayouts/slideLayout10.xml"), (PartOf(deck, "Empty"), PartOf(deck, "Copy10")));
            Assert.Contains("the layout \"Empty\"", root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]).PictureChanges![0]);
        }

        static string PartOf(string deck, string layout) =>
            Slide(deck, 1, p => p.SlideLayoutPart!.SlideMasterPart!.SlideLayoutParts.Single(l => l.SlideLayout!.CommonSlideData!.Name!.Value == layout).Uri.OriginalString);
    }

    // A deck whose slide 1 is shown as its layout says, and another, empty layout that would show a slide otherwise.
    internal static void ShownByItsLayout(string deck, string kind)
    {
        AddLayout(deck, "Empty", "", "type=\"blank\"", kind.StartsWith("noBackground", StringComparison.Ordinal) ? Navy : "");
        using var document = PresentationDocument.Open(deck, true);
        var used = document.PresentationPart!.SlideParts.Single().SlideLayoutPart!;
        var master = used.SlideMasterPart!;
        var empty = master.SlideLayoutParts.Single(l => l != used);
        // The master has a green band at the left edge.
        master.SlideMaster!.CommonSlideData!.ShapeTree!.Append(new P.Shape(
            new P.NonVisualShapeProperties(new P.NonVisualDrawingProperties { Id = 90, Name = "Band" }, new P.NonVisualShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
            new P.ShapeProperties(new A.Transform2D(new A.Offset { X = 0, Y = 0 }, new A.Extents { Cx = 100_000, Cy = 3_000_000 }), new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle },
                new A.SolidFill(new A.RgbColorModelHex { Val = "00B050" }))));
        if (kind is "colourMap" or "noBackgroundColourMap") used.SlideLayout!.ColorMapOverride = Dark();
        if (kind == "emptyColourMap") empty.SlideLayout!.ColorMapOverride = Dark();
        if (kind == "hidden") used.SlideLayout!.ShowMasterShapes = false;
        if (kind.StartsWith("noBackground", StringComparison.Ordinal)) master.SlideMaster.CommonSlideData.Background!.Remove();

        static P.ColorMapOverride Dark() => new("""<p:clrMapOvr xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"><a:overrideClrMapping bg1="dk1" tx1="lt1" bg2="dk2" tx2="lt2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/></p:clrMapOvr>""");
    }

    // Colours, hidden master shapes and background a slide has from its layout: the new slide has another layout and shows
    // the same. (How PowerPoint draws them: PptxPicturePowerPointTests.)
    [Theory]
    [InlineData("colourMap", "dk1", false, "bgRef")]
    [InlineData("emptyColourMap", "lt1", false, "bgRef")]
    [InlineData("hidden", "lt1", true, "bgRef")]
    [InlineData("noBackground", "lt1", false, "none")]
    public void APictureSlideIsShownAsTheLayoutOfTheSlideBeforeShowsIt(string kind, string first, bool hidden, string background)
    {
        var (root, deck, photo) = Deck([TestDecks.SlideBody], TestDecks.LayoutBody);
        using (root)
        {
            ShownByItsLayout(deck, kind);
            var problems = TestDecks.Problems(deck);
            var before = TestDecks.Entries(deck);
            Assert.Contains("the layout \"Empty\"", root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]).PictureChanges![0]);
            Assert.Equal((first, hidden, background), Slide(deck, 1, Shown));
            Assert.Equal((first, hidden, background), Slide(deck, 2, Shown));
            Sound(deck, problems, before, AllBut());
        }

        static (string, bool, string) Shown(SlidePart slide)
        {
            var (layout, master) = (slide.SlideLayoutPart!, slide.SlideLayoutPart!.SlideMasterPart!);
            var behind = PptxReader.Background(slide).Background;
            return ((slide.Slide!.ColorMapOverride?.OverrideColorMapping ?? layout.SlideLayout!.ColorMapOverride?.OverrideColorMapping)?.Background1?.InnerText ?? master.SlideMaster!.ColorMap!.Background1!.InnerText!,
                slide.Slide.ShowMasterShapes?.Value == false || layout.SlideLayout!.ShowMasterShapes?.Value == false,
                behind is null || behind.Descendants<A.SchemeColor>().Any(c => c.Parent is A.SolidFill && c.Val?.InnerText == "bg1") ? "none" : behind.FirstChild!.LocalName);
        }
    }

    // The new slide shows what the slide before shows: its hidden master shapes, colour map, linked background picture, and a
    // picture its layout has as background.
    [Fact]
    public void APictureSlideCopiesHowTheSlideBeforeIsShown()
    {
        var (root, deck, photo) = Deck([TestDecks.Category, ""]);
        using (root)
        {
            string part = Slide(deck, 1, p => p.Uri.OriginalString).TrimStart('/');
            AlterText(deck, part, "<a:masterClrMapping/>", """<a:overrideClrMapping bg1="dk1" tx1="lt1" bg2="dk2" tx2="lt2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/>""");
            AlterText(deck, part, "<p:cSld>", """<p:cSld><p:bg><p:bgPr><a:blipFill><a:blip r:link="rIdAdded"/><a:stretch><a:fillRect/></a:stretch></a:blipFill><a:effectLst/></p:bgPr></p:bg>""");
            AlterText(deck, part, "<p:sld ", "<p:sld showMasterSp=\"0\" ");
            Alter(deck, zip => TestPackages.AddRelationship(zip, part.Replace("slides/", "slides/_rels/") + ".rels", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "file:///D:/none/x.png", external: true));
            root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]);
            Assert.Equal((false, "dk1", "file:///D:/none/x.png"), Slide(deck, 2, p => (p.Slide!.ShowMasterShapes!.Value, p.Slide.ColorMapOverride!.OverrideColorMapping!.Background1!.InnerText!,
                p.GetExternalRelationship(p.Slide.CommonSlideData!.Background!.Descendants<A.Blip>().Single().Link!.Value!).Uri.OriginalString)));
        }

        (root, deck, photo) = Deck([TestDecks.SlideBody], TestDecks.LayoutBody);
        using (root)
        {
            AddLayout(deck, "Empty", "");
            using (var document = PresentationDocument.Open(deck, true))
            {
                var layout = document.PresentationPart!.SlideParts.Single().SlideLayoutPart!;
                using (var data = File.OpenRead(photo)) layout.AddNewPart<ImagePart>("image/jpeg", "rIdBg").FeedData(data);
                layout.SlideLayout!.CommonSlideData!.Background = new P.Background(new P.BackgroundProperties(new A.BlipFill(new A.Blip { Embed = "rIdBg" }, new A.Stretch(new A.FillRectangle())), new A.EffectList()));
            }
            root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: photo)]);
            Assert.Equal(Slide(deck, 1, p => p.SlideLayoutPart!.GetPartById("rIdBg").Uri), Slide(deck, 2, p => p.GetPartById("rIdBg").Uri));
            Assert.Equal([new PptxUnread("background picture", 0, "layout")], PptxReader.Read(deck).Slides[0].Unread!);
            Assert.Equal([new PptxUnread("background picture", 0, "slide")], PptxReader.Read(deck).Slides[1].Unread!);
        }
    }

    // What a download that broke off leaves: the decoder would draw it with a grey or black part, so the file itself is looked
    // at. The photo and the deck stay as they are. Bytes after the end (a phone's moving photo) do no harm and stay out.
    [Theory]
    [InlineData("jpg", "half")]
    [InlineData("jpg", "tenth")]
    [InlineData("jpg", "noEnd")]
    [InlineData("jpg", "largeHalf")]
    [InlineData("png", "half")]
    [InlineData("png", "noEnd")]
    [InlineData("png", "flipped")]
    public void AHalfDownloadedPictureIsRefused(string type, string damage)
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            bool jpeg = type == "jpg";
            string photo = TestPictures.Write(root.Folder.File("photo." + type), damage == "largeHalf" ? 5000 : 600, 400, jpeg, noise: true);
            byte[] whole = File.ReadAllBytes(photo);
            byte[] bad = damage switch { "tenth" => whole[..(whole.Length / 10)], "noEnd" => whole[..^(jpeg ? 2 : 12)], "flipped" => [.. whole], _ => whole[..(whole.Length / 2)] };
            if (damage == "flipped") bad[bad.Length / 2] ^= 0xFF;
            File.WriteAllBytes(photo, bad);
            Assert.Contains("damaged, or its download did not finish", Refused(root, deck, new("insert_picture", 1, Picture: photo)));
            Assert.Equal(bad, File.ReadAllBytes(photo));

            File.WriteAllBytes(photo, [.. whole, .. "ftypmp42 Seoul"u8]);
            uint id = root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo, Box: Box)]).Slides[0].Pictures![0].ShapeId;
            if (damage != "largeHalf") Assert.Equal(whole, ImageOf(deck, 1, id));
        }
    }

    // The place, the owner, the device and the time a camera writes, in EXIF, XMP, IPTC and a comment: none of it is in the
    // deck; the colour profile and the pixels are, and the photo itself keeps all.
    [Fact]
    public void APhotosEXIFDoesNotGoIntoTheDeck()
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            string photo = root.Folder.File("gps.jpg");
            var metadata = new BitmapMetadata("jpg");
            metadata.SetQuery("/app1/ifd/{ushort=315}", "OWNER Hong"); // artist
            metadata.SetQuery("/app1/ifd/{ushort=271}", "OWNER Camera"); // maker
            metadata.SetQuery("/app1/ifd/gps/{ushort=1}", "N");
            metadata.SetQuery("/app1/ifd/gps/{ushort=29}", "OWNER GPS date");
            byte[] plain = TestPictures.Encode(TestPictures.Halves(400, 200), metadata, [new ColorContext(PixelFormats.Bgr24)]);
            static byte[] Segment(byte marker, string text) => [0xFF, marker, 0, (byte)(text.Length + 2), .. System.Text.Encoding.ASCII.GetBytes(text)];
            byte[] made = [.. plain[..2], .. Segment(0xE1, "http://ns.adobe.com/xap/1.0/\0<x>OWNER</x>"), .. Segment(0xED, "Photoshop 3.0\0OWNER"), .. Segment(0xFE, "OWNER"), .. Segment(0xEE, "Adobe\0d\0\0\0\0\u0001"), .. plain[2..]];
            File.WriteAllBytes(photo, made);
            static bool Has(byte[] bytes, string text) => bytes.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(text)) >= 0;
            Assert.True(Has(made, "OWNER GPS date") && Has(made, "OWNER Hong") && Has(made, "ICC_PROFILE"), "the photo holds what the test looks for");

            var result = root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo)]);
            byte[] put = ImageOf(deck, 1, result.Slides[0].Pictures![0].ShapeId);
            Assert.False(Has(put, "OWNER") || Has(put, "Exif"));
            Assert.True(Has(put, "ICC_PROFILE") && Has(put, "Adobe\0d"), "what says how the colours are written stays");
            Assert.Null(((BitmapMetadata?)BitmapFrame.Create(new MemoryStream(put)).Metadata)?.GetQuery("/app1/ifd/gps"));
            Assert.Equal(TestPictures.Pixels(plain), TestPictures.Pixels(put));
            Assert.Contains("EXIF and other added data left out", result.PictureChanges![0]);
            Assert.Equal(made, File.ReadAllBytes(photo));
            Assert.DoesNotContain(TestDecks.Entries(deck).Values, b => Has(b, "OWNER"));

            // PNG: the words and the time go, transparency and colour chunks stay.
            byte[] png = File.ReadAllBytes(TestPictures.Write(root.Folder.File("a.png"), 40, 20, jpeg: false));
            int data = png.AsSpan().IndexOf("IDAT"u8) - 4;
            var profile = new MemoryStream();
            using (var packed = new System.IO.Compression.ZLibStream(profile, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            using (var source = new ColorContext(PixelFormats.Bgr24).OpenProfileStream()) source.CopyTo(packed);
            byte[] colour = [.. TestPictures.Chunk("gAMA", [0, 0, 0xB1, 0x8F]), .. TestPictures.Chunk("iCCP", [.. "sRGB\0\0"u8, .. profile.ToArray()]), .. TestPictures.Chunk("tRNS", [0, 255, 0, 0, 0, 0])];
            byte[] kept = [.. png[..data], .. colour, .. png[data..]];
            File.WriteAllBytes(photo, [.. png[..data], .. colour, .. TestPictures.Chunk("tEXt", [.. "Author\0OWNER"u8]), .. TestPictures.Chunk("eXIf", [.. "MM\0*OWNER"u8]), .. TestPictures.Chunk("tIME", new byte[7]), .. png[data..]]);
            Assert.Equal(kept, ImageOf(deck, 2, root.Tools.PptxEdit(deck, [new("insert_picture", 2, Picture: photo)]).Slides[1].Pictures![1].ShapeId));
        }
    }

    // The small picture a JFIF segment may hold is of the photo before it was cut or changed: it goes, the segment stays.
    [Fact]
    public void AThumbnailInAJPEGsFirstSegmentDoesNotGoIntoTheDeck()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            byte[] plain = File.ReadAllBytes(photo);
            Assert.True(plain.AsSpan(2).StartsWith((byte[])[0xFF, 0xE0, 0, 16, .. "JFIF\0"u8]));
            File.WriteAllBytes(photo, [.. plain[..5], 28, .. plain[6..18], 2, 2, .. "OWNER face  "u8, .. plain[20..]]);
            uint id = root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo)]).Slides[0].Pictures![0].ShapeId;
            Assert.Equal(plain, ImageOf(deck, 1, id));
        }
    }

    // A camera's JPEG has restart markers inside its pixel data: they are part of it.
    [Fact]
    public void AJPEGWithRestartMarkersKeepsAllItsPixels()
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            byte[] greys = [20, 200, 128, 0, 255, 90, 127, 160, 40, 230, 70];
            byte[] camera = TestPictures.Restarts(greys);
            File.WriteAllBytes(photo, camera);
            byte[] put = ImageOf(deck, 1, root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo)]).Slides[0].Pictures![0].ShapeId);
            Assert.Equal(camera, put);
            byte[] pixels = TestPictures.Pixels(put);
            Assert.All(greys.Select((grey, i) => pixels[(i * 8 + 4) * 3] - grey), off => Assert.InRange(off, -2, 2));
        }
    }

    // PNG has a turn too (a phone's photo changed to PNG).
    [Theory]
    [InlineData(6, true, 100, 200, 0.5, 0.1)]
    [InlineData(8, false, 100, 200, 0.5, 0.9)]
    [InlineData(3, false, 200, 100, 0.9, 0.5)]
    [InlineData(1, true, 200, 100, 0.1, 0.5)]
    public void ATurnedPNGIsTurnedUpright(int orientation, bool little, int width, int height, double redX, double redY)
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            string photo = TestPictures.Write(root.Folder.File("phone.png"), 200, 100, jpeg: false);
            byte[] png = File.ReadAllBytes(photo);
            File.WriteAllBytes(photo, [.. png[..^12], .. TestPictures.Chunk("eXIf", TestPictures.Exif((ushort)orientation, little)), .. png[^12..]]);
            var result = root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo)]);
            byte[] put = ImageOf(deck, 1, result.Slides[0].Pictures![0].ShapeId);
            var (w, h, at) = TestPictures.Read(put);
            Assert.Equal((width, height, "red", "blue"), (w, h, at(redX, redY), at(1 - redX, 1 - redY)));
            Assert.Equal(orientation != 1, result.PictureChanges![0].Contains("turned upright"));
            Assert.True(put.AsSpan().IndexOf("eXIf"u8) < 0);
        }
    }

    // A camera set to Adobe RGB says so only in the EXIF: it is read before the EXIF goes. The same green in sRGB has no red.
    [Theory]
    [InlineData(3, 64)]
    [InlineData(1, 4000)]
    public void ColoursToldOnlyInTheEXIFAreConverted(int orientation, int width)
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            byte[] green = [.. Enumerable.Repeat<byte[]>([21, 200, 21], width * 64).SelectMany(p => p)];
            byte[] plain = TestPictures.Encode(BitmapSource.Create(width, 64, 96, 96, PixelFormats.Bgr24, null, green, width * 3), new BitmapMetadata("jpg"), []);
            byte[] exif = [.. "Exif\0\0"u8, .. TestPictures.Exif((ushort)orientation, adobeRgb: true)];
            File.WriteAllBytes(photo, [.. plain[..2], 0xFF, 0xE1, 0, (byte)(exif.Length + 2), .. exif, .. plain[2..]]);
            byte[] put = ImageOf(deck, 1, root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo)]).Slides[0].Pictures![0].ShapeId);
            byte[] pixels = TestPictures.Pixels(put);
            Assert.InRange(pixels[1], 196, 206);
            Assert.InRange(pixels[2], 0, 8); // 21 when it is not converted
            Assert.True(put.AsSpan().IndexOf("Exif"u8) < 0);
        }
    }

    // A photo written anew has no profile, so its colours are converted by the one it had: here one with red and blue changed over.
    [Fact]
    public void AColourProfileIsAppliedWhenAPhotoIsWrittenAnew()
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            byte[] profile;
            using (var stream = new ColorContext(PixelFormats.Bgr24).OpenProfileStream())
            {
                var copy = new MemoryStream();
                stream.CopyTo(copy);
                profile = copy.ToArray();
            }
            int red = profile.AsSpan().IndexOf("rXYZ"u8), blue = profile.AsSpan().IndexOf("bXYZ"u8);
            (profile[red], profile[blue]) = ((byte)'b', (byte)'r');
            string icc = root.Folder.File("swapped.icc"), photo = root.Folder.File("p3.jpg");
            File.WriteAllBytes(icc, profile);
            var metadata = new BitmapMetadata("jpg");
            metadata.SetQuery("/app1/ifd/{ushort=274}", (ushort)3);
            File.WriteAllBytes(photo, TestPictures.Encode(TestPictures.Halves(400, 200), metadata, [new ColorContext(new Uri(icc))]));
            var at = TestPictures.Read(ImageOf(deck, 1, root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo)]).Slides[0].Pictures![0].ShapeId)).At;
            Assert.Equal(("red", "blue"), (at(0.1, 0.5), at(0.9, 0.5))); // stored red left, turned by 180 degrees, colours changed over
        }
    }

    [Fact]
    public void APictureTooLargeToReadIsRefused()
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            string photo = root.Folder.File("big.png");
            byte[] small = File.ReadAllBytes(TestPictures.Write(root.Folder.File("a.png"), 40, 20, jpeg: false));
            byte[] header = [0, 0, 0xEA, 0x60, 0, 0, 0xEA, 0x60, .. small[24..29]]; // says 60000 x 60000
            File.WriteAllBytes(photo, [.. small[..8], .. TestPictures.Chunk("IHDR", header), .. small[33..]]);
            Assert.Contains("60000 x 60000 pixels, too large", Refused(root, deck, new("insert_picture", 1, Picture: photo)));

            File.WriteAllBytes(photo, small);
            using (var file = new FileStream(photo, FileMode.Open)) file.SetLength(DataRoot.InflateLimit + 1);
            Assert.Contains("larger than 64 MB", Refused(root, deck, new("insert_picture", 1, Picture: photo)));
        }
    }

    // The format allows a place with a unit; PowerPoint opens it. It is read, and an edit writes only the place it changes.
    [Fact]
    public void PlacesWithUnitsAreReadAndLeftAsWritten()
    {
        const string place = "<a:off x=\"0\" y=\"0\"/><a:ext cx=\"100000\" cy=\"100000\"/>";
        string inches = TestDecks.Picture.Replace(place, "<a:off x=\"0.5in\" y=\"-1cm\"/><a:ext cx=\"720000\" cy=\"360000\"/>");
        string other = TestDecks.Picture.Replace("id=\"7\"", "id=\"8\"").Replace(place, "<a:off x=\"2.5pt\" y=\"1pc\"/><a:ext cx=\"100000\" cy=\"100000\"/>");
        string group = Grouped(TestDecks.Picture.Replace("id=\"7\"", "id=\"9\"")).Replace("<a:off x=\"1000000\" y=\"1000000\"/>", "<a:off x=\"10mm\" y=\"1pi\"/>");
        var (root, deck, photo) = Deck([inches + other + group + TestDecks.Category]);
        using (root)
        {
            var read = PptxReader.Read(deck).Slides[0].Pictures!;
            Assert.Equal([new ShapeBox(457_200, -360_000, 720_000, 360_000), new(31_750, 152_400, 100_000, 100_000), new(360_000, 152_400, 2_000_000, 1_000_000)], read.Select(p => p.Box));
            root.Tools.PptxEdit(deck, [new("set_text", 1, 5, [JsonSerializer.SerializeToElement("모 임")]), new("replace_picture", 1, 7, Picture: photo)]);
            string xml = Slide(deck, 1, p => p.Slide!.OuterXml);
            Assert.DoesNotContain("0.5in", xml);
            foreach (string kept in new[] { "x=\"2.5pt\" y=\"1pc\"", "x=\"10mm\" y=\"1pi\"" }) Assert.Contains(kept, xml);

            string part = Slide(deck, 1, p => p.Uri.OriginalString).TrimStart('/');
            AlterText(deck, part, "x=\"2.5pt\"", "x=\"2.5 miles\"");
            AlterText(deck, part, "x=\"10mm\" y=\"1pi\"", "x=\"10mm\"");
            Assert.Equal([true, false, false], PptxReader.Read(deck).Slides[0].Pictures!.Select(p => p.Box is not null));
        }
    }

    // The caption's panel has the lines the words take: capitals are as wide as Korean letters, and a word goes down whole.
    [Theory]
    [InlineData("갈릴리 호수", 1)]
    [InlineData("WWWWWWWWWW WWWWWWWWWW WWWWWWWWWW WWWWWWWWWW", 2)]
    [InlineData("WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW", 3)]
    [InlineData("WWWWWWWWWWWWWWWWWWWW WWWWWWWWWWWWWWWWWWWW WWWWWWWWWW", 2)]
    [InlineData("WWWWWWWWWWWWWWWWWWWW WWWWWWWWWWWWWWWWWWWW WWWWWWWWWWWWWWWWWWWW", 3)]
    public void ACaptionNeverOverflowsItsPanel(string caption, int lines)
    {
        var (root, deck, photo) = Deck();
        using (root)
        {
            var operation = new PptxOperation("picture_slide", After: 1, Picture: photo, Caption: caption);
            if (lines > 2)
            {
                Assert.Contains("two lines", Refused(root, deck, operation));
                return;
            }
            root.Tools.PptxEdit(deck, [operation]);
            Assert.Equal((long)(342_900 * 1.2 * lines) + 2 * 114_300, PptxReader.Read(deck).Slides[1].Shapes[0].Box!.Height);
        }
    }

    // A picture that is no picture object is told of under its own kind, and a picture operation on it says what it is.
    [Fact]
    public void PictureFillsAndBackgroundsAreToldOfAndNotChanged()
    {
        var (root, deck, photo) = Deck([TestDecks.Picture + TestDecks.Category, ""]);
        using (root)
        {
            string part = Slide(deck, 1, p => p.Uri.OriginalString).TrimStart('/');
            const string blip = "<a:blipFill><a:blip r:embed=\"rIdImg\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>";
            AlterText(deck, part, "<a:solidFill><a:srgbClr val=\"C00000\"/></a:solidFill>", blip);
            AlterText(deck, part, "<p:cSld>", $"<p:cSld><p:bg><p:bgPr>{blip}<a:effectLst/></p:bgPr></p:bg>");
            var slides = root.Reader.PptxRead(deck).Slides;
            Assert.Equal([new PptxUnread("picture fill", 5, "순서도: 수행의 시작/종료 3"), new PptxUnread("background picture", 0, "slide")], slides[0].Unread!);
            Assert.Equal(7u, Assert.Single(slides[0].Pictures!).ShapeId);
            Assert.Null(slides[1].Unread);
            foreach (string op in new[] { "replace_picture", "move_picture", "remove_picture" })
            {
                Assert.Contains("a shape filled with a picture, not a picture object", Refused(root, deck, new(op, 1, 5, Picture: photo, Box: Box)));
                Assert.Contains("a background picture is not a picture object", Refused(root, deck, new(op, 1, 0, Picture: photo, Box: Box)));
            }
        }
    }

    [Fact]
    public void WhatIsNoPlainPictureOrNoPlainTextIsRefused()
    {
        string twice = TestDecks.Picture + TestDecks.Picture.Replace("그림 6", "그림 7");
        string alternate = """<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"><mc:Choice xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main" Requires="p14">""" + TestDecks.Picture.Replace("id=\"7\"", "id=\"8\"") + "</mc:Choice></mc:AlternateContent>";
        string preview = """<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="30" name="표"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="0" y="0"/><a:ext cx="100" cy="100"/></p:xfrm><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/presentationml/2006/ole"><p:oleObj name="x" progId="Excel.Sheet.12"><p:embed/>""" + TestDecks.Picture.Replace("id=\"7\"", "id=\"9\"") + "</p:oleObj></a:graphicData></a:graphic></p:graphicFrame>";
        var (root, deck, photo) = Deck([twice + alternate + preview, TestDecks.Picture]);
        using (root)
        {
            Assert.Contains("used by 2 shapes", Refused(root, deck, new("remove_picture", 1, 7)));
            Assert.Contains("written twice for different PowerPoint versions", Refused(root, deck, new("remove_picture", 1, 8)));
            Assert.Contains("not a picture; only", Refused(root, deck, new("remove_picture", 1, 9)));
            Assert.DoesNotContain(PptxReader.Read(deck).Slides[0].Pictures!, p => p.ShapeId == 9);
            Assert.Contains("move_picture needs box", Refused(root, deck, new("move_picture", 2, 7)));
            Assert.Contains("altText holds a control character", Refused(root, deck, new("insert_picture", 2, Picture: photo, AltText: "a\u0001b")));
            Assert.Contains("caption holds a control character", Refused(root, deck, new("picture_slide", After: 1, Picture: photo, Caption: "a\u0001b")));
            Assert.Contains("without line breaks", Refused(root, deck, new("picture_slide", After: 1, Picture: photo, Caption: "a\r\nb")));
            Assert.Contains("takes no box", Refused(root, deck, new("picture_slide", After: 1, Picture: photo, Box: Box)));
        }
    }

    // A connector glued to the removed picture comes loose and keeps its other end; a linked picture's outside relationship goes
    // with it; the new picture stands before the tree's extension list and takes no id an old animation still names.
    [Fact]
    public void WhatHangsOnAPictureIsKeptInOrder()
    {
        const string connector = """<p:cxnSp><p:nvCxnSpPr><p:cNvPr id="30" name="c"/><p:cNvCxnSpPr><a:stCxn id="7" idx="0"/><a:endCxn id="5" idx="0"/></p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr><a:xfrm><a:off x="100" y="100"/><a:ext cx="1000000" cy="1000000"/></a:xfrm><a:prstGeom prst="line"><a:avLst/></a:prstGeom></p:spPr></p:cxnSp>""";
        var (root, deck, photo) = Deck([TestDecks.Picture + TestDecks.Category + connector + """<p:extLst><p:ext uri="{00000000-0000-0000-0000-000000000001}"/></p:extLst>"""]);
        using (root)
        {
            string part = Slide(deck, 1, p => p.Uri.OriginalString).TrimStart('/');
            AlterText(deck, part, "r:embed=\"rIdImg\"", "r:link=\"rIdAdded\"");
            AlterText(deck, part, "</p:sld>", """<p:timing><p:bldLst><p:bldP spid="2" grpId="0"/></p:bldLst></p:timing></p:sld>""");
            Alter(deck, zip => TestPackages.AddRelationship(zip, TestPackages.SlideRels(zip), "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "file:///D:/none/x.png", external: true));
            var result = root.Tools.PptxEdit(deck, [new("remove_picture", 1, 7), new("insert_picture", 1, Picture: photo)]);
            Assert.Equal(3u, Assert.Single(result.Slides[0].Pictures!).ShapeId);
            var (start, end, external, last) = Slide(deck, 1, p => (p.Slide!.Descendants<A.StartConnection>().Count(), p.Slide.Descendants<A.EndConnection>().Count(), p.ExternalRelationships.Count(), p.Slide.CommonSlideData!.ShapeTree!.LastChild!.LocalName));
            Assert.Equal((0, 1, 0, "extLst"), (start, end, external, last));
        }
    }

    // A slide deleted after its picture was removed is neither looked for nor told of.
    [Fact]
    public void ASlideDeletedAfterItsPictureWasRemovedIsGone()
    {
        var (root, deck, _) = Deck();
        using (root)
        {
            var result = root.Tools.PptxEdit(deck, [new("remove_picture", 2, 7), new("delete_slide", 2)]);
            Assert.Equal((2, null), (result.SlideCount, result.PictureChanges));
        }
    }

    // A tilt that is not a quarter turn is the slide's design, not the old photo's turn: the new picture has it too.
    [Fact]
    public void ATiltStaysWhenThePictureIsReplaced()
    {
        var (root, deck, photo) = Deck([TestDecks.Picture.Replace("<a:xfrm>", "<a:xfrm rot=\"600000\">")]);
        using (root) Assert.Equal(10.0, Assert.Single(root.Tools.PptxEdit(deck, [new("replace_picture", 1, 7, Picture: photo)]).Slides[0].Pictures!).Rotation);
    }

    private static string Grouped(string shapes, string frame = "<a:xfrm>") => $"""
        <p:grpSp><p:nvGrpSpPr><p:cNvPr id="20" name="그룹"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
          <p:grpSpPr>{frame}<a:off x="1000000" y="1000000"/><a:ext cx="4000000" cy="2000000"/><a:chOff x="0" y="0"/><a:chExt cx="200000" cy="200000"/></a:xfrm></p:grpSpPr>{shapes}</p:grpSp>
        """;

    // pptx_read: the slide's size, boxes of text shapes (a placeholder's from its layout), a picture in a group at its real
    // place, none in a turned group; the answers there were stay as they were.
    [Fact]
    public void TheReaderGivesTheSlideSizeAndEveryPlace()
    {
        var (root, deck, _) = Deck([TestDecks.SlideBody + TestDecks.Category + Grouped(TestDecks.Picture), Grouped(TestDecks.Picture, "<a:xfrm rot=\"60000\">")], TestDecks.LayoutBody);
        using (root)
        {
            var read = root.Reader.PptxRead(deck);
            Assert.Equal(new PptxSlideSize(12_192_000, 6_858_000), read.SlideSize);
            Assert.Equal(new ShapeBox(457_200, 1_600_200, 8_229_600, 4_525_963), read.Slides[0].Shapes.Single(s => s.Id == 3).Box);
            Assert.Equal(new ShapeBox(457_200, 457_200, 8_000_000, 3_000_000), read.Slides[0].Shapes.Single(s => s.Id == 5).Box);
            Assert.Equal(new PptxPicture(7, "그림 6", new ShapeBox(1_000_000, 1_000_000, 2_000_000, 1_000_000)), Assert.Single(read.Slides[0].Pictures!));
            Assert.Null(Assert.Single(read.Slides[1].Pictures!).Box);
            string json = JsonSerializer.Serialize(read, ReadTools.Json);
            Assert.Contains("\"slideSize\":{\"width\":12192000,\"height\":6858000}", json);
            Assert.Contains("\"pictures\":[{\"shapeId\":7,\"name\":\"그림 6\",\"box\":{\"x\":1000000,", json);
            Assert.DoesNotContain("pictures", JsonSerializer.Serialize(PptxReader.Read(TestDecks.Sermon(root.Folder, "b.pptx")).Slides[0], ReadTools.Json));
        }
    }

    // The after-edit check, each part handed a copy that fails it.
    [Theory]
    [InlineData("oldChanged", "changed")]
    [InlineData("oldGone", "is gone")]
    [InlineData("foreign", "is new and is not a picture given")]
    [InlineData("dangling", "which is not in the file")]
    [InlineData("noType", "has no content type")]
    [InlineData("place", "is not at its place")]
    [InlineData("otherPicture", "is not the picture given")]
    [InlineData("notRemoved", "still has the removed picture")]
    public void TheCheckRefusesABadPicture(string kind, string reason)
    {
        using var folder = new TempFolder();
        string deck = TestDecks.Sermon(folder);
        byte[] original = File.ReadAllBytes(deck);
        string media = TestDecks.Entries(deck).Keys.Single(k => k.StartsWith("ppt/media/", StringComparison.Ordinal));
        byte[] edited = kind switch
        {
            "oldChanged" => TestPackages.Change(original, zip => TestPackages.Put(zip, media, new byte[] { 1, 2, 3 })),
            "oldGone" => TestPackages.Change(original, zip => zip.GetEntry(media)!.Delete()),
            "foreign" => TestPackages.Change(original, zip => TestPackages.Put(zip, "ppt/media/other.png", new byte[] { 1, 2, 3 })),
            "dangling" => TestPackages.Change(original, zip => zip.GetEntry(media)!.Delete()),
            "noType" => TestPackages.Change(original, zip => TestPackages.Put(zip, "ppt/media/other.xyz", new byte[] { 1, 2, 3 })),
            _ => original
        };
        ExpectedPicture[] expected = kind switch
        {
            "place" => [new(2, 7, false, null, new(1, 0, 100_000, 100_000))],
            "otherPicture" => [new(2, 7, false, "00", new(0, 0, 100_000, 100_000))],
            "notRemoved" => [new(2, 7, true, null, null)],
            _ => []
        };
        var given = new HashSet<string>(kind == "noType" ? [JobStore.Sha([1, 2, 3])] : []);
        var mayGo = new HashSet<string>(kind == "dangling" ? [media] : [], StringComparer.OrdinalIgnoreCase);
        string copy = folder.File("edited.pptx");
        File.WriteAllBytes(copy, edited);
        var ex = Assert.ThrowsAny<Exception>(() => PptxEditor.Check(deck, deck, copy, [], [], 3, expected, given, mayGo));
        Assert.Contains(reason, ex.Message);
        PptxEditor.Check(deck, deck, deck, [], [], 3, [new(2, 7, false, null, new(0, 0, 100_000, 100_000))], given, mayGo); // the good copy passes
    }
}

// Task 3.4: PowerPoint itself opens a deck with an inserted, a replaced and a removed picture and picture slides, without a
// repair, and draws them.
[Collection(PowerPointCollection.Name)]
public class PptxPicturePowerPointTests
{
    [PowerPointFact]
    public void PowerPointOpensAndDrawsADeckWithPicturesWithoutARepair()
    {
        using var root = new WriteRoot();
        string deck = TestDecks.Sermon(root.Folder);
        root.Recipe(deck);
        string photo = TestPictures.Write(root.Folder.File("phone.jpg"), 400, 200, orientation: 6), png = TestPictures.Write(root.Folder.File("wide.png"), 1600, 900, jpeg: false);
        root.Tools.PptxEdit(deck, [
            new("duplicate_slide", 2, After: 2),
            new("remove_picture", 3, 7),
            new("insert_picture", 1, Picture: photo, Box: new(8_000_000, 429_000, 3_000_000, 6_000_000)),
            new("replace_picture", 2, 7, Picture: png),
            new("move_picture", 2, 7, Box: new(0, 0, 12_192_000, 6_858_000)),
            new("picture_slide", After: 4, Picture: png, Caption: "사진 설명"),
            new("picture_slide", After: 0, Picture: photo)]);

        var host = new PowerPointHost(() => false, privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        try
        {
            // With its alerts off (as the server runs it) PowerPoint opens some damaged decks without a word and refuses others, as
            // the copy at the end; that no repair is wanted is shown by the next test, with the alerts on.
            var (rendered, _) = RenderTools.Render(host, deck, null);
            Assert.Equal(6, rendered.SlideCount);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            var expected = PptxReader.Read(deck);
            // Opened to be changed and saved by PowerPoint: what it writes holds the same pictures at the same places.
            string saved = root.Folder.File("saved.pptx");
            File.Copy(deck, saved);
            host.Run((app, session) =>
            {
                dynamic presentation = PowerPointHost.Open(app, session, saved, readOnly: false, withWindow: false);
                presentation.Saved = 0;
                presentation.Save();
                return 0;
            });
            var after = PptxReader.Read(saved);
            Assert.Equal(expected.Slides.Select(s => JsonSerializer.Serialize(s.Pictures)), after.Slides.Select(s => JsonSerializer.Serialize(s.Pictures)));
            Assert.Equal(expected.Slides.Select(s => string.Join("|", s.Shapes.Select(x => $"{x.Id} {x.Box}"))), after.Slides.Select(s => string.Join("|", s.Shapes.Select(x => $"{x.Id} {x.Box}"))));

            string At(int slide, double x, double y) => TestPictures.Read(File.ReadAllBytes(rendered.Slides[slide - 1].Png)).At(x, y);
            Assert.Equal(("red", "blue"), (At(1, 0.5, 0.2), At(1, 0.5, 0.8)));  // the phone photo upright, alone on the first slide
            Assert.Equal(("red", "blue"), (At(2, 0.78, 0.2), At(2, 0.78, 0.8))); // and in its box beside the verse
            Assert.Equal(("red", "blue"), (At(3, 0.02, 0.95), At(3, 0.98, 0.95))); // the replaced picture over the whole slide
            Assert.Equal(("red", "blue"), (At(6, 0.3, 0.4), At(6, 0.7, 0.4)));  // the picture slide with its caption
            if (Environment.GetEnvironmentVariable("AXICULTUS_KEEP_RENDER") is { Length: > 0 } keep)
                foreach (var slide in rendered.Slides) File.Copy(slide.Png, Path.Combine(Directory.CreateDirectory(keep).FullName, $"{slide.Slide}.png"), true);
            Directory.Delete(rendered.Folder, recursive: true);

            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            string damaged = root.Folder.File("damaged.pptx");
            File.WriteAllBytes(damaged, TestPackages.Change(File.ReadAllBytes(deck), zip =>
            {
                string part = zip.Entries.First(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && TestPackages.Read(zip, e.FullName).Contains("<p:pic>")).FullName;
                TestPackages.Put(zip, part, TestPackages.Read(zip, part).Replace("<a:ext cx=\"", "<a:ext cx=\"x"));
            }));
            Assert.Contains("could not open", Assert.Throws<McpException>(() => RenderTools.Render(host, damaged, null)).Message);
        }
        finally
        {
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end");
        }
    }

    // The new slide of a picture has the background, colours and master shapes of the slide before it, whichever of its
    // layout and master they come from: the edge beside the picture is drawn alike on both slides.
    [PowerPointFact]
    public void PowerPointDrawsThePictureSlideAsTheSlideBefore()
    {
        var host = new PowerPointHost(() => false, privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        try
        {
            foreach (var (kind, edge, below) in new (string, string, string)[]
            {
                ("colourMap", "0,176,80", "0,0,0"), ("emptyColourMap", "0,176,80", "255,255,255"), ("hidden", "255,255,255", "255,255,255"),
                ("noBackground", "0,176,80", "255,255,255"), ("noBackgroundColourMap", "0,176,80", "0,0,0")
            })
            {
                using var root = new WriteRoot();
                string deck = TestDecks.Build(root.Folder.File(@"주일예배\설교.pptx"), [TestDecks.SlideBody], TestDecks.LayoutBody);
                root.Recipe(deck);
                PptxPictureTests.ShownByItsLayout(deck, kind);
                root.Tools.PptxEdit(deck, [new("picture_slide", After: 1, Picture: TestPictures.Write(root.Folder.File("a.jpg"), 400, 200))]);
                var (rendered, _) = RenderTools.Render(host, deck, null);
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
                var drawn = rendered.Slides.Select(s =>
                {
                    byte[] png = File.ReadAllBytes(s.Png);
                    var (width, height, _) = TestPictures.Read(png);
                    byte[] pixels = TestPictures.Pixels(png);
                    string At(double y) { int at = ((int)(y * height) * width + 3) * 3; return $"{pixels[at + 2]},{pixels[at + 1]},{pixels[at]}"; }
                    return (Edge: At(0.2), Below: At(0.9));
                }).ToList();
                Directory.Delete(rendered.Folder, recursive: true);
                Assert.True(drawn[0] == drawn[1], $"{kind}: {drawn[0]} and {drawn[1]}");
                Assert.Equal((edge, below), drawn[0]);
            }
        }
        finally
        {
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end");
        }
    }

    // With its alerts on PowerPoint asks before it opens a damaged deck, and the call then ends at the time limit. The edited
    // deck opens without a question; the two faults a picture edit could cause, which pass silently with the alerts off, do
    // not. Only on the private desktop: OnDesktop, unlike Do, never goes on to the operator's.
    [PowerPointFact]
    public void PowerPointAsksNothingAboutADeckWithPictures()
    {
        using var root = new WriteRoot();
        string deck = TestDecks.Sermon(root.Folder);
        root.Recipe(deck);
        string photo = TestPictures.Write(root.Folder.File("phone.jpg"), 400, 200, orientation: 6), png = TestPictures.Write(root.Folder.File("wide.png"), 1600, 900, jpeg: false);
        root.Tools.PptxEdit(deck, [
            new("duplicate_slide", 2, After: 2), new("remove_picture", 3, 7), new("insert_picture", 1, Picture: photo),
            new("replace_picture", 2, 7, Picture: png), new("picture_slide", After: 4, Picture: png, Caption: "사진 설명")]);
        byte[] good = File.ReadAllBytes(deck);
        string slide = "", media = "";
        TestPackages.Change(good, zip =>
        {
            slide = zip.Entries.First(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && TestPackages.Read(zip, e.FullName).Contains("r:embed=\"")).FullName;
            media = zip.Entries.First(e => e.FullName.StartsWith("ppt/media/", StringComparison.Ordinal)).FullName;
        });

        Assert.Equal(5, Ask(good).SlideCount);
        foreach (var damaged in new[]
        {
            TestPackages.Change(good, zip => zip.GetEntry(media)!.Delete()),
            TestPackages.Change(good, zip => TestPackages.Put(zip, slide, TestPackages.Read(zip, slide).Replace("r:embed=\"", "r:embed=\"none"))),
        })
        {
            string message = Assert.Throws<PowerPointRefusedException>(() => Ask(damaged)).Message;
            Assert.Contains("did not finish within 25 seconds on the server's private desktop", message);
            Assert.DoesNotContain("none visible", message); // a window waits for an answer there
        }

    }

    // Task 3.3: a deck made without PowerPoint opens in it without a question and shows the pictures and the caption.
    [PowerPointFact]
    public void PowerPointAsksNothingAboutAMadePictureDeckAndShowsIt()
    {
        using var root = new WriteRoot();
        string service = Directory.CreateDirectory(Path.Combine(root.Path, "예배", "성탄예배")).FullName;
        root.Folder.File(@"Admin\Mcp\recipes\04.성탄예배.json", JsonSerializer.Serialize(new { serviceFolder = service }));
        string photo = TestPictures.Write(root.Folder.File("phone.jpg"), 400, 200, orientation: 6), png = TestPictures.Write(root.Folder.File("wide.png"), 1600, 900, jpeg: false);
        var made = new WebTools(root.Root, root.Jobs).PictureDeckCreate("04.성탄예배", [new(png, "성탄의 밤"), new(photo)], $@"{DateTime.Now.Year}\사진.pptx", true);
        var drawn = new Dictionary<int, byte[]>();
        Assert.Equal(2, Ask(File.ReadAllBytes(made.Path), drawn).SlideCount);
        var (first, second) = (TestPictures.Read(drawn[1]).At, TestPictures.Read(drawn[2]).At);
        Assert.Equal(("red", "blue", "other"), (first(0.3, 0.4), first(0.7, 0.4), first(0.01, 0.4)));
        Assert.Equal(("red", "blue", "other"), (second(0.5, 0.2), second(0.5, 0.8), second(0.1, 0.5))); // upright
        if (Environment.GetEnvironmentVariable("AXICULTUS_KEEP_RENDER") is { Length: > 0 } keep)
            foreach (var (slide, picture) in drawn) File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(keep).FullName, $"deck-{slide}.png"), picture);
    }

    internal static PowerPointJobResult Ask(byte[] bytes, Dictionary<int, byte[]>? drawn = null)
    {
        string mark = PowerPointHelperReviewTests.NewMark();
        var host = new PowerPointHost(() => false, limit: TimeSpan.FromSeconds(25), privateDesktop: () => true, onAirMark: mark);
        string folder = Path.Combine(RenderTools.RenderRoot, "render-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            string copy = Path.Combine(folder, "deck.pptx");
            File.WriteAllBytes(copy, bytes);
            var done = host.OnDesktop(JsonSerializer.Serialize(new PowerPointJob("render", copy, Folder: folder, OnAirMark: mark, Ask: true), PowerPointHost.Lines), out string? fallback);
            Assert.Null(fallback);
            foreach (int slide in done!.Drawn ?? []) drawn?.Add(slide, File.ReadAllBytes(Path.Combine(folder, $"slide-{slide:000}.png")));
            return done;
        }
        finally
        {
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end");
            Directory.Delete(folder, recursive: true);
        }
    }
}
