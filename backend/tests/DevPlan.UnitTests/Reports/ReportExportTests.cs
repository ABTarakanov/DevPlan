using System.IO.Compression;
using System.Text;
using DevPlan.Api.Reports;

namespace DevPlan.UnitTests.Reports;

public sealed class ReportExportTests
{
    [Fact]
    public void Csv_starts_with_bom_and_escapes_delimiters()
    {
        var bytes = ReportExport.Csv(
        [
            new ReportSheet("Проект; тест", [["a;b", "say \"hi\"", "line\nbreak"]]),
        ]);

        Assert.Equal(
            [0xEF, 0xBB, 0xBF],
            bytes.Take(3).ToArray());
        var text = Encoding.UTF8.GetString(bytes[3..]);
        Assert.Contains("Проект; тест", text);
        Assert.Contains("\"a;b\"", text);
        Assert.Contains("\"say \"\"hi\"\"\"", text);
        Assert.Contains("\"line", text);
    }

    [Fact]
    public void Xlsx_is_a_zip_with_workbook_and_sheet()
    {
        var bytes = ReportExport.Xlsx(
        [
            new ReportSheet("Проект", [["Поле", "Значение"], ["Токены", "1 000"]]),
        ]);

        Assert.True(ReportExport.IsZip(bytes));
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("xl/workbook.xml"));
        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var reader = new StreamReader(sheet!.Open(), Encoding.UTF8);
        var xml = reader.ReadToEnd();
        Assert.Contains("Токены", xml);
        Assert.Contains("inlineStr", xml);
    }
}
