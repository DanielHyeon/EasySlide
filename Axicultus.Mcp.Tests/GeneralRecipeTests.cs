using System.Text.Json;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>A list without a recipe of its own is prepared with the general recipe (a122). The answers are looked at as
/// the agent gets them (JSON).</summary>
public sealed class GeneralRecipeTests : IDisposable
{
    private const string General = "일반예배";
    private readonly TempFolder _folder = new();
    private readonly ReadTools _tools;

    public GeneralRecipeTests()
    {
        _tools = new ReadTools(new DataRoot(_folder.Path));
        List("01.주일예배", _folder.File("주일.txt", "x"));
        List("05.새벽예배", _folder.File("새벽.txt", "x"));
        Recipe(General + ".md", "# 일반예배");
        Recipe("01.주일예배.md", "# 주일예배");
        Recipe("01.주일예배.json", "{}");
    }

    public void Dispose() => _folder.Dispose();

    private string List(string name, params string[] texts)
    {
        string path = _folder.File(@"Admin\WorshipLists\Json\" + name + ".json");
        File.Delete(path);
        new ServiceListDocument(2, "x", "", "", texts.Select(t => new ServiceListEntry("T1", t, "", "")).ToList()).SaveNew(path);
        return path;
    }

    private void Recipe(string file, string text) => _folder.File(@"Admin\Mcp\recipes\" + file, text);

    private static JsonElement Answer(object answer) => JsonSerializer.SerializeToElement(answer, ReadTools.Json);

    private Dictionary<string, string?> Lists() => Answer(_tools.ServiceLists()).EnumerateArray().ToDictionary(
        l => l.GetProperty("name").GetString()!, l => l.TryGetProperty("recipe", out var recipe) ? recipe.GetString() : null);

    [Fact]
    public void AListWithoutARecipeGetsTheGeneralOneAndAListWithOneGetsItsOwn()
    {
        var general = Answer(_tools.RecipeGet("05.새벽예배"));
        Assert.Equal("# 일반예배", general.GetProperty("markdown").GetString());
        Assert.True(general.GetProperty("general").GetBoolean());
        Assert.False(general.TryGetProperty("settings", out _));
        Assert.Contains(general.GetProperty("missing").EnumerateArray(), m => m.GetString()!.Contains("05.새벽예배.json"));

        var own = Answer(_tools.RecipeGet("01.주일예배"));
        Assert.Equal("# 주일예배", own.GetProperty("markdown").GetString());
        Assert.False(own.TryGetProperty("general", out _));

        // The general text by its own name, for a list whose first settings file is there and its text is not yet.
        Assert.Equal("# 일반예배", Answer(_tools.RecipeGet(General)).GetProperty("markdown").GetString());
    }

    // One of the two files is enough for a recipe of its own, as before.
    [Fact]
    public void AListWithOnlyItsSettingsHasItsOwnRecipe()
    {
        Recipe("05.새벽예배.json", """{ "editableFiles": [] }""");
        var own = Answer(_tools.RecipeGet("05.새벽예배"));
        Assert.False(own.TryGetProperty("general", out _));
        Assert.False(own.TryGetProperty("markdown", out _));
        Assert.Equal("own", Lists()["05.새벽예배"]);
    }

    [Fact]
    public void ANameThatIsNoListOrAPcWithoutTheGeneralRecipeIsRefused()
    {
        Assert.Contains("no recipe", Assert.Throws<McpException>(() => _tools.RecipeGet("05.새벽")).Message);
        File.Delete(Path.Combine(_folder.Path, @"Admin\Mcp\recipes", General + ".md"));
        Assert.Contains(General + ".md", Assert.Throws<McpException>(() => _tools.RecipeGet("05.새벽예배")).Message);
    }

    [Fact]
    public void ServiceListsSaysWhichListHasItsOwnRecipe()
    {
        _folder.File(@"Admin\WorshipLists\Json\09.깨진목록.json", "{ broken");
        Assert.Equal(new Dictionary<string, string?> { ["01.주일예배"] = "own", ["05.새벽예배"] = "general", ["09.깨진목록"] = "general" }, Lists());
    }

    // A text file two lists show: changing it for one service changes the other's screen, so the row names the other list.
    [Fact]
    public void ATextRowNamesTheOtherListsThatHoldTheSameFile()
    {
        string shared = _folder.File("찬송.txt", "x"), own = _folder.File("기도.txt", "x");
        List("04.송구영신", shared, own);
        List("04.성탄예배", shared.ToUpperInvariant(), shared);
        _folder.File(@"Admin\WorshipLists\Json\09.깨진목록.json", "{ broken");
        var rows = Answer(_tools.ServiceListGet("04.송구영신")).GetProperty("rows");
        Assert.Equal("04.성탄예배", Assert.Single(rows[0].GetProperty("alsoIn").EnumerateArray()).GetString());
        Assert.False(rows[1].TryGetProperty("alsoIn", out _));
    }

    // The save still needs the list's own settings file, and says that the operator approves one first.
    [Fact]
    public void AListWithoutItsOwnSettingsFileIsNotSavedAndTheAnswerSaysWhatComesFirst()
    {
        using var root = new WriteRoot();
        string list = root.List(new ServiceListEntry("T1", root.Folder.File("a.txt", "x"), "", ""));
        root.Folder.File(@"Admin\Mcp\recipes\일반예배.md", "# 일반예배");
        root.Folder.File(@"Admin\Mcp\recipes\일반예배.json", """{ "editableFiles": [] }""");
        string sha = Bytes.Sha(list), stamp = root.Reader.ServiceListGet("01.주일예배").Stamp;
        string message = Assert.Throws<McpException>(() => root.Tools.ServiceListSave("01.주일예배", stamp, [new(Keep: 0), new(Keep: 0)])).Message;
        Assert.Contains("no recipe", message);
        Assert.Contains("operator", message);
        Assert.Contains("01.주일예배.json", message);
        Assert.Equal(sha, Bytes.Sha(list));
    }
}
