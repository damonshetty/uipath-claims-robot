using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace ClaimsRobot.Core.Tests;

/// <summary>
/// Reads the sample workbooks far enough to check the sheets the robot depends on.
/// It understands inline strings and shared strings, which is what the generator writes.
/// </summary>
internal static class WorkbookReader
{
    public static IReadOnlyList<Dictionary<string, string>> ReadSheet(string path, string sheetName)
    {
        using var archive = ZipFile.OpenRead(path);
        var shared = ReadSharedStrings(archive);
        var sheetPath = ResolveSheetPath(archive, sheetName);
        var sheet = Load(archive, sheetPath);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var rows = sheet.Descendants(ns + "row").ToList();
        if (rows.Count == 0) return new List<Dictionary<string, string>>();

        var headers = Cells(rows[0], ns, shared);
        var result = new List<Dictionary<string, string>>();
        foreach (var row in rows.Skip(1))
        {
            var values = Cells(row, ns, shared);
            if (values.All(string.IsNullOrWhiteSpace)) continue;
            var record = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < headers.Count; index++)
            {
                var header = headers[index];
                if (string.IsNullOrWhiteSpace(header)) continue;
                record[header] = index < values.Count ? values[index] : "";
            }

            result.Add(record);
        }

        return result;
    }

    private static List<string> Cells(XElement row, XNamespace ns, IReadOnlyList<string> shared)
    {
        var values = new List<string>();
        foreach (var cell in row.Elements(ns + "c"))
        {
            var reference = (string?)cell.Attribute("r") ?? "";
            var column = ColumnIndex(reference);
            while (values.Count < column) values.Add("");
            values.Add(CellText(cell, ns, shared));
        }

        return values;
    }

    private static string CellText(XElement cell, XNamespace ns, IReadOnlyList<string> shared)
    {
        var type = (string?)cell.Attribute("t") ?? "";
        if (type == "inlineStr")
        {
            return string.Concat(cell.Descendants(ns + "t").Select(node => node.Value));
        }

        var raw = cell.Element(ns + "v")?.Value ?? "";
        if (type == "s" && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < shared.Count)
        {
            return shared[index];
        }

        return raw;
    }

    private static int ColumnIndex(string reference)
    {
        var column = 0;
        foreach (var character in reference)
        {
            if (!char.IsLetter(character)) break;
            column = (column * 26) + (char.ToUpperInvariant(character) - 'A' + 1);
        }

        return Math.Max(0, column - 1);
    }

    private static List<string> ReadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry == null) return new List<string>();
        var document = Load(archive, entry.FullName);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        return document.Descendants(ns + "si").Select(item => string.Concat(item.Descendants(ns + "t").Select(node => node.Value))).ToList();
    }

    private static string ResolveSheetPath(ZipArchive archive, string sheetName)
    {
        var workbook = Load(archive, "xl/workbook.xml");
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var sheet = workbook.Descendants(ns + "sheet").First(item => (string?)item.Attribute("name") == sheetName);
        var relationshipId = (string?)sheet.Attribute(rel + "id") ?? throw new InvalidOperationException("Sheet has no relationship.");
        var relationships = Load(archive, "xl/_rels/workbook.xml.rels");
        XNamespace relNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        var target = relationships.Descendants(relNs + "Relationship").First(item => (string?)item.Attribute("Id") == relationshipId).Attribute("Target")!.Value;
        return "xl/" + target.TrimStart('/');
    }

    private static XDocument Load(ZipArchive archive, string path)
    {
        var entry = archive.GetEntry(path) ?? throw new FileNotFoundException(path);
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }
}
