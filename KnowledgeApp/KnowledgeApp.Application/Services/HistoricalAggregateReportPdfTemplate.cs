using System.Globalization;
using iText.Kernel.Colors;
using iText.Kernel.Events;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;
using KnowledgeApp.Application.DTOs;

namespace KnowledgeApp.Application.Services;

internal static class HistoricalAggregateReportPdfTemplate
{
    private static readonly DeviceRgb HeaderColor = new(224, 222, 204);
    private static readonly DeviceRgb AlternateRowColor = new(247, 246, 238);
    private static readonly DeviceRgb MutedTextColor = new(85, 85, 85);

    public static byte[] Generate(
        HistoricalReportAggregateDto report,
        Func<(PdfFont regular, PdfFont bold)> loadFonts)
    {
        var draft = Render(report, loadFonts, null);
        var contentsPageNumbers = FindContentsPageNumbers(draft, CreateContentsEntries(report));
        return Render(report, loadFonts, contentsPageNumbers);
    }

    private static byte[] Render(
        HistoricalReportAggregateDto report,
        Func<(PdfFont regular, PdfFont bold)> loadFonts,
        IReadOnlyDictionary<string, int>? contentsPageNumbers)
    {
        using var stream = new MemoryStream();
        using (var document = new Document(new PdfDocument(new PdfWriter(stream)), PageSize.A4))
        {
            var (regularFont, boldFont) = loadFonts();
            document.SetMargins(34, 34, 32, 34);
            AddPageNumberHandler(document, regularFont);
            AddCover(document, report, regularFont, boldFont);
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddContents(document, report, regularFont, boldFont, contentsPageNumbers);
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddIntroduction(document, report, regularFont, boldFont);
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddSummary(document, report, regularFont, boldFont);
            AddFacultyResults(document, report, regularFont, boldFont);
            AddConclusions(document, report, regularFont, boldFont);
            AddAppendices(document, report, regularFont, boldFont);
            AddApprovalSheet(document, report, regularFont, boldFont);
        }

        return stream.ToArray();
    }

    private static IReadOnlyDictionary<string, int> FindContentsPageNumbers(
        byte[] pdfBytes,
        IReadOnlyList<ContentsEntry> entries)
    {
        using var pdf = new PdfDocument(new PdfReader(new MemoryStream(pdfBytes, writable: false)));
        var pageTexts = Enumerable.Range(1, pdf.GetNumberOfPages())
            .Select(pageNumber => NormalizePageText(
                PdfTextExtractor.GetTextFromPage(pdf.GetPage(pageNumber))))
            .ToList();
        var contentsPageIndex = pageTexts.FindIndex(text => text.Contains("Содержание", StringComparison.Ordinal));
        if (contentsPageIndex < 0)
            throw new InvalidDataException("Не удалось определить страницу содержания отчёта.");

        var contentsEndPageIndex = pageTexts.FindIndex(
            contentsPageIndex,
            text => text.Contains("Лист согласования", StringComparison.Ordinal));
        if (contentsEndPageIndex < 0)
            throw new InvalidDataException("Не удалось определить конец содержания отчёта.");

        var pageNumbers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var pageIndex = pageTexts.FindIndex(
                contentsEndPageIndex + 1,
                text => text.Contains(entry.PageKey, StringComparison.Ordinal));
            if (pageIndex < 0)
                throw new InvalidDataException(
                    $"Не удалось определить страницу раздела «{entry.Title}» для содержания.");
            pageNumbers.Add(entry.PageKey, pageIndex + 1);
        }

