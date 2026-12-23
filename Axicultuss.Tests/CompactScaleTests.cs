#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Axicultus.Tests;

/// <summary>
/// a061: one compact type and control scale for both apps. Here: the default font every form scales from (Segoe UI
/// 8.25 pt = 11 DIP), toolbar pictures at 20 and menu pictures at 16, and no designer font of another family.
/// </summary>
public class CompactScaleTests
{
    [Fact]
    public void TheDefaultFontIsSegoeUi11Dip()
    {
        Assert.Equal("Segoe UI", Program.UiFontName);
        Assert.Equal(8.25f, Program.UiFontSize);
        Assert.Equal(11f, Program.UiFontSize * 96 / 72);
    }

    [Fact]
    public void TheHarnessStartsTheAppWithTheSameFont()
    {
        // The harness drives FrmMain without Program.Main: it must apply the font as Program.Main does, or its pictures
        // and checks see another scale than the app.
        string harness = File.ReadAllText(Path.Combine(RepoRoot(), "tools", "AxicultussHarness", "Program.cs"));
        string program = File.ReadAllText(Path.Combine(RepoRoot(), "Axicultuss", "Forms", "Program.cs"));
        Assert.Contains("Program.ApplyUiFont()", harness);
        Assert.Contains("ApplyUiFont();", program);
    }

    private static IEnumerable<(string File, string Text)> Designers() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "Axicultuss", "Forms"), "*.Designer.cs")
            .Select(path => (Path.GetFileName(path), File.ReadAllText(path)));

    [Fact]
    public void ToolbarsShowPicturesAt20AndMenusAt16()
    {
        var wrong = new List<string>();
        foreach (var (file, text) in Designers())
        {
            var kinds = Regex.Matches(text, @"(?:this\.)?(\w+) = new (?:System\.Windows\.Forms\.)?(ToolStrip|ContextMenuStrip|MenuStrip|StatusStrip)\(")
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            foreach (Match size in Regex.Matches(text, @"(?:this\.)?(\w+)\.ImageScalingSize = new (?:System\.Drawing\.)?Size\((\d+), (\d+)\)"))
            {
                string kind = kinds.GetValueOrDefault(size.Groups[1].Value, "?");
                int expected = kind == "ToolStrip" ? 20 : 16;
                if (size.Groups[2].Value != expected.ToString() || size.Groups[3].Value != expected.ToString())
                    wrong.Add($"{file}: {size.Groups[1].Value} ({kind}) {size.Groups[2].Value}x{size.Groups[3].Value}, expected {expected}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void DesignerFontsAreSegoeUi()
    {
        var wrong = Designers()
            .SelectMany(designer => Regex.Matches(designer.Text, @"(\w+)\.Font = new (?:System\.Drawing\.)?Font\(""([^""]+)""")
                .Where(m => !m.Groups[2].Value.StartsWith("Segoe UI", StringComparison.Ordinal))
                .Select(m => $"{designer.File}: {m.Groups[1].Value} {m.Groups[2].Value}"))
            .ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // a066: fonts made in code (not in a designer file) with a family and a size written out are on the same scale:
    // Segoe UI at 10, 11, 12 or 14 DIP (7.5, 8.25, 9, 10.5 pt). Lyrics fonts sized from the settings are not literal.
    [Fact]
    public void CodeFontsAreOnTheScale()
    {
        string[] sizes = ["7.5", "8.25", "9", "10.5"];
        var wrong = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "Axicultuss", "Forms"), "*.cs")
            .Where(path => !path.EndsWith(".Designer.cs", StringComparison.Ordinal))
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), @"new (?:System\.Drawing\.)?Font\(""([^""]+)"",\s*([\d.]+)f?\b")
                .Where(m => m.Groups[1].Value != "Segoe UI" || !sizes.Contains(m.Groups[2].Value))
                .Select(m => $"{Path.GetFileName(path)}: {m.Value}"))
            .ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    internal static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Axicultus.sln")))
                return dir.FullName;
        throw new InvalidOperationException($"Axicultus.sln is not above {AppContext.BaseDirectory}: run the tests from the repo's own bin.");
    }
}
