using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>
/// The recipes in the repo (Axicultus.Mcp\Recipes) against the server, without the real data: each .json is read by the
/// server's own readers, each tool a recipe names exists, and every writing tool is covered by the Sunday recipe.
/// </summary>
public sealed class RecipeFilesTests
{
    private static readonly string[] Lists = ["01.주일예배", "03.수요예배", "04.성탄예배", "04.송구영신", "07.금요예배"];

    // The recipe of every list that has none of its own: a text only (a settings file is each list's own).
    private const string General = "일반예배";
    private static readonly string[] Texts = [.. Lists, General];

    // pptx_edit operation names, written like tool names in the recipes.
    private static readonly string[] PptxOperations = ["set_text", "duplicate_slide", "delete_slide", "move_slide",
        "insert_picture", "replace_picture", "move_picture", "remove_picture", "picture_slide"];

    // Writing tools the Sunday recipe need not name, each with its reason.
    private static readonly Dictionary<string, string> NotInSundayRecipe = new()
    {
        ["service_file_add"] = "The Sunday files stay in one folder; the yearly services copy theirs into a new one.",
        ["picture_deck_create"] = "The Sunday list has no picture row, and its recipe no service folder.",
        ["design_draft"] = "Only a special service gets a new design; without redesignFiles the tool is refused.",
        ["design_apply"] = "As design_draft."
    };

