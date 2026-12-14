using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The app sources the server compiles in (linked in Axicultus.Mcp.csproj) open SQLite only through the server's
/// read-only SqliteFile; none of them may make a connection of its own.</summary>
public class LinkedSourcesTests
{
    private static string Project()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "Axicultus.Mcp", "Axicultus.Mcp.csproj");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("Axicultus.Mcp.csproj is not above the test folder.");
    }

    [Fact]
    public void LinkedAppSourcesOpenSqliteOnlyThroughTheReadOnlyShim()
    {
        string project = Project();
        var linked = XDocument.Load(project).Descendants("Compile").Where(c => c.Attribute("Link") is not null)
            .Select(c => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, (string)c.Attribute("Include")!))).ToList();
        Assert.Contains(linked, f => f.EndsWith("BibleRepository.cs", StringComparison.Ordinal));
        var connectionMade = new Regex(@"new\s+[\w.]*Sql\w*Connection\s*\(|Sql\w*Factory|CreateConnection\s*\(", RegexOptions.IgnoreCase);
        foreach (string file in linked)
        {
            Assert.True(File.Exists(file), file);
            var match = connectionMade.Match(File.ReadAllText(file));
            Assert.False(match.Success, $"{Path.GetFileName(file)} makes a connection itself: {match.Value}");
        }
        // The shim the linked files call is the server's own: read-only, never creating a file.
        Assert.Equal(typeof(SqliteReadOnly).Assembly, typeof(Axicultus.Wpf.Library.SqliteFile).Assembly);
    }
}
