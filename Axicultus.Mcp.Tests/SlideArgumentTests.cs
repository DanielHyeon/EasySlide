using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The slides argument of pptx_render, pptx_pictures and score_deck_get (rehearsal 2: an array sent to pptx_render
/// died with a bare "An error occurred invoking"): text or an array of numbers, anything else refused by name.</summary>
public class SlideArgumentTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Theory]
    [InlineData("\"9-16\"", "9-16")]
    [InlineData("\"3,5-7\"", "3,5-7")]
    [InlineData("[9, 10, 12]", "9,10,12")]
    [InlineData("7", "7")]
    public void TextAndAnArrayOfNumbersAreBothASlideList(string json, string text) =>
        Assert.Equal(text, SlideArgument.Text(Json(json)));

    [Fact]
    public void LeftOutOrNullIsAllSlides()
    {
        Assert.Null(SlideArgument.Text(null));
        Assert.Null(SlideArgument.Text(Json("null")));
        Assert.Null(SlideArgument.Numbers(null));
        // An empty list is left out too, as score_deck_get took it before the slide argument was one form.
        Assert.Null(SlideArgument.Text(Json("[]")));
        Assert.Null(SlideArgument.Numbers(Json("[]")));
    }

    [Theory]
    [InlineData("[9, \"10\"]")]
    [InlineData("[1.5]")]
    [InlineData("{\"from\": 9}")]
    [InlineData("true")]
    public void AnythingElseIsRefusedWithTheArgumentAndItsForms(string json)
    {
        string message = Assert.Throws<McpException>(() => SlideArgument.Text(Json(json))).Message;
        Assert.StartsWith("slides ", message);
        Assert.Contains("\"9-16\"", message);
        Assert.Contains("[9, 10]", message);
    }

    [Fact]
    public void NumbersAreTheSlidesInOrderEachOnce()
    {
        Assert.Equal([3, 5, 6, 7], SlideArgument.Numbers(Json("\"3,5-7\"")));
        Assert.Equal([9, 10], SlideArgument.Numbers(Json("[9, 10, 9]")));
        Assert.Contains("not a range", Assert.Throws<McpException>(() => SlideArgument.Numbers(Json("\"0-2\""))).Message);
    }

    // pptx_pictures (no PowerPoint) gives the same slides for the text and for the array.
    [Fact]
    public void PptxPicturesTakesTheArrayAsTheText()
    {
        using var root = new WriteRoot();
        string deck = TestDecks.Build(root.Folder.File(@"pics\deck3.pptx"), Enumerable.Range(0, 3).Select(_ => TestDecks.Picture + TestDecks.Verse).ToArray());
        var tools = new WebTools(root.Root, root.Jobs);
        static IEnumerable<int> Slides(CallToolResult answer) =>
            JsonSerializer.Deserialize<PptxPicturesResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!.Pictures.Select(p => p.Slide);
        Assert.Equal([2, 3], Slides(tools.PptxPictures(deck, "2-3")));
        Assert.Equal([2, 3], Slides(tools.PptxPictures(deck, Json("[2, 3]"))));
        Assert.StartsWith("slides {", Assert.Throws<McpException>(() => tools.PptxPictures(deck, Json("{}"))).Message);
    }

    // Review of package 3: the note's example "9-16" was refused for a deck of 9 to 15 slides. It now names the slides the
    // next call gets, and that call works.
    [Fact]
    public void PptxPicturesNoteNamesSlidesTheDeckHas()
    {
        using var root = new WriteRoot();
        string deck = TestDecks.Build(root.Folder.File(@"pics\deck10.pptx"), Enumerable.Range(0, 10).Select(_ => TestDecks.Picture + TestDecks.Verse).ToArray());
        var tools = new WebTools(root.Root, root.Jobs);
        var first = JsonSerializer.Deserialize<PptxPicturesResult>(((TextContentBlock)tools.PptxPictures(deck).Content[0]).Text, ReadTools.Json)!;
        Assert.Contains("e.g. \"9-10\"", first.PicturesNote);
        var rest = tools.PptxPictures(deck, "9-10");
        Assert.Equal(2, rest.Content.OfType<ImageContentBlock>().Count());
    }

    [Theory]
    [InlineData(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, "9")]
    [InlineData(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 13, 14, 15, 16, 17, 18 }, "9-10,12-17")]
    [InlineData(new[] { 3, 4, 5, 6, 7, 8, 9, 10, 11, 20 }, "11,20")]
    public void TheRestIsTheNextEightAsAList(int[] slides, string rest) => Assert.Equal(rest, PictureAnswer.Rest(slides));

    // pptx_render refuses a wrong form before it asks for PowerPoint.
    [Fact]
    public void PptxRenderRefusesAWrongFormWithoutPowerPoint()
    {
        using var folder = new TempFolder();
        string deck = folder.File("a.pptx", "x");
        var host = new PowerPointHost(() => false, installed: () => throw new InvalidOperationException("PowerPoint must not be asked"));
        string message = Assert.Throws<McpException>(() => new RenderTools(host).PptxRender(deck, Json("[\"9-16\"]"))).Message;
        Assert.Contains("is not a slide list", message);
    }
}
