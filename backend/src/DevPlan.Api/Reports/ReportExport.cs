using System.IO.Compression;
using System.Text;

namespace DevPlan.Api.Reports;

/// <summary>Лист отчёта: название и строки, все ячейки — текст.</summary>
public sealed record ReportSheet(string Name, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>CSV и XLSX без внешних зависимостей: экспорт отчётов работает на стенде без NuGet.</summary>
public static class ReportExport
{
    public const string CsvContentType = "text/csv; charset=utf-8";

    public const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static byte[] Csv(IReadOnlyList<ReportSheet> sheets)
    {
        var builder = new StringBuilder();
        for (var index = 0; index < sheets.Count; index++)
        {
            var sheet = sheets[index];
            if (index > 0)
            {
                builder.AppendLine();
            }

            builder.AppendLine(sheet.Name);
            foreach (var row in sheet.Rows)
            {
                builder.AppendLine(string.Join(';', row.Select(EscapeCsv)));
            }
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(builder.ToString())];
    }

    public static byte[] Xlsx(IReadOnlyList<ReportSheet> sheets)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "[Content_Types].xml", ContentTypes(sheets.Count));
            WriteEntry(archive, "_rels/.rels", RootRelationships());
            WriteEntry(archive, "xl/workbook.xml", Workbook(sheets));
            WriteEntry(archive, "xl/_rels/workbook.xml.rels", WorkbookRelationships(sheets.Count));
            for (var index = 0; index < sheets.Count; index++)
            {
                WriteEntry(archive, $"xl/worksheets/sheet{index + 1}.xml", Worksheet(sheets[index]));
            }
        }

        return stream.ToArray();
    }

    private static string ContentTypes(int sheets)
    {
        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        builder.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        builder.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        builder.Append("""<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        for (var index = 0; index < sheets; index++)
        {
            builder.Append($"""<Override PartName="/xl/worksheets/sheet{index + 1}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        }

        builder.Append("</Types>");
        return builder.ToString();
    }

    private static string RootRelationships() =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string Workbook(IReadOnlyList<ReportSheet> sheets)
    {
        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
        for (var index = 0; index < sheets.Count; index++)
        {
            builder.Append($"""<sheet name="{EscapeXml(SheetName(sheets[index].Name, index))}" sheetId="{index + 1}" r:id="rId{index + 1}"/>""");
        }

        builder.Append("</sheets></workbook>");
        return builder.ToString();
    }

    private static string WorkbookRelationships(int sheets)
    {
        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (var index = 0; index < sheets; index++)
        {
            builder.Append($"""<Relationship Id="rId{index + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{index + 1}.xml"/>""");
        }

        builder.Append("</Relationships>");
        return builder.ToString();
    }

    private static string Worksheet(ReportSheet sheet)
    {
        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
        for (var rowIndex = 0; rowIndex < sheet.Rows.Count; rowIndex++)
        {
            builder.Append($"<row r=\"{rowIndex + 1}\">");
            foreach (var value in sheet.Rows[rowIndex])
            {
                builder.Append("<c t=\"inlineStr\"><is><t>");
                builder.Append(EscapeXml(value));
                builder.Append("</t></is></c>");
            }

            builder.Append("</row>");
        }

        builder.Append("</sheetData></worksheet>");
        return builder.ToString();
    }

    private static void WriteEntry(ZipArchive archive, string path, string content)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string SheetName(string name, int index)
    {
        var cleaned = new string(name
            .Where(character => character is not ('\\' or '/' or '?' or '*' or '[' or ']' or ':'))
            .ToArray())
            .Trim();
        if (cleaned.Length == 0)
        {
            cleaned = $"Лист {index + 1}";
        }

        return cleaned.Length <= 31 ? cleaned : cleaned[..31];
    }

    private static string EscapeCsv(string value)
    {
        if (!value.Contains(';') && !value.Contains('"') && !value.Contains('\n')
            && !value.Contains('\r'))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static string EscapeXml(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);

    /// <summary>Проверка, что собранный XLSX — корректный zip (используется тестами).</summary>
    public static bool IsZip(byte[] content) =>
        content.Length > 4 && content[0] == 'P' && content[1] == 'K';
}