        return pageNumbers;
    }

    private static string NormalizePageText(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static List<ContentsEntry> CreateContentsEntries(HistoricalReportAggregateDto report)
    {
        var entries = new List<ContentsEntry>
        {
            new(string.Empty, "Введение", "Введение"),
            new("1–3", "Сводные таблицы и пояснения", "Сводные результаты проверки")
        };
        foreach (var faculty in report.Faculties)
        {
            var facultyTables = report.AssessmentTables
                .Where(item => item.FacultyAbbreviation == faculty.Abbreviation)
                .OrderBy(item => item.TableNumber)
                .ToList();
            entries.Add(new ContentsEntry(
                $"{facultyTables.FirstOrDefault()?.TableNumber ?? 0}–{facultyTables.LastOrDefault()?.TableNumber ?? 0}",
                $"Результаты проверки остаточных знаний {faculty.Name}",
                $"Результаты проверки остаточных знаний {faculty.Name}"));
        }

        entries.Add(new ContentsEntry(string.Empty, "Выводы", "Выводы"));
        if (report.OriginalOrderAppendixPdf is { Length: > 0 })
            entries.Add(new ContentsEntry(
                "Приложение 1",
                "Приказ о проведении проверки",
                "Приложение 1. Приказ о проведении проверки"));
        if (report.Abbreviations.Count > 0)
            entries.Add(new ContentsEntry(
                "Приложение 2",
                "Список сокращений",
                "Приложение 2. Список сокращений"));
        entries.AddRange(report.Appendices
            .OrderBy(item => item.Number)
            .Select(appendix => new ContentsEntry(
                $"Приложение {appendix.Number}",
                $"Сведения по учебным группам {appendix.FacultyAbbreviation}",
                $"Приложение {appendix.Number}. Сведения по группам {appendix.FacultyAbbreviation}")));
        entries.Add(new ContentsEntry(string.Empty, "Лист согласования", "Лист согласования"));
        return entries;
    }

    private static void AddCover(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.Add(new Paragraph("МОСКОВСКИЙ ПОЛИТЕХНИЧЕСКИЙ УНИВЕРСИТЕТ")
            .SetFont(boldFont).SetFontSize(13).SetTextAlignment(TextAlignment.CENTER)
            .SetMarginTop(52).SetMarginBottom(62));
        document.Add(new Paragraph("АНАЛИТИЧЕСКИЙ ОТЧЁТ")
            .SetFont(boldFont).SetFontSize(24).SetTextAlignment(TextAlignment.CENTER)
            .SetMarginBottom(12));
        document.Add(new Paragraph("по результатам проверки остаточных знаний обучающихся")
            .SetFont(boldFont).SetFontSize(16).SetTextAlignment(TextAlignment.CENTER)
            .SetMarginBottom(14));
        document.Add(new Paragraph(NormalizeDashes(report.Period))
            .SetFont(regularFont).SetFontSize(13).SetTextAlignment(TextAlignment.CENTER)
            .SetMarginBottom(10));
        document.Add(new Paragraph("Сводный отчёт по университету")
            .SetFont(regularFont).SetFontSize(12).SetTextAlignment(TextAlignment.CENTER)
            .SetMarginBottom(36));

        var statistics = CreateTable([1, 1, 1]);
        AddStatistic(statistics, "Групп", report.TotalGroupCount, regularFont, boldFont);
        AddStatistic(statistics, "Групп / дисциплин", report.TotalGroupDisciplineCount, regularFont, boldFont);
        AddStatistic(statistics, "Списочный состав", report.TotalRosterCount, regularFont, boldFont);
        document.Add(statistics);
        document.Add(new Paragraph(
                "Документ собран из распознанных агрегированных таблиц. Индивидуальные оценки и сведения об обучающихся не создавались.")
            .SetFont(regularFont).SetFontSize(9).SetFontColor(MutedTextColor)
            .SetTextAlignment(TextAlignment.CENTER).SetMarginTop(30));
        document.Add(new Paragraph($"Дата формирования: {report.GeneratedAt:dd.MM.yyyy}")
            .SetFont(regularFont).SetFontSize(10).SetTextAlignment(TextAlignment.CENTER)
            .SetMarginTop(30));
    }

    private static void AddContents(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont,
        IReadOnlyDictionary<string, int>? pageNumbers)
    {
        AddHeading(document, "Содержание", boldFont, 18);
        var table = CreateTable([1.0f, 5.0f, 0.55f]);
        AddSimpleHeader(table, ["№", "Раздел", "Стр."], boldFont);
        foreach (var entry in CreateContentsEntries(report))
        {
            var pageNumber = pageNumbers is null
                ? "000"
                : pageNumbers.TryGetValue(entry.PageKey, out var page)
                    ? page.ToString()
                    : throw new InvalidDataException(
                        $"Не найдена страница раздела «{entry.Title}» для содержания.");
            AddDataRow(
                table,
                [entry.Number, entry.Title, pageNumber],
                regularFont,
                8);
        }
        document.Add(table);
        AddBody(document,
            "Нумерация таблиц 1–3 соответствует сводным показателям; таблицы 4–23 содержат результаты по дисциплинам. Приложения включают сведения о группах, образовательных программах, дисциплинах и преподавателях, распознанные из исходного документа.",
            regularFont,
            9,
            MutedTextColor);
    }

    private sealed record ContentsEntry(string Number, string Title, string PageKey);

    private static void AddIntroduction(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        AddHeading(document, "Введение", boldFont, 16);
        AddNarrativeParagraphs(document, report.IntroductionParagraphs, regularFont);
    }

    private static void AddSummary(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        AddHeading(document, "Сводные результаты проверки", boldFont, 16);

        AddSubheading(document, "Таблица 1 — Участие обучающихся по факультетам / институтам", boldFont);
        var participation = CreateTable([1.5f, 0.65f, 0.9f, 0.9f, 0.8f]);
        AddSimpleHeader(participation,
            ["Факультет / институт", "Список (чел.)", "Прошли тестирование", "Не допущены", "Не явились"],
            boldFont);
        foreach (var faculty in report.Faculties)
            AddDataRow(participation,
            [
                faculty.Abbreviation,
                faculty.RosterCount.ToString(),
                faculty.ParticipationPercent,
                faculty.NotAdmittedPercent,
                faculty.AbsentPercent
            ], regularFont, 8);
        AddDataRow(participation,
        [
            "Всего по университету",
            report.TotalRosterCount.ToString(),
            report.ParticipationPercent,
            report.NotAdmittedPercent,
            report.AbsentPercent
        ], boldFont, 8);
        document.Add(participation);
        AddBody(document, BuildAttendanceSummary(report), regularFont, 9);

        AddSubheading(document, "Таблица 2 — Группы, дисциплины и формы контроля", boldFont);
        var assessment = CreateTable([1.5f, 0.85f, 1.05f, 0.8f, 0.8f]);
        AddSimpleHeader(assessment,
            ["Факультет / институт", "Групп", "Групп / дисциплин", "Экзамен", "Зачёт"],
            boldFont);
        foreach (var faculty in report.Faculties)
            AddDataRow(assessment,
            [
                faculty.Abbreviation,
                faculty.GroupCount.ToString(),
                faculty.GroupDisciplineCount.ToString(),
                faculty.ExamCount.ToString(),
                faculty.CreditCount.ToString()
            ], regularFont, 8);
        AddDataRow(assessment,
        [
            "Итого",
            report.TotalGroupCount.ToString(),
            report.TotalGroupDisciplineCount.ToString(),
            report.TotalExamCount.ToString(),
            report.TotalCreditCount.ToString()
        ], boldFont, 8);
        document.Add(assessment);
        AddBody(document, BuildAssessmentSummary(report), regularFont, 9);

        AddSubheading(document, "Таблица 3 — Охват образовательных программ", boldFont);
        var programs = CreateTable([1.5f, 0.85f, 0.85f, 0.85f, 0.85f]);
        AddSimpleHeader(programs,
            ["Факультет / институт", "Всего ОП", "Бакалавриат", "Специалитет", "Магистратура"],
            boldFont);
        foreach (var faculty in report.Faculties)
            AddDataRow(programs,
            [
                faculty.Abbreviation,
                faculty.ProgramCount.ToString(),
                DisplayCount(faculty.BachelorProgramCount),
                DisplayCount(faculty.SpecialistProgramCount),
                DisplayCount(faculty.MasterProgramCount)
            ], regularFont, 8);
        AddDataRow(programs,
        [
            "Итого",
            report.TotalProgramCount.ToString(),
            report.TotalBachelorProgramCount.ToString(),
            report.TotalSpecialistProgramCount.ToString(),
            report.TotalMasterProgramCount.ToString()
        ], boldFont, 8);
        document.Add(programs);
        AddBody(document, BuildProgramSummary(report), regularFont, 9);
    }

    private static string BuildAttendanceSummary(HistoricalReportAggregateDto report)
    {
        var counts = CalculateAttendanceCounts(
            report.TotalRosterCount,
            report.ParticipationPercent,
            report.NotAdmittedPercent,
            report.AbsentPercent);
        return counts is { } attendance
            ? $"По данным сводки: списочный состав — {report.TotalRosterCount}; " +
              $"прошли проверку — {attendance.Passed} ({FormatPercent(report.ParticipationPercent)}); " +
              $"не допущены — {attendance.NotAdmitted} ({FormatPercent(report.NotAdmittedPercent)}); " +
              $"не явились — {attendance.Absent} ({FormatPercent(report.AbsentPercent)})."
            : $"По данным сводки списочный состав — {report.TotalRosterCount}; " +
              $"доли прошедших проверку, недопущенных и неявившихся составляют " +
              $"{FormatPercent(report.ParticipationPercent)}, {FormatPercent(report.NotAdmittedPercent)} и " +
              $"{FormatPercent(report.AbsentPercent)} соответственно. " +
              "Количество по категориям не рассчитано, поскольку доли не дают проверяемого итога.";
    }

    private static string BuildAssessmentSummary(HistoricalReportAggregateDto report) =>
        $"По сводным данным: учебных групп — {report.TotalGroupCount}; " +
        $"сочетаний «группа — дисциплина» — {report.TotalGroupDisciplineCount}; " +
        $"экзамен — {report.TotalExamCount}; зачёт — {report.TotalCreditCount}.";

    private static string BuildProgramSummary(HistoricalReportAggregateDto report) =>
        $"Количество образовательных программ — {report.TotalProgramCount}: " +
        $"бакалавриат — {report.TotalBachelorProgramCount}, " +
        $"специалитет — {report.TotalSpecialistProgramCount}, " +
        $"магистратура — {report.TotalMasterProgramCount}.";

    private static void AddFacultyResults(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
        foreach (var faculty in report.Faculties)
        {
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddHeading(document,
                $"Результаты проверки остаточных знаний {faculty.Name}",
                boldFont,
                14);
            var tables = report.AssessmentTables
                .Where(item => item.FacultyAbbreviation == faculty.Abbreviation)
                .OrderBy(item => item.TableNumber)
                .ToList();
            AddBody(document, BuildFacultyOverview(report, faculty, tables), regularFont);
            foreach (var resultTable in tables)
            {
                AddSubheading(document,
                    $"Таблица {resultTable.TableNumber} — результаты по форме контроля «{resultTable.AssessmentType}»",
                    boldFont);
                var table = CreateAssessmentTable(resultTable.AssessmentType, boldFont);
                foreach (var row in resultTable.Rows)
                    AddDataRow(table,
                    [
                        row.Number,
                        row.GroupName,
                        DisplayDiscipline(row.DisciplineName),
                        DisplayMetric(row.FirstResult),
                        DisplayMetric(row.SecondResult),
                        DisplayCount(row.RosterCount),
                        DisplayCount(row.PassedCount),
                        DisplayCount(row.NotAdmittedCount),
                        DisplayCount(row.AbsentCount)
                    ], regularFont, 7);
                document.Add(table);
                AddBody(document, BuildAssessmentDiscussion(resultTable), regularFont, 9);
            }
        }
    }

    private static string BuildAssessmentDiscussion(HistoricalReportAssessmentTableDto table)
    {
        var rows = table.Rows;
        var isCredit = table.AssessmentType == "зачёт";
        var groupCount = rows.Select(row => row.GroupName).Distinct().Count();
        var disciplines = rows
            .Select(row => row.DisciplineName.Trim())
            .Where(name => name.Length > 0 && name != "Наименование не извлечено")
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var metricName = isCredit ? "результат (%)" : "средний балл";
        var discussion =
            $"Таблица {table.TableNumber} («{table.AssessmentType}»): строк — {rows.Count}; " +
            $"групп — {groupCount}; дисциплин — {disciplines.Count}. " +
            $"Промежуточная аттестация, {metricName}: {FormatMetricRange(rows.Select(row => row.FirstResult), isCredit)}; " +
            $"тестирование, {metricName}: {FormatMetricRange(rows.Select(row => row.SecondResult), isCredit)}.";

        discussion += BuildTestingExtremes(rows, isCredit);

        var hasCompleteCounts = rows.Count > 0 && rows.All(row =>
            row.RosterCount.HasValue &&
            row.PassedCount.HasValue &&
            row.NotAdmittedCount.HasValue &&
            row.AbsentCount.HasValue);
        if (hasCompleteCounts)
        {
            discussion +=
                $" Сумма по строкам «группа — дисциплина»: всего — {rows.Sum(row => row.RosterCount!.Value)}; " +
                $"прошли — {rows.Sum(row => row.PassedCount!.Value)}; " +
                $"не допущены — {rows.Sum(row => row.NotAdmittedCount!.Value)}; " +
                $"не явились — {rows.Sum(row => row.AbsentCount!.Value)}. " +
                "Суммы относятся к строкам таблицы и могут учитывать одного обучающегося по нескольким дисциплинам.";
        }
        else
        {
            var completeRows = rows.Count(row =>
                row.RosterCount.HasValue &&
                row.PassedCount.HasValue &&
                row.NotAdmittedCount.HasValue &&
                row.AbsentCount.HasValue);
            discussion += $" Количественные показатели заполнены для {completeRows} из {rows.Count} строк; " +
                          "неполные значения не суммировались.";
        }

        return discussion;
    }

    private static string BuildTestingExtremes(
        IReadOnlyList<HistoricalReportAssessmentRowDto> rows,
        bool isCredit)
    {
        var byDiscipline = rows
            .Select(row => (Name: row.DisciplineName.Trim(), Value: ParseMetric(row.SecondResult)))
            .Where(item => item.Name.Length > 0 &&
                           item.Name != "Наименование не извлечено" &&
                           item.Value.HasValue)
            .GroupBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => (Name: group.Key, Value: group.Average(item => item.Value!.Value)))
            .ToList();
        if (byDiscipline.Count == 0)
            return string.Empty;

        var minimum = byDiscipline.Min(item => item.Value);
        var maximum = byDiscipline.Max(item => item.Value);
        if (minimum == maximum)
            return $" Средний показатель тестирования по дисциплинам — {FormatMetric(minimum, isCredit)}.";

        var lowest = FormatDisciplineNames(byDiscipline
            .Where(item => item.Value == minimum)
            .Select(item => item.Name));
        var highest = FormatDisciplineNames(byDiscipline
            .Where(item => item.Value == maximum)
            .Select(item => item.Name));
        return $" Наибольший средний результат тестирования — {FormatMetric(maximum, isCredit)} " +
               $"по дисциплинам {highest}; наименьший — {FormatMetric(minimum, isCredit)} по дисциплинам {lowest}.";
    }

    private static string FormatDisciplineNames(IEnumerable<string> names)
    {
        var list = names.OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var shown = list.Take(3);
        var text = $"«{string.Join("», «", shown)}»";
        return list.Count > 3 ? $"{text} и ещё {list.Count - 3}" : text;
    }

    private static string FormatMetricRange(IEnumerable<string> sourceValues, bool isPercent)
    {
        var values = sourceValues
            .Select(ParseMetric)
            .Where(value => value.HasValue)
            .Select(value => value!.Value)
            .ToList();
        if (values.Count == 0)
            return "не определён";

        var minimum = values.Min();
        var maximum = values.Max();
        return minimum == maximum
            ? FormatMetric(minimum, isPercent)
            : $"{FormatMetric(minimum, isPercent)}–{FormatMetric(maximum, isPercent)}";
    }

    private static decimal? ParseMetric(string value)
    {
        var normalized = value.Trim().TrimEnd('%').Replace(',', '.');
        return decimal.TryParse(
            normalized,
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var result)
            ? result
            : null;
    }

    private static string FormatMetric(decimal value, bool isPercent) =>
        value.ToString("0.##", CultureInfo.GetCultureInfo("ru-RU")) + (isPercent ? "%" : string.Empty);

    private static string BuildFacultyOverview(
        HistoricalReportAggregateDto report,
        HistoricalReportFacultyDto faculty,
        IReadOnlyList<HistoricalReportAssessmentTableDto> tables)
    {
        var overview =
            $"По данным сводных таблиц за {report.Period}: учебных групп — {faculty.GroupCount}; " +
            $"сочетаний «группа — дисциплина» — {faculty.GroupDisciplineCount}; " +
            $"экзамен — {faculty.ExamCount}, зачёт — {faculty.CreditCount}.";

        var attendanceCounts = CalculateAttendanceCounts(faculty);
        overview += attendanceCounts is { } counts
            ? $" Число прошедших проверку ОЗ — {counts.Passed} ({FormatPercent(faculty.ParticipationPercent)}); " +
              $"число не допущенных к тестированию — {counts.NotAdmitted} ({FormatPercent(faculty.NotAdmittedPercent)}); " +
              $"число не явившихся — {counts.Absent} ({FormatPercent(faculty.AbsentPercent)})."
            : $" Доли по сводке: прошли тестирование — {FormatPercent(faculty.ParticipationPercent)}, " +
              $"не допущены — {FormatPercent(faculty.NotAdmittedPercent)}, " +
              $"не явились — {FormatPercent(faculty.AbsentPercent)}.";

        var tableNumbers = tables.Select(table => table.TableNumber).Distinct().Order().ToList();
        if (tableNumbers.Count > 0)
            overview += $" Результаты представлены в таблицах {FormatTableNumbers(tableNumbers)}.";

        var appendixNumber = report.Appendices
            .FirstOrDefault(appendix => appendix.FacultyAbbreviation == faculty.Abbreviation)
            ?.Number;
        if (appendixNumber.HasValue)
            overview += $" Сведения по группам приведены в приложении {appendixNumber.Value}.";

        return overview;
    }

    private static (int Passed, int NotAdmitted, int Absent)? CalculateAttendanceCounts(
        HistoricalReportFacultyDto faculty) =>
        CalculateAttendanceCounts(
            faculty.RosterCount,
            faculty.ParticipationPercent,
            faculty.NotAdmittedPercent,
            faculty.AbsentPercent);

    private static (int Passed, int NotAdmitted, int Absent)? CalculateAttendanceCounts(
        int rosterCount,
        string participationPercent,
        string notAdmittedPercent,
        string absentPercent)
    {
        if (rosterCount <= 0)
            return null;

        var passed = CalculateCount(rosterCount, participationPercent);
        var notAdmitted = CalculateCount(rosterCount, notAdmittedPercent);
        var absent = CalculateCount(rosterCount, absentPercent);
        if (passed is null || notAdmitted is null || absent is null ||
            passed.Value + notAdmitted.Value + absent.Value != rosterCount)
            return null;

        return (passed.Value, notAdmitted.Value, absent.Value);
    }

    private static int? CalculateCount(int rosterCount, string percentage)
    {
        var value = percentage.Trim().TrimEnd('%').Replace(',', '.');
        if (!decimal.TryParse(
                value,
                System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsedPercentage) ||
            parsedPercentage is < 0 or > 100)
            return null;

        return (int)Math.Round(
            rosterCount * parsedPercentage / 100m,
            MidpointRounding.AwayFromZero);
    }

    private static string FormatPercent(string percentage) =>
        string.IsNullOrWhiteSpace(percentage)
            ? "не указано"
            : percentage.Trim().TrimEnd('%') + "%";

    private static string FormatTableNumbers(IReadOnlyList<int> tableNumbers) =>
        tableNumbers.Count > 1 &&
        tableNumbers.SequenceEqual(Enumerable.Range(tableNumbers[0], tableNumbers.Count))
            ? $"{tableNumbers[0]}–{tableNumbers[^1]}"
            : string.Join(", ", tableNumbers);

    private static void AddConclusions(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        AddHeading(document, "Выводы", boldFont, 16);
        AddBody(document,
            $"Списочный состав — {report.TotalRosterCount}; учебных групп — {report.TotalGroupCount}; " +
            $"сочетаний «группа — дисциплина» — {report.TotalGroupDisciplineCount}. " +
            $"Формы контроля: экзамен — {report.TotalExamCount}, зачёт — {report.TotalCreditCount}.",
            regularFont);
        AddBody(document, BuildAttendanceSummary(report), regularFont);
        AddBody(document,
            $"Образовательные программы: всего — {report.TotalProgramCount}; " +
            $"бакалавриат — {report.TotalBachelorProgramCount}, " +
            $"специалитет — {report.TotalSpecialistProgramCount}, " +
            $"магистратура — {report.TotalMasterProgramCount}.",
            regularFont);
        AddBody(document,
            "Диапазоны результатов и количества по категориям рассчитаны только по заполненным данным таблиц; " +
            "отсутствующие значения не трактуются как нулевые.",
            regularFont);
    }

    private static void AddAppendices(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        if (report.OriginalOrderAppendixPdf is { Length: > 0 } orderAppendixPdf)
        {
            document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddHeading(document, "Приложение 1. Приказ о проведении проверки", boldFont, 14);
            AddBody(document,
                "Далее приведены страницы приказа из исходного отчёта. Их исходное оформление и нумерация сохранены.",
                regularFont,
                9,
                MutedTextColor);
            using var orderAppendix = new PdfDocument(new PdfReader(new MemoryStream(orderAppendixPdf)));
            orderAppendix.CopyPagesTo(1, orderAppendix.GetNumberOfPages(), document.GetPdfDocument());
        }

        if (report.Abbreviations.Count > 0)
        {
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddHeading(document, "Приложение 2. Список сокращений", boldFont, 14);
            var abbreviationsTable = CreateTable([0.6f, 5.4f]);
            AddSimpleHeader(abbreviationsTable, ["№", "Наименование и сокращение (исходный текст)"], boldFont);
            foreach (var abbreviation in report.Abbreviations.OrderBy(item => item.Number))
                AddDataRow(abbreviationsTable,
                    [abbreviation.Number.ToString(), abbreviation.SourceText],
                    regularFont,
                    8);
            document.Add(abbreviationsTable);
        }

        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
        foreach (var appendix in report.Appendices.OrderBy(item => item.Number))
        {
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddHeading(document,
                $"Приложение {appendix.Number}. Сведения по группам {appendix.FacultyAbbreviation}",
                boldFont,
                14);
            AddBody(document,
                "Содержимое ячеек сформировано из текстовых данных приложения исходного отчёта; разрывы строк объединены для удобства чтения.",
                regularFont,
                8,
                MutedTextColor);
            var table = CreateTable([0.8f, 6.2f]);
            AddSimpleHeader(table, ["Группа", "Образовательные программы, дисциплины, кафедры и преподаватели"], boldFont);
            foreach (var group in appendix.Groups)
                AddDataRow(table,
                    [group.GroupName, group.SourceDetails],
                    regularFont,
                    7);
            document.Add(table);
        }
    }

    private static void AddApprovalSheet(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        AddHeading(document, "Лист согласования", boldFont, 16);
        AddBody(document,
            $"к аналитическому отчёту по результатам проверки остаточных знаний за {report.Period}",
            regularFont,
            11);
        var table = CreateTable([2.4f, 2.2f, 1.3f, 1.1f]);
        AddSimpleHeader(table, ["Должность", "ФИО", "Подпись", "Дата"], boldFont);
        for (var index = 0; index < 4; index++)
            AddDataRow(table, ["", "", "", ""], regularFont, 10, minimumHeight: 34);
        document.Add(table);
    }

    private static Table CreateAssessmentTable(string assessmentType, PdfFont boldFont)
    {
        var isCredit = assessmentType == "зачёт";
        var table = CreateTable([0.45f, 0.8f, 2.5f, 0.8f, 0.8f, 0.62f, 0.7f, 0.7f, 0.7f]);
        AddHeaderCell(table, "№", boldFont, rowSpan: 2);
        AddHeaderCell(table, "Группа", boldFont, rowSpan: 2);
        AddHeaderCell(table, "Дисциплина", boldFont, rowSpan: 2);
        AddHeaderCell(table, isCredit ? "Результат аттестации (%)" : "Средний балл", boldFont, colSpan: 2);
        AddHeaderCell(table, "Количество обучающихся", boldFont, colSpan: 4);
        AddHeaderCell(table, "Промежуточная аттестация", boldFont);
        AddHeaderCell(table, "Тестирование", boldFont);
        AddHeaderCell(table, "Всего", boldFont);
        AddHeaderCell(table, "Прошли", boldFont);
        AddHeaderCell(table, "Не допущены", boldFont);
        AddHeaderCell(table, "Не явились", boldFont);
        return table;
    }

    private static Table CreateTable(float[] widths) =>
        new Table(UnitValue.CreatePercentArray(widths))
            .SetWidth(UnitValue.CreatePercentValue(96))
            .SetHorizontalAlignment(HorizontalAlignment.CENTER)
            .SetMarginBottom(9)
            .SetKeepTogether(false);

    private static void AddStatistic(Table table, string label, int value, PdfFont regularFont, PdfFont boldFont)
    {
        table.AddCell(new Cell()
            .Add(new Paragraph(NormalizeDashes(label)).SetFont(regularFont).SetFontSize(7).SetTextAlignment(TextAlignment.CENTER))
            .Add(new Paragraph(NormalizeDashes(value.ToString())).SetFont(boldFont).SetFontSize(14).SetTextAlignment(TextAlignment.CENTER))
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
            .SetPadding(6));
    }

    private static void AddSimpleHeader(Table table, IReadOnlyList<string> labels, PdfFont boldFont)
    {
        foreach (var label in labels)
            AddHeaderCell(table, label, boldFont);
    }

    private static void AddHeaderCell(
        Table table,
        string label,
        PdfFont boldFont,
        int rowSpan = 1,
        int colSpan = 1)
    {
        table.AddHeaderCell(new Cell(rowSpan, colSpan)
            .Add(new Paragraph(NormalizeDashes(label))
                .SetFont(boldFont)
                .SetFontSize(7)
                .SetTextAlignment(TextAlignment.CENTER))
            .SetBackgroundColor(HeaderColor)
            .SetVerticalAlignment(VerticalAlignment.MIDDLE)
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.7f))
            .SetPadding(3));
    }

    private static void AddDataRow(
        Table table,
        IReadOnlyList<string> values,
        PdfFont font,
        float fontSize = 8,
        float minimumHeight = 0)
    {
        var alternate = table.GetNumberOfRows() % 2 != 0;
        foreach (var value in values)
        {
            var cell = new Cell()
                .Add(new Paragraph(NormalizeDashes(value))
                    .SetFont(font)
                    .SetFontSize(Math.Max(7, fontSize - 1)))
                .SetBackgroundColor(alternate ? AlternateRowColor : ColorConstants.WHITE)
                .SetVerticalAlignment(VerticalAlignment.MIDDLE)
                .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
                .SetPadding(2);
            if (minimumHeight > 0)
                cell.SetMinHeight(minimumHeight);
            table.AddCell(cell);
        }
    }

    private static void AddHeading(Document document, string text, PdfFont font, float fontSize)
    {
        document.Add(new Paragraph(NormalizeDashes(text))
            .SetFont(font)
            .SetFontSize(fontSize + 1)
            .SetFontColor(ColorConstants.BLACK)
            .SetKeepWithNext(true)
            .SetMarginBottom(8));
    }

    private static void AddSubheading(Document document, string text, PdfFont font)
    {
        document.Add(new Paragraph(NormalizeDashes(text))
            .SetFont(font)
            .SetFontSize(11)
            .SetKeepWithNext(true)
            .SetMarginTop(6)
            .SetMarginBottom(4));
    }

    private static void AddBody(
        Document document,
        string text,
        PdfFont font,
        float fontSize = 10,
        Color? color = null) =>
        document.Add(new Paragraph(NormalizeDashes(text))
            .SetFont(font)
            .SetFontSize(fontSize + 2)
            .SetMultipliedLeading(1.5f)
            .SetFirstLineIndent(35f)
            .SetFontColor(color ?? ColorConstants.BLACK)
            .SetTextAlignment(TextAlignment.JUSTIFIED)
            .SetMarginBottom(6));

    private static string NormalizeDashes(string text) =>
        text.Replace('–', '-').Replace('—', '-');

    private static void AddNarrativeParagraphs(
        Document document,
        IReadOnlyList<string> paragraphs,
        PdfFont font,
        float fontSize = 10)
    {
        foreach (var paragraph in paragraphs)
            AddBody(document, paragraph, font, fontSize);
    }

    private static string DisplayCount(int? value) => value?.ToString() ?? "—";

    private static string DisplayMetric(string value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string DisplayDiscipline(string value) =>
        string.IsNullOrWhiteSpace(value) ? "Наименование не извлечено; см. приложение" : value;

    private static void AddPageNumberHandler(Document document, PdfFont regularFont) =>
        document.GetPdfDocument().AddEventHandler(
            PdfDocumentEvent.END_PAGE,
            new PageNumberEventHandler(regularFont));

    private sealed class PageNumberEventHandler(PdfFont font) : IEventHandler
    {
        public void HandleEvent(Event @event)
        {
            var pdfEvent = (PdfDocumentEvent)@event;
            var pdf = pdfEvent.GetDocument();
            var page = pdfEvent.GetPage();
            var size = page.GetPageSize();
            new PdfCanvas(page.NewContentStreamAfter(), page.GetResources(), pdf)
                .BeginText()
                .SetFontAndSize(font, 8)
                .SetFillColor(MutedTextColor)
                .MoveText(size.GetWidth() / 2 - 18, 14)
                .ShowText($"Стр. {pdf.GetPageNumber(page)}")
                .EndText();
        }
    }
}