    private static string RepoRecipes()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string recipes = Path.Combine(folder.FullName, "Axicultus.Mcp", "Recipes");
            if (File.Exists(Path.Combine(folder.FullName, "Axicultus.Mcp", "Axicultus.Mcp.csproj")) && Directory.Exists(recipes)) return recipes;
        }
        throw new InvalidOperationException("Axicultus.Mcp\\Recipes is not above " + AppContext.BaseDirectory);
    }

    private static Dictionary<string, McpServerToolAttribute> ServerTools() =>
        typeof(ReadTools).Assembly.GetTypes().Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods()).Select(m => m.GetCustomAttribute<McpServerToolAttribute>())
            .OfType<McpServerToolAttribute>().ToDictionary(a => a.Name!);

    /// <summary>The names a recipe uses as a tool or pptx_edit operation: a code span that is a snake_case name, or a name
    /// followed by "(" (`backups()`). Other code spans (file names, JSON, field names) are not names of tools.</summary>
    private static List<string> NamedTools(string markdown) =>
        Regex.Matches(markdown, "`([^`\n]+)`").Select(m => Regex.Match(m.Groups[1].Value, @"^([a-z]+(?:_[a-z]+)*)(\(|$)"))
            .Where(m => m.Success && (m.Groups[1].Value.Contains('_') || m.Groups[2].Value == "(")).Select(m => m.Groups[1].Value).ToList();

    [Fact]
    public void TheRepoHoldsEachRecipeAsMarkdownAndJsonAndTheGeneralText()
    {
        string recipes = RepoRecipes();
        Assert.Equal(Lists.SelectMany(l => new[] { l + ".json", l + ".md" }).Append(General + ".md").Order(StringComparer.Ordinal),
            Directory.EnumerateFiles(recipes).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheBuildCopiesTheRecipesUnchanged()
    {
        string recipes = RepoRecipes();
        string output = Path.Combine(Path.GetDirectoryName(typeof(ReadTools).Assembly.Location)!, "Recipes");
        Assert.All(Directory.EnumerateFiles(recipes), file =>
            Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(output, Path.GetFileName(file)))));
    }

    [Fact]
    public void EveryRecipeIsReadByTheServerWithWordsAndAnEmptyEditableList()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(folder.Path);
        foreach (string recipeFile in Directory.EnumerateFiles(RepoRecipes()))
            File.Copy(recipeFile, Path.Combine(Directory.CreateDirectory(root.RecipesFolder).FullName, Path.GetFileName(recipeFile)));
        var tools = new ReadTools(root);
        foreach (string list in Lists)
        {
            var recipe = tools.RecipeGet(list);
            Assert.Empty(recipe.Missing);
            Assert.False(string.IsNullOrWhiteSpace(recipe.Markdown), list);
            var settings = Assert.IsType<JsonElement>(recipe.Settings);
            Assert.Equal(list == "04.성탄예배" ? ["editableFiles", "redesignFiles", "tablesContaining"] : new[] { "editableFiles", "tablesContaining" }, settings.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            // The paths differ per PC; they are filled in on each PC with the operator's approval.
            Assert.Equal(0, settings.GetProperty("editableFiles").GetArrayLength());
            if (settings.TryGetProperty("redesignFiles", out var redesign)) Assert.Equal(0, redesign.GetArrayLength());
            string[] words = settings.GetProperty("tablesContaining").EnumerateArray().Select(w => w.GetString()!).ToArray();
            Assert.NotEmpty(HwpReader.Words(words, wholeDocument: false)!); // the server's own check of the words
            Assert.Equal(words.Length, HwpReader.Words(words, wholeDocument: false)!.Length);
        }
        // The writing tools read every recipe .json for editableFiles: none is skipped as unreadable.
        string file = folder.File("x.txt", "x");
        var refused = Assert.Throws<McpException>(() => new JobStore(root, () => false).Editable(file));
        Assert.Contains("not in the editableFiles", refused.Message);
        Assert.DoesNotContain("Not read", refused.Message);
    }

    // The yearly services tell of the tool and the key that lets it; the key itself is each PC's own, in no repo recipe (above).
    [Fact]
    public void TheYearlyRecipesTellHowTheYearFolderIsFilled() =>
        Assert.All(["04.성탄예배", "04.송구영신"], name =>
        {
            string markdown = File.ReadAllText(Path.Combine(RepoRecipes(), name + ".md"));
            Assert.Contains("service_file_add", NamedTools(markdown));
            Assert.Contains("`serviceFolder`", markdown);
        });

    // The general text sends files through service_file_add: the settings file it proposes has the key for it, the tool comes
    // before the list is saved, and its files are named among those a restore leaves.
    [Fact]
    public void TheGeneralRecipeProposesAndOrdersTheCopyOfFiles()
    {
        string markdown = File.ReadAllText(Path.Combine(RepoRecipes(), General + ".md")).ReplaceLineEndings("\n");
        using var proposed = JsonDocument.Parse(Regex.Match(markdown, "```json\n(.*?)```", RegexOptions.Singleline).Groups[1].Value);
        Assert.Equal(["tablesContaining", "editableFiles", "serviceFolder"], proposed.RootElement.EnumerateObject().Select(p => p.Name));
        string writing = markdown[markdown.IndexOf("## 7.", StringComparison.Ordinal)..];
        Assert.InRange(writing.IndexOf("`service_file_add`", StringComparison.Ordinal), 0, writing.IndexOf("`service_list_save", StringComparison.Ordinal));
        Assert.All(Texts.Where(t => File.ReadAllText(Path.Combine(RepoRecipes(), t + ".md")).Contains("service_file_add")), name =>
            Assert.Contains("`service_file_add`", File.ReadAllLines(Path.Combine(RepoRecipes(), name + ".md")).Single(l => l.StartsWith("되돌리기:", StringComparison.Ordinal))));
    }

    // A photo cell of a sermon manuscript is a picture slide in every recipe with a sermon deck; the file is the one the
    // operator names, never one searched for.
    [Fact]
    public void APhotoCellOfTheManuscriptBecomesAPictureSlideWithTheOperatorsFile() =>
        Assert.All(["01.주일예배", "04.성탄예배", "04.송구영신", General], name =>
        {
            string markdown = File.ReadAllText(Path.Combine(RepoRecipes(), name + ".md"));
            Assert.Contains("`사진)` 칸", markdown);
            Assert.Contains("picture_slide", markdown);
            Assert.Contains("replace_picture", NamedTools(markdown));
            Assert.Contains("인터넷에서 찾", markdown);
            Assert.Contains("설명은 원고에 있을 때만", markdown);
            Assert.DoesNotContain("운영자가 PowerPoint에서 한다", markdown);
            Assert.DoesNotContain("장으로 만들지 않는다. 사진", markdown);
        });

    // The slide picture_slide makes with a caption has a box of text: known again the next time, and its words changed with the picture.
    [Fact]
    public void APhotoSlideWithACaptionIsKnownAndItsCaptionChangedInTheSameWordsEverywhere()
    {
        string[] Lines(string name) => [.. File.ReadAllLines(Path.Combine(RepoRecipes(), name + ".md")).Where(l => l.StartsWith("- **사진 장 알아보기.**", StringComparison.Ordinal) || l.StartsWith("- **사진을 바꿀 때의 설명.**", StringComparison.Ordinal))];
        string[] first = Lines(General);
        Assert.Equal(2, first.Length);
        Assert.Contains("`Caption 3`", first[0]);
        Assert.Contains("`set_text`", first[1]);
        Assert.All(["01.주일예배", "04.성탄예배", "04.송구영신"], name => Assert.Equal(first, Lines(name)));
        Assert.All(Texts, name => Assert.DoesNotContain("글이 없고 사진만 있다", File.ReadAllText(Path.Combine(RepoRecipes(), name + ".md"))));
        Assert.Contains("a caption on the slide is not changed", typeof(WriteTools).GetMethod(nameof(WriteTools.PptxEdit))!.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()!.Description, StringComparison.OrdinalIgnoreCase);
    }

    // The refusals the recipes explain are quoted as the server writes them.
    [Fact]
    public void TheRefusalsOfAPhotoAreQuotedAsTheServerWritesThem()
    {
        string code = string.Concat(new[] { "PictureFile.cs", "PptxEditor.cs", "PptxEditor.Pictures.cs", "DeckLimits.cs", "JobStore.cs" }.Select(f => File.ReadAllText(Path.Combine(RepoRecipes(), "..", f))));
        string[]? first = null;
        foreach (string name in new[] { "01.주일예배", General })
        {
            string table = Regex.Match(File.ReadAllText(Path.Combine(RepoRecipes(), name + ".md")), @"\| 답의 글 \|.*?\n\r?\n", RegexOptions.Singleline).Value;
            string[] quoted = [.. Regex.Matches(table, @"^\| `([^`]+)` \|", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];
            Assert.Equal(12, quoted.Length);
            Assert.All(quoted, text => Assert.Contains(text, code));
            Assert.Equal(first ??= quoted, quoted);
        }
    }

    // The new design of a special service: one sample first, every draft, the approval, then the change and its pictures; its
    // decks named without the sermon; 송구영신 opens none and leaves 신년선포 to the operator.
    [Fact]
    public void TheYearlyRecipesTellHowADeckIsRedesigned()
    {
        string Part(string name) => File.ReadAllText(Path.Combine(RepoRecipes(), name + ".md")).ReplaceLineEndings("\n").Split("\n## 8. PPT의 새 디자인\n")[1];
        string christmas = Part("04.성탄예배"), newYear = Part("04.송구영신");
        int at = 0;
        foreach (string step in new[] { "**견본 한 장.**", "`design_draft(list, deck, draft, job)`", "**나머지 초안.**", "**승인.**", "**적용.**", "`design_apply(list, deck, job, operatorApproved: true)`", "**확인.**", "`pptx_render`" })
            Assert.True((at = christmas.IndexOf(step, at, StringComparison.Ordinal)) >= 0, step);
        string named = Assert.Single(christmas.Split('\n'), l => l.StartsWith("- 고를 수 있는 PPT(제안)", StringComparison.Ordinal));
        Assert.Equal(["성탄예배-1부.pptx", "성탄축하잔치.pptx", "연합찬양대.pptx", "6.합심기도.pptx"], Regex.Matches(named, "`([^`]+)`").Select(m => m.Groups[1].Value));
        Assert.Contains("운영자에게 묻는다", named);
        Assert.Contains("`한컴 말랑말랑 Bold`", christmas);
        Assert.Contains("방송 PC", christmas);
        Assert.Contains("설교는 새로 디자인하지 않는다", christmas);
        Assert.Contains("한 장도 건너뛰지 않는다", christmas);
        Assert.Contains("같은 `job`에서 먼저 고친 올해의 글도 PPT에서 사라지고", christmas); // the restore takes the words back too
        Assert.Contains("`신년선포.pptx`는 운영자가 따로 말할 때까지 뺀다", newYear);
        Assert.Contains("`redesignFiles`가 없다", newYear);
        Assert.Contains("`redesignFiles`", File.ReadAllText(Path.Combine(RepoRecipes(), General + ".md")));
        // The refusals are quoted as the server writes them.
        string code = string.Concat(new[] { "DesignTools.cs", "DesignDraft.cs", "JobStore.cs" }.Select(f => File.ReadAllText(Path.Combine(RepoRecipes(), "..", f))));
        string[] quoted = [.. Regex.Matches(christmas, @"^\| `([^`]+)` \|", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];
        Assert.Equal(24, quoted.Length);
        Assert.Contains("is open in another program", quoted);
        Assert.All(quoted, text => Assert.Contains(text, code));
    }

    // The design tools may be switched off (service-prep.json, designTools): wherever a recipe tells of the new design, it says
    // in the same words what the agent does then.
    [Fact]
    public void EveryRecipeOfANewDesignSaysWhatToDoWhileTheToolsAreOff()
    {
        const string rule = "서버에 `design_draft`가 없으면 새 디자인 도구가 이 버전에서 꺼져 있는 것이다. 운영자에게 그렇게 알린다. 서버의 다른 도구로 돌아서 디자인을 바꾸지 않는다. " +
                            "운영자가 도구 없이 직접 새로 디자인해 달라고 따로 부탁하지 않으면 PPT를 그대로 둔다.";
        string[] telling = [.. Texts.Where(t => File.ReadAllText(Path.Combine(RepoRecipes(), t + ".md")).Contains("새 디자인"))];
        Assert.Equal(["04.성탄예배", "04.송구영신", General], telling);
        Assert.All(telling, name => Assert.Contains(rule, File.ReadAllText(Path.Combine(RepoRecipes(), name + ".md"))));
    }

    // Where a recipe reads alsoIn, it also says which lists the answer could not compare.
    [Fact]
    public void ARecipeThatReadsAlsoInTellsOfTheListsNotCompared() =>
        Assert.All([General, "04.성탄예배", "04.송구영신"], name =>
            Assert.Contains("`notCompared`", File.ReadAllLines(Path.Combine(RepoRecipes(), name + ".md")).Single(l => l.Contains("`alsoIn`", StringComparison.Ordinal))));

    // One save writes the list of both apps (a132): every recipe says in the same words, right under its saving step, what the operator sees before it.
    [Fact]
    public void EveryRecipeTellsThatBothAppsAreSavedAndTheDifferingRowsAreShownFirst()
    {
        string Rule(string name)
        {
            string[] lines = File.ReadAllLines(Path.Combine(RepoRecipes(), name + ".md"));
            return lines[Array.FindIndex(lines, l => Regex.IsMatch(l, @"^\d\. `service_list_save\(.*, otherStamp\)`")) + 1];
        }
        string rule = Rule(General);
        Assert.StartsWith("   - **두 앱에 저장한다.**", rule);
        Assert.All(new[] { "`onlyInOtherApp`", "`mediaDiffers`", "승인을 받기 전에 전·후 표에", "`otherApp: \"skip\"`", "그대로 두라고 한 경우에만" }, words => Assert.Contains(words, rule));
        Assert.All(Lists, name => Assert.Equal(rule, Rule(name)));
    }

    // A yearly service names no year: its folder and its order are the operator's of that year.
    [Fact]
    public void NoRecipeOfAYearlyServiceAndNotTheGeneralOneNamesAYear() =>
        Assert.All(["04.성탄예배", "04.송구영신", General], name => Assert.DoesNotMatch(@"20\d\d", File.ReadAllText(Path.Combine(RepoRecipes(), name + ".md"))));

    [Fact]
    public void EveryToolARecipeNamesIsAToolOfTheServer()
    {
        var tools = ServerTools();
        foreach (string list in Texts)
        {
            var named = NamedTools(File.ReadAllText(Path.Combine(RepoRecipes(), list + ".md")));
            Assert.Contains("recipe_get", named); // the scan finds the names at all
            Assert.All(named, name => Assert.True(tools.ContainsKey(name) || PptxOperations.Contains(name), $"{list}.md names `{name}`, which is not a tool of the server."));
        }
    }

    /// <summary>The property names of the records the tools answer with (and the records inside them), as C# writes them.
    /// The answers carry them in camelCase: <c>Files</c> is <c>files</c> in an answer.</summary>
    private static HashSet<string> AnswerPropertyNames() =>
        typeof(ReadTools).Assembly.GetTypes().Concat(typeof(Axicultus.Module.ServiceListDocument).Assembly.GetTypes())
            .Where(t => t.IsPublic || t.IsNestedPublic).Where(t => t.GetMethod("<Clone>$") is not null) // records
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)).Select(p => p.Name)
            .Where(n => n != "EqualityContract").ToHashSet(StringComparer.Ordinal);

    // The rehearsal agent found `Files`, `Found`, `Title` and `Reason` in the recipes where the answers say files, found,
    // title, reason. A code span that is a property name of an answer must be written as the answer writes it.
    [Fact]
    public void FieldsOfTheAnswersAreWrittenAsTheAnswersWriteThem()
    {
        var names = AnswerPropertyNames();
        Assert.Contains("Files", names); // the records are found at all
        Assert.Contains("Refitted", names);
        foreach (string list in Texts)
        {
            string markdown = File.ReadAllText(Path.Combine(RepoRecipes(), list + ".md"));
            var spans = Regex.Matches(markdown, "`([A-Za-z]+)`").Select(m => m.Groups[1].Value).ToList();
            Assert.All(spans, span => Assert.False(char.IsUpper(span[0]) && names.Contains(span),
                $"{list}.md writes `{span}`; the answers write it `{char.ToLowerInvariant(span[0])}{span[1..]}`."));
            Assert.Contains("settings", spans); // recipe_get's two lists are under settings
            Assert.Contains("found", spans);
        }
        // The score answers' fields the Sunday recipe tells the agent to read: each is named there, as an answer writes it.
        string[] scoreFields = ["order", "orderFrom", "neverSung", "verses", "lines", "lyricLine", "warnings", "lyricDrawing", "size",
                                "status", "differences", "reason", "measureCount", "notCompared", "look", "missingFaces", "note"];
        var sunday = Regex.Matches(File.ReadAllText(Path.Combine(RepoRecipes(), "01.주일예배.md")), "`([A-Za-z]+)`").Select(m => m.Groups[1].Value).ToHashSet();
        Assert.All(scoreFields, field =>
        {
            Assert.Contains(field, sunday);
            Assert.Contains(char.ToUpperInvariant(field[0]) + field[1..], names);
        });
    }

    // The rehearsal copy (tools\AxicultusMcp\New-RehearsalCopy.ps1) fills each recipe's editableFiles from its own list of
    // files; that list and the files a recipe names in its section 3 must be the same, or a rehearsal refuses an edit the
    // recipe asks for (or allows one it does not).
    // A set_text option a recipe writes ("name": true) is a field of the operation as pptx_edit takes it (camelCase); the
    // Sunday recipe asks for both on the news box and keepWords on the sermon slides, and the rules they replaced are gone.
    [Fact]
    public void TheSetTextOptionsTheRecipesWriteAreFieldsOfTheOperation()
    {
        var fields = typeof(PptxOperation).GetProperties().Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..]).ToHashSet();
        foreach (string list in Texts)
        {
            string markdown = File.ReadAllText(Path.Combine(RepoRecipes(), list + ".md"));
            Assert.All(Regex.Matches(markdown, "\"([A-Za-z]+)\": (?:true|false)").Select(m => m.Groups[1].Value),
                name => Assert.True(fields.Contains(name), $"{list}.md writes the option \"{name}\", which set_text does not take."));
        }
        string sunday = File.ReadAllText(Path.Combine(RepoRecipes(), "01.주일예배.md"));
        Assert.Contains("\"bodyUnderFirst\": true, \"keepWords\": true", sunday);
        Assert.Contains("\"keepWords\": true}", sunday);
        Assert.DoesNotContain("줄바꿈을 더하지 않는다", sunday);
        Assert.DoesNotContain("에이전트가 아는 원제를 스스로 써 넣지 않는다", sunday);
    }

    // The operator (2026-12-16): point slides start with 첫째, 둘째, 셋째 as the hand-made ones do, not with the
    // manuscript's "1. "; 행 정 is a known news category, and news under ▣중보 are not made into slides.
    [Fact]
    public void TheSundayRecipeWritesPointsAsOrdinalsAndLeavesIntercessionNewsOut()
    {
        string sunday = File.ReadAllText(Path.Combine(RepoRecipes(), "01.주일예배.md"));
        var lines = sunday.Split('\n');
        string[] ordinals = ["첫째", "둘째", "셋째", "넷째", "다섯째", "여섯째", "일곱째", "여덟째", "아홉째", "열째"];
        Assert.All(ordinals.Select((o, i) => $"{i + 1} `{o}, `"), o => Assert.Contains(o, sunday));
        // The worked point call writes the slide's text: an ordinal, not the manuscript's number; keepWords stays.
        string call = Assert.Single(lines, l => l.TrimStart().StartsWith("- 대지: `{\"op\": \"set_text\"", StringComparison.Ordinal));
        string text = Regex.Match(call, "\"paragraphs\": \\[\"([^\"]*)\"").Groups[1].Value;
        Assert.StartsWith("첫째, ", text);
        Assert.False(char.IsDigit(text[0]), text);
        Assert.Contains("\"keepWords\": true", call);
        // The rule "carried over as written" names its one exception, so the two do not contradict.
        Assert.Contains("`첫째, `", Assert.Single(lines, l => l.StartsWith("- **글은 받은 그대로 옮긴다.**", StringComparison.Ordinal)));

        // News categories: 행 정 is known (the worked row asks nothing about it); 중 보 is never a slide's category.
        Assert.Contains("`기 도`와 `행 정`", sunday);
        Assert.DoesNotContain("확인 필요", Assert.Single(lines, l => l.Contains("| `▣행정` |", StringComparison.Ordinal)));
        Assert.DoesNotContain("`중 보`", sunday);
        Assert.Contains("\"넣지 않음 (중보)\"", Assert.Single(lines, l => l.Contains("| `▣중보` |", StringComparison.Ordinal)));
        Assert.Contains("새 소식 장이 여덟 장", sunday);
    }

    // The operator's answers of 2026-12-16 to the gallery's remaining questions.
    [Fact]
    public void TheSundayRecipeFollowsTheOperatorsGalleryAnswers()
    {
        string sunday = File.ReadAllText(Path.Combine(RepoRecipes(), "01.주일예배.md"));
        string wednesday = File.ReadAllText(Path.Combine(RepoRecipes(), "03.수요예배.md"));
        var lines = sunday.Split('\n');

        // A hymn with several files: the one _PPTX.pptx is used without asking, in both recipes that pick hymns.
        foreach (string recipe in new[] { sunday, wednesday })
        {
            Assert.Contains("`_PPTX.pptx`로 끝나는 것이 꼭 하나면", recipe);
            Assert.DoesNotContain("\"제안\"으로 표시한다", recipe);
        }

        // A verse is one slide, two only below 62.5%, split by duplicating the slide itself, the later slides first.
        Assert.Contains("`fontScale`이 62500보다 작으면", sunday);
        Assert.Contains("\"두 장으로 나눔 (한 장이면 글자 n%)\"", sunday);
        Assert.Contains("{\"op\": \"duplicate_slide\", \"slide\": s, \"after\": s}", sunday);
        Assert.Contains("번호가 큰 장부터", sunday);

        // 일시: only when the part says when, and it is no longer listed as something to check.
        string ruleB = Assert.Single(lines, l => l.TrimStart().StartsWith("- b. ", StringComparison.Ordinal));
        Assert.Contains("시간이나 일자가 있는 경우", ruleB);
        Assert.Contains("`오전 10:30`", ruleB);
        Assert.DoesNotContain("일시:", Assert.Single(lines, l => l.StartsWith("- \"확인 필요\"로 적은 것", StringComparison.Ordinal)));

        // The closing slide follows the bulletin's verse: changed, not only noted.
        Assert.DoesNotContain("맺음 장은 바꾸지 않는다", sunday);
        Assert.DoesNotContain("맺음", Assert.Single(lines, l => l.StartsWith("- \"참고\":", StringComparison.Ordinal)));
        Assert.Contains("\"shapeId\": 3, \"paragraphs\": [[{\"text\": \" \", \"likeRun\": 0}, {\"text\": \"『교회가 평안하여", sunday);
        Assert.Contains("{\"text\": \"\\n\\n[행 9:31]\", \"likeRun\": 4}", sunday);
        Assert.Contains("짐작해 맞추지 않고 표에 적어 묻는다", sunday);
        // Its box has no autofit: the call shrinks the text on overflow, the table gives the size, nothing is rendered to ask.
        Assert.Contains("\"likeRun\": 4}]], \"keepWords\": true, \"shrinkOnOverflow\": true}", sunday);
        Assert.Contains("맺음 장 행에 \"글자 n%\"", sunday);
        Assert.DoesNotContain("넘치면 운영자에게 알리고 묻는다", sunday);

        // A pass sung higher or lower is transposed in the order, and only when the operator says so; a printed key change
        // belongs in the MusicXML.
        Assert.Contains("{ \"bars\": \"13-21\", \"lyricLine\": 1, \"transpose\": 1 }", sunday);
        Assert.Contains("\"마지막 후렴 반음 올림 (A → B♭)\"", sunday);
        Assert.Contains("MusicXML에 적는 것이다(`transpose`가 아니다)", sunday);
        // Passes in different keys: the table names the key change in words, the keys from the answer's order.
        Assert.Contains("구간들의 `key`가 모두 같지 않으면 그린 차례에 조가 바뀌는 곳을 운영자가 읽는 말로 적는다", sunday);

        // The space between words and the word pull are the operator's settings; the gap can add slides, and only a changed
        // slide count or a warning is told to the operator, not the lines it changed.
        Assert.Contains("`scoreLyricSize`, `scoreLyricSizeMin`, `scoreWordGap`, `scoreWordPull`은 에이전트가 바꾸지 않는다", sunday);
        Assert.Contains("음표가 촘촘한 곡은 장이 늘 수 있다", sunday);
        Assert.Contains("그 줄 수(`linesChanged`)는 운영자에게 알릴 것이 아니다", sunday);
        Assert.Contains("기본으로 글자 크기의 15%만큼 그 낱말 가운데로 모인다(설정 `scoreWordPull`, 0이면 모으지 않는다)", sunday);

        // The 3부 card's original title is searched on the web, never written from memory or invented: an original found is
        // written with its source, a Korean song's title is translated and marked as such.
        Assert.Contains("구글에서 찾아서 넣어", sunday);
        Assert.Contains("원제가 있으면 원제로 넣고, 한국곡이면 번역해서 넣어", sunday);
        Assert.Contains("**원제를 찾았으면**", sunday);
        Assert.Contains("**한국 곡이면**", sunday);
        Assert.Contains("\"번역 (한국 곡, 원제 없음)\"", sunday);
        Assert.Contains("`The Name Above Every Name`", sunday);
        Assert.DoesNotContain("외국어 원제가 없는 한국 곡이면 지어내지 않는다", sunday);
        Assert.DoesNotContain("제안 (확인 필요)", sunday);
        Assert.Contains("주보의 이름(사람 이름)은 검색어에 넣지 않는다", sunday);

        // A drawn song: the big title and the big verse numbers are in the answer, the small number is no longer shown.
        Assert.Contains("- `titleSize`:", sunday);
        Assert.Contains("- `verseNumbers`:", sunday);
        Assert.DoesNotContain("번호는 장에도 그대로 보인다", sunday);
    }

    [Fact]
    public void TheRehearsalCopyAllowsExactlyTheFilesEachRecipeNamesInItsSection3()
    {
        string repo = Path.GetDirectoryName(Path.GetDirectoryName(RepoRecipes()))!;
        string script = File.ReadAllText(Path.Combine(repo, "tools", "AxicultusMcp", "New-RehearsalCopy.ps1"));
        var editable = Regex.Matches(script, @"'(\d\d\.[^']+)'\s*=\s*(?:@\()?((?:\s*'[^']+'(?!\s*=)\s*,?)+)")
            .ToDictionary(m => m.Groups[1].Value, m => Regex.Matches(m.Groups[2].Value, "'([^']+)'").Select(f => Path.GetFileName(f.Groups[1].Value)).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(Lists.Order(StringComparer.Ordinal), editable.Keys.Order(StringComparer.Ordinal));
        foreach (string list in Lists)
        {
            string markdown = File.ReadAllText(Path.Combine(RepoRecipes(), list + ".md"));
            string section3 = Regex.Match(markdown, @"\n## 3\.(.*?)\n## 4\.", RegexOptions.Singleline).Groups[1].Value;
            var named = Regex.Matches(section3, @"`([^`]+\.(?:txt|pptx))`").Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal).ToList();
            Assert.Equal(editable[list], named);
        }
        Assert.Contains("■설교제목.txt", editable["03.수요예배"]); // Wednesday and Friday write the sermon title too
        Assert.Contains("■설교제목.txt", editable["07.금요예배"]);
    }

    [Fact]
    public void EveryWritingToolIsNamedInTheSundayRecipeOrListedWithAReason()
    {
        var writing = ServerTools().Values.Where(a => !a.ReadOnly).Select(a => a.Name!).ToList();
        Assert.Contains("service_list_save", writing); // the attributes are read at all
        var named = NamedTools(File.ReadAllText(Path.Combine(RepoRecipes(), "01.주일예배.md"))).ToHashSet();
        Assert.All(writing, tool => Assert.True(named.Contains(tool) || NotInSundayRecipe.ContainsKey(tool),
            $"The writing tool {tool} is neither in 01.주일예배.md nor in NotInSundayRecipe with a reason."));
        Assert.All(NotInSundayRecipe.Keys, tool => Assert.True(writing.Contains(tool) && !named.Contains(tool), $"NotInSundayRecipe lists {tool} without need."));
    }
}
