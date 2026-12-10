using System.Linq;
using Axicultus.Core;
using Xunit;

namespace Axicultus.Tests;

// a062 unified search (Ctrl+K): songs, Bible references and worship-order rows.
public class UnifiedSearchTests
{
    // The full names as the Bible database gives them (only the ones the tests use are real).
    private static readonly string[] Books = Enumerable.Range(1, 66).Select(i => i switch
    {
        1 => "창세기",
        19 => "시편",
        43 => "요한복음",
        46 => "고린도전서",
        47 => "고린도후서",
        62 => "요한일서",
        63 => "요한이서",
        64 => "요한삼서",
        _ => $"책{i}",
    }).ToArray();

    [Theory]
    [InlineData("요 3:16", 43, "3:16")]
    [InlineData("요3:16", 43, "3:16")]
    [InlineData("요한복음 3:16-18", 43, "3:16-18")]
    [InlineData("고전 13:4 - 7", 46, "13:4-7")]
    [InlineData("고린도전 13", 46, "13")]
    [InlineData("요일 1.9", 62, "1:9")]
    [InlineData("창 1:1-2:3", 1, "1:1-2:3")]
    [InlineData(" 시 23 ", 19, "23")]
    [InlineData("시 23-24:3", 19, "23-24:3")] // from chapter 23 to 24:3, as BibleUserLookup reads it
    public void ABibleReferenceGivesItsBookAndTheLookupText(string text, int book, string reference)
    {
        Assert.Equal((book, reference), UnifiedSearch.ParseBibleReference(text, Books));
    }

    [Theory]
    [InlineData("요한 3:16")] // the start of John and of 1, 2 and 3 John: not one book
    [InlineData("은혜 369")]
    [InlineData("주 은혜 3")]
    [InlineData("3:16")]
    [InlineData("요")]
    [InlineData("")]
    public void TextThatIsNotOneBooksReferenceIsNone(string text)
    {
        Assert.Null(UnifiedSearch.ParseBibleReference(text, Books));
    }

    [Fact]
    public void ASongMatchesByNumberTitleOrFirstLineBestFirst()
    {
        const string lyrics = "[1]\n죄짐 맡은 우리 구주\n어찌 좋은 친군지\n[chorus]\n후렴";
        Assert.Equal(0, UnifiedSearch.SongRank("369", "죄짐맡은우리구주", lyrics, 369));
        Assert.Equal(1, UnifiedSearch.SongRank("죄짐 맡은", "죄짐맡은우리구주", lyrics, 369));
        Assert.Equal(2, UnifiedSearch.SongRank("우리구주", "죄짐맡은우리구주", lyrics, 369));
        Assert.Equal(3, UnifiedSearch.SongRank("어찌좋은", "다른 제목", "[1]\n어찌 좋은 친군지\n둘째 줄", 0));
        // Only the first line of the words counts, not a section marker nor a later line.
        Assert.Equal(-1, UnifiedSearch.SongRank("후렴", "다른 제목", lyrics, 0));
        Assert.Equal(-1, UnifiedSearch.SongRank("chorus", "다른 제목", lyrics, 0));
        Assert.Equal(-1, UnifiedSearch.SongRank("370", "죄짐맡은우리구주", lyrics, 369));
        Assert.Equal(-1, UnifiedSearch.SongRank("  ", "죄짐맡은우리구주", lyrics, 369));
    }

    [Fact]
    public void TheFirstLineSkipsMarkersAndBlankLines()
    {
        Assert.Equal("첫 줄", UnifiedSearch.FirstLine("\r\n[1]\r\n  첫 줄  \r\n둘째"));
        Assert.Equal("", UnifiedSearch.FirstLine(null));
    }

    [Fact]
    public void AWorshipOrderRowMatchesByItsTitleWithoutSpacesOrCase()
    {
        Assert.True(UnifiedSearch.RowMatches("광고", "3. 교회 광고"));
        Assert.True(UnifiedSearch.RowMatches("amazing", "Amazing Grace"));
        Assert.True(UnifiedSearch.RowMatches("교회광고", "교회 광고"));
        Assert.False(UnifiedSearch.RowMatches("설교", "교회 광고"));
        Assert.False(UnifiedSearch.RowMatches("", "교회 광고"));
    }

    // a066: a whole chapter goes to the preview only (Enter and Ctrl+Enter); verses are added to the order as before.
    [Theory]
    [InlineData("시 23", true)]
    [InlineData("시편 119", true)]
    [InlineData("창 1-2", true)]
    [InlineData("요 3:16", false)]
    [InlineData("요 3:16-18", false)]
    [InlineData("마 23-24:3", false)]
    public void AWholeChapterIsKnownFromItsReference(string query, bool chapter)
    {
        var books = Enumerable.Range(1, 66).Select(i => i == 19 ? "시편" : $"책{i}").ToList();
        Assert.True(UnifiedSearch.ParseBibleReference(query, books) is var (_, reference) && UnifiedSearch.IsChapterOnly(reference) == chapter);
    }
}
