using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace OfficeLib;

/// <summary>
/// What the app needs of a deck before PowerPoint opens it, read from the .pptx itself (a138): the number of slides, their
/// size and each slide's note. While PowerPoint plays a video a note costs it 0.6 s.
/// </summary>
internal sealed class SlideNotesFile
{
    /// <summary>For each slide in order: its note's text, as PowerPoint gives it; null without a notes body.</summary>
    public List<string> Notes { get; } = [];
    public double Width { get; private init; }
    public double Height { get; private init; }

    /// <summary>Null for a file that is no readable .pptx (a .ppt, one with a password, a broken one). Never throws.</summary>
    public static SlideNotesFile Read(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            string main = Related(zip, "").First(part => part.Type == "officeDocument").Target;
            XElement presentation = Load(zip, main);
            XElement size = presentation.Elements().First(e => e.Name.LocalName == "sldSz");
            var deck = new SlideNotesFile { Width = (double)size.Attribute("cx"), Height = (double)size.Attribute("cy") };
            var slides = Related(zip, main).ToDictionary(part => part.Id, part => part.Target);
            foreach (XElement slide in presentation.Elements().Where(e => e.Name.LocalName == "sldIdLst").Elements())
            {
                string id = slide.Attributes().First(a => a.Name.LocalName == "id" && a.Name.NamespaceName != "").Value;
                string notes = Related(zip, slides[id]).FirstOrDefault(part => part.Type == "notesSlide").Target;
                deck.Notes.Add(notes == null ? null : BodyText(Load(zip, notes)));
            }
            return deck.Notes.Count > 0 ? deck : null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"SlideNotesFile: '{path}' is read by PowerPoint: {ex.Message}");
            return null;
        }
    }

    // The second placeholder of the notes page, when it is the body (as ParseVersesFromPresentation asks PowerPoint).
    private static string BodyText(XElement notes)
    {
        XElement type = notes.Descendants().Where(e => e.Name.LocalName == "ph").ElementAtOrDefault(1);
        if ((string)type?.Attribute("type") != "body") return null;
        XElement body = type.Ancestors().First(e => e.Name.LocalName == "sp").Elements().FirstOrDefault(e => e.Name.LocalName == "txBody");
        return body == null ? "" : string.Join('\r', body.Elements().Where(e => e.Name.LocalName == "p").Select(paragraph =>
            string.Concat(paragraph.Elements().Select(run => run.Name.LocalName == "br" ? "\v"
                : (string)run.Elements().FirstOrDefault(e => e.Name.LocalName == "t")))));
    }

    private static XElement Load(ZipArchive zip, string part)
    {
        using Stream stream = zip.GetEntry(part).Open();
        return XElement.Load(stream, LoadOptions.PreserveWhitespace);
    }

    // The parts that a part ("": the file) names; an outside link has no part.
    private static IEnumerable<(string Id, string Type, string Target)> Related(ZipArchive zip, string part)
    {
        int name = part.LastIndexOf('/') + 1;
        if (zip.GetEntry(part[..name] + "_rels/" + part[name..] + ".rels") == null) return [];
        return Load(zip, part[..name] + "_rels/" + part[name..] + ".rels").Elements()
            .Where(e => (string)e.Attribute("TargetMode") != "External")
            .Select(e => ((string)e.Attribute("Id"), ((string)e.Attribute("Type")).Split('/')[^1],
                Uri.UnescapeDataString(new Uri(new Uri("file:///" + part), (string)e.Attribute("Target")).AbsolutePath[1..])));
    }
}
