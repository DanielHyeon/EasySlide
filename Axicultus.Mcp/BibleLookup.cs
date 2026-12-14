using System.Data.SQLite;
using Axicultus.Core;
using Axicultus.Wpf.Library;

namespace Axicultus.Wpf.Library
{
    /// <summary>
    /// Stands in for the WPF app's SqliteFile under the linked BibleRepository: in the server every connection is
    /// read-only and never creates a file, so none of the repository's writing methods can change the data.
    /// </summary>
    internal static class SqliteFile
    {
        internal static SQLiteConnection Open(string path, bool readOnly = false) => Axicultus.Mcp.SqliteReadOnly.Open(path);
    }
}

namespace Axicultus.Mcp
{
    /// <summary>Found: the row the apps put in a service list for the passage (ItemId "B" + the selection id, Title) and
    /// the verses the output shows. Not found: Reason.</summary>
    public sealed record BibleResult(bool Found, string? ItemId, string? Title, string? Version, string? Text, string? Reason, string? Note);

    public static class BibleLookup
    {
        /// <summary>
        /// "데살로니가전서 5:8-11", "시85:1-13", "고후 1:8-11", "시 23": the book by its Korean short name, full name or the start
        /// of one name only (UnifiedSearch, as the main window's search box); chapter and verses as the Bible tab's lookup
        /// box (BibleReferenceParser). The row is built by the WPF app's BibleRepository, as when the operator selects the
        /// verses there; WinForms writes the same text (FrmMain.HB_BuildSelectionString).
        /// </summary>
        public static BibleResult Find(DataRoot root, string reference)
        {
            var repository = new BibleRepository();
            var versions = repository.GetVersions(root.Path);
            if (versions.Count == 0) return NotFound($"There is no Bible version in {Path.Combine(root.Path, @"Admin\Database\EsBiblesList.db")}.");
            string? wanted = root.ReadSettings()?.BibleVersion;
            string? note = null;
            BibleVersion? version;
            if (string.IsNullOrWhiteSpace(wanted))
            {
                version = versions[0];
                note = $"No bibleVersion in {root.SettingsFile}{(File.Exists(root.SettingsFile) ? "" : " (the file does not exist)")}: used the first version, {version.Name}.";
            }
            else
            {
                version = versions.FirstOrDefault(v => v.Name == wanted || v.FileName.Equals(wanted, StringComparison.OrdinalIgnoreCase));
                if (version is null)
                    return NotFound($"The bibleVersion '{wanted}' in {root.SettingsFile} is not one of: {string.Join(", ", versions.Select(v => v.Name))}.");
            }

            if (!File.Exists(version.FilePath)) return NotFound($"The file of {version.Name}, {version.FilePath}, does not exist.");
            var books = repository.GetBooks(version);
            if (books.Count == 0) return NotFound($"The file of {version.Name}, {version.FilePath}, has no book names (book 0, chapter 10).");
            // ParseBibleReference takes a name's place in the list as its book number: 66 places, "" where the file has no
            // name, as the WPF search box builds it (MainViewModel.FindBibleHit), so a missing name does not shift the rest.
            var names = Enumerable.Range(1, 66).Select(number => books.FirstOrDefault(book => book.Number == number)?.Name ?? "").ToList();
            if (UnifiedSearch.ParseBibleReference(reference, names) is not { } parsed)
                return NotFound($"'{reference}' is not a Bible reference with a book of {version.Name} (a Korean short or full book name, then chapter and verses).");
            if (!BibleReferenceParser.TryParse(reference, out var range))
                return NotFound($"'{reference}': the chapter and verses cannot be read.");
            // The apps write the book's name from the file into the title; without it there is no row to give.
            if (books.FirstOrDefault(b => b.Number == parsed.Book)?.Name is not { Length: > 0 } bookName)
                return NotFound($"{version.Name} ({version.FileName}) has no name for book {parsed.Book}, so the apps' title cannot be written.");

            var passage = repository.LoadBook(version, parsed.Book, showVerses: false);
            var locations = passage.Locations;
            int first = IndexOf(locations, range.StartChapter, range.StartVerse);
            int last = range.EndVerse == BibleReference.ChapterEnd
                ? FindLastIndex(locations, l => l.Chapter == range.EndChapter)
                : IndexOf(locations, range.EndChapter, range.EndVerse);
            if (first < 0) return NotFound($"{bookName} {range.StartChapter}:{range.StartVerse} is not in {version.Name}.");
            if (last < 0) return NotFound($"{bookName} {range.EndChapter}:{(range.EndVerse == BibleReference.ChapterEnd ? "" : range.EndVerse)} is not in {version.Name}.");

            if (last < first) return NotFound($"'{reference}': the passage ends before it starts.");

            // The selection the operator would drag over in the Bible tab: from the first verse's start to inside the last.
            int count = last - first + 1;
            var selection = repository.BuildSelection(version, books, passage, locations[first].Start, locations[last].Start - locations[first].Start + 1, count, count);
            if (selection.IdString.Length == 0) return NotFound($"'{reference}' selects no verses.");
            return new(true, "B" + selection.IdString, selection.Title, version.Name, repository.ExpandSelection(root.Path, selection.IdString), null, note);
        }

        private static int IndexOf(IReadOnlyList<BibleVerseLocation> locations, int chapter, int verse) =>
            FindLastIndex(locations, l => l.Chapter == chapter && l.Verse == verse);

        private static int FindLastIndex(IReadOnlyList<BibleVerseLocation> locations, Func<BibleVerseLocation, bool> match)
        {
            for (int i = locations.Count - 1; i >= 0; i--)
                if (match(locations[i])) return i;
            return -1;
        }

        private static BibleResult NotFound(string reason) => new(false, null, null, null, null, reason, null);
    }
}
