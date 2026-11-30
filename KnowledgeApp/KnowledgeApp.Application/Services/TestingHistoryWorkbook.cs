using System.Globalization;
using System.IO.Compression;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace KnowledgeApp.Application.Services;

public static class TestingHistoryWorkbook
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxRows = 5000;
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly string[] Headers = ["Номер группы", "Год", "Семестр"];

    public static byte[] CreateTemplate()
    {
        using var buffer = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(buffer, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var worksheet = workbook.AddNewPart<WorksheetPart>();
            worksheet.Worksheet = new Worksheet(
                new Columns(new Column { Min = 1, Max = 3, Width = 22, CustomWidth = true }),
                new SheetData(
                    new Row(Headers.Select(TextCell)),
                    new Row(TextCell("241-361"), new Cell { CellValue = new CellValue("2025") }, TextCell("Весна"))));
            workbook.Workbook.AppendChild(new Sheets(new Sheet
            {
                Id = workbook.GetIdOfPart(worksheet), SheetId = 1, Name = "История тестирований"
            }));
        }
        return buffer.ToArray();
    }

    internal static IReadOnlyList<HistoryImportRow> Read(Stream file, CancellationToken ct)
    {
        try
        {
            // Ограничиваем также распакованный объём файла, так как XLSX является ZIP-архивом.
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true))
                if (zip.Entries.Count > 256 || zip.Entries.Sum(e => e.Length) > 24 * 1024 * 1024)
                    throw new ArgumentException("Файл Excel слишком большой после распаковки.");
            file.Position = 0;
            using var document = SpreadsheetDocument.Open(file, false, new OpenSettings { MaxCharactersInPart = 8_000_000 });
            var workbook = document.WorkbookPart;
            var sheet = workbook?.Workbook.Sheets?.Elements<Sheet>().FirstOrDefault();
            if (workbook is null || sheet?.Id?.Value is not string sheetId
                || workbook.GetPartById(sheetId) is not WorksheetPart worksheet)
                throw new ArgumentException("В файле Excel нет листа с историей.");
            var sharedStrings = workbook.SharedStringTablePart?.SharedStringTable.Elements<SharedStringItem>()
                .Select(s => s.InnerText).ToArray() ?? [];
            var rows = worksheet.Worksheet.GetFirstChild<SheetData>()?.Elements<Row>() ?? [];
            return ReadRows(rows, sharedStrings, ct);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or XmlException
            or OpenXmlPackageException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new ArgumentException("Не удалось прочитать файл Excel. Используйте скачанный шаблон .xlsx.", e);
        }
    }

    private static IReadOnlyList<HistoryImportRow> ReadRows(IEnumerable<Row> rows, string[] sharedStrings, CancellationToken ct)
    {
        var entries = new List<HistoryImportRow>();
        var hasHeader = false;
        var rowCount = 0;
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            rowCount++;
            var number = row.RowIndex?.Value ?? (uint)rowCount;
            var values = new string[Headers.Length];
            Array.Fill(values, string.Empty);
            var column = 0;
            foreach (var cell in row.Elements<Cell>())
            {
                if (cell.CellReference?.Value is string reference)
                {
                    // Нужны только A, B, C. Ячейки правее могут содержать заметки автора файла.
                    var first = reference.Length >= 2 && char.IsAsciiDigit(reference[1]) ? reference[0] - 'A' : values.Length;
                    column = first < 0 ? values.Length : first;
                }
                if (column < values.Length)
                    values[column] = ReadCell(cell, sharedStrings, number);
                column++;
            }
            if (values.All(string.IsNullOrWhiteSpace)) continue;
            if (!hasHeader)
            {
                if (!values.SequenceEqual(Headers, StringComparer.OrdinalIgnoreCase))
                    throw new ArgumentException("Ожидаются столбцы «Номер группы», «Год» и «Семестр». Скачайте шаблон.");
                hasHeader = true;
                continue;
            }
            if (entries.Count == MaxRows)
                throw new ArgumentException($"В одном файле допускается не больше {MaxRows} записей.");
            var (group, yearText, semesterText) = (values[0], values[1], values[2]);
            var part = semesterText.ToLowerInvariant() switch
            {
                "1" or "весна" or "весенний" => 1,
                "2" or "осень" or "осенний" => 2,
                _ => 0
            };
            if (group.Length is 0 or > 50 || !int.TryParse(yearText, NumberStyles.None, CultureInfo.InvariantCulture, out var year)
                || year is < 1000 or > 9999 || part == 0)
                throw new ArgumentException($"Строка {number}: заполните номер группы, четырёхзначный год и семестр (Весна или Осень).");
            entries.Add(new(number, group, year, part));
        }
        if (entries.Count == 0)
            throw new ArgumentException("В файле нет записей о тестированиях.");
        return entries;
    }

    private static string ReadCell(Cell cell, string[] sharedStrings, uint row)
    {
        if (cell.CellFormula is not null || cell.DataType?.Value == CellValues.Error)
            throw new ArgumentException($"Строка {row}: укажите обычные значения без формул и ошибок.");
        var value = cell.CellValue?.Text ?? cell.InlineString?.InnerText ?? string.Empty;
        if (cell.DataType?.Value == CellValues.SharedString)
        {
            if (!int.TryParse(value, out var index) || index < 0 || index >= sharedStrings.Length)
                throw new ArgumentException($"Строка {row}: повреждено текстовое значение в Excel.");
            value = sharedStrings[index];
        }
        return value.Trim();
    }

    private static Cell TextCell(string text) => new()
    {
        DataType = CellValues.InlineString,
        InlineString = new InlineString(new Text(text))
    };
}

internal sealed record HistoryImportRow(uint Number, string GroupNumber, int Year, int Part);
