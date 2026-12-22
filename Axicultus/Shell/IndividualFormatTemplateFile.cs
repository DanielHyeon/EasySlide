using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Shell;

/// <summary>
/// FrmMain Ind_LoadTemplate/Ind_SaveTemplate 호환 .est 파일의 ListHeader/FormatData 를 읽고 쓴다.
/// </summary>
public static class IndividualFormatTemplateFile
{
    public static string DialogFilter => UiText.Get(nameof(IndividualFormatTemplateFile), "DialogFilter");

    public static string LoadFormatData(string filePath)
    {
        // Axicultuss' list window makes a template by copying the list file, which is JSON (FrmManageItemLists.SaveTemplateBtn_Click).
        var text = File.ReadAllText(filePath);
        if (text.AsSpan().TrimStart().StartsWith("{"))
        {
            try { return Axicultus.Module.ServiceListDocument.ReadJson(text).FormatData ?? string.Empty; }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException)
            {
                throw new IOException(ex.Message, ex); // both callers report an IOException as a file that cannot be read
            }
        }

        var document = XDocument.Load(filePath, LoadOptions.PreserveWhitespace);
        var header = document.Descendants("ListHeader").FirstOrDefault();
        return header?.Element("FormatData")?.Value ?? string.Empty;
    }

    public static void SaveFormatData(string filePath, string? formatData)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(
                "Axicultus",
                new XElement(
                    "ListItem",
                    new XElement(
                        "ListHeader",
                        new XElement("SystemID", "Axicultus"),
                        new XElement("FormatData", formatData ?? string.Empty),
                        new XElement("Notes", string.Empty)))));

        var settings = new XmlWriterSettings
        {
            Encoding = Encoding.UTF8,
            Indent = true,
        };

        using var writer = XmlWriter.Create(filePath, settings);
        document.Save(writer);
    }
}
