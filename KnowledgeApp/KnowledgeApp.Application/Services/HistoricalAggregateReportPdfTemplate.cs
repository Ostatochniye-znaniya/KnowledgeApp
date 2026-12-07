using iText.Kernel.Colors;
using iText.Kernel.Events;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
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
        using var stream = new MemoryStream();
        using (var document = new Document(new PdfDocument(new PdfWriter(stream)), PageSize.A4))
        {
            var (regularFont, boldFont) = loadFonts();
            document.SetMargins(34, 34, 32, 34);
            AddPageNumberHandler(document, regularFont);
            AddCover(document, report, regularFont, boldFont);
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddContents(document, report, regularFont, boldFont);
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
        document.Add(new Paragraph(report.Period)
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
        PdfFont boldFont)
    {
        AddHeading(document, "Содержание", boldFont, 18);
        var table = CreateTable([0.6f, 5.4f]);
        AddSimpleHeader(table, ["№", "Раздел"], boldFont);
        AddDataRow(table, ["", "Введение"], regularFont);
        AddDataRow(table, ["1–3", "Сводные таблицы по факультетам и образовательным программам"], regularFont);
        foreach (var faculty in report.Faculties)
        {
            var facultyTables = report.AssessmentTables
                .Where(item => item.FacultyAbbreviation == faculty.Abbreviation)
                .OrderBy(item => item.TableNumber)
                .ToList();
            AddDataRow(
                table,
                [$"{facultyTables.FirstOrDefault()?.TableNumber ?? 0}–{facultyTables.LastOrDefault()?.TableNumber ?? 0}",
                    $"Результаты проверки остаточных знаний {faculty.Name}"],
                regularFont);
        }
        AddDataRow(table, ["", "Выводы"], regularFont);
        if (report.OriginalOrderAppendixPdf is { Length: > 0 })
            AddDataRow(table, ["Приложение 1", "Приказ о проведении проверки (страницы исходного документа)"], regularFont);
        if (report.Abbreviations.Count > 0)
            AddDataRow(table, ["Приложение 2", "Список сокращений"], regularFont);
        foreach (var appendix in report.Appendices.OrderBy(item => item.Number))
            AddDataRow(
                table,
                [$"Приложение {appendix.Number}", $"Сведения по учебным группам {appendix.FacultyAbbreviation}"],
                regularFont);
        AddDataRow(table, ["", "Лист согласования"], regularFont);
        document.Add(table);
        AddBody(document,
            "Нумерация таблиц 1–3 соответствует сводным показателям; таблицы 4–23 содержат результаты по дисциплинам. Приложения включают сведения о группах, образовательных программах, дисциплинах и преподавателях, распознанные из исходного документа.",
            regularFont,
            9,
            MutedTextColor);
    }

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
        AddNarrativeParagraphs(document, report.SummaryAfterTable1Paragraphs, regularFont);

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
        AddNarrativeParagraphs(document, report.SummaryAfterTable2Paragraphs, regularFont);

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
        AddNarrativeParagraphs(document, report.SummaryAfterTable3Paragraphs, regularFont);
    }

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
            if (faculty.OverviewParagraphs.Count > 0)
                AddNarrativeParagraphs(document, faculty.OverviewParagraphs, regularFont);
            else
                AddBody(document,
                    $"По данным сводных таблиц проверка охватила {faculty.GroupCount} групп и {faculty.GroupDisciplineCount} сочетаний «группа — дисциплина»; экзамен — {faculty.ExamCount}, зачёт — {faculty.CreditCount}.",
                    regularFont);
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
                if (resultTable.DiscussionParagraphs.Count > 0)
                    AddNarrativeParagraphs(document, resultTable.DiscussionParagraphs, regularFont, 9);
                else
                    AddBody(document,
                        "«—» означает, что показатель не удалось надёжно извлечь; он не трактуется как нулевое значение.",
                        regularFont,
                        8,
                        MutedTextColor);
            }
        }
    }

    private static void AddConclusions(
        Document document,
        HistoricalReportAggregateDto report,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        AddHeading(document, "Выводы", boldFont, 16);
        if (report.ConclusionParagraphs.Count > 0)
            AddNarrativeParagraphs(document, report.ConclusionParagraphs, regularFont);
        else
        {
            AddBody(document,
                $"В проверке участвовали {report.TotalRosterCount} обучающихся списочного состава из {report.TotalGroupCount} групп. В отчёте представлены результаты по {report.TotalGroupDisciplineCount} сочетаниям «группа — дисциплина»: {report.TotalExamCount} экзаменам и {report.TotalCreditCount} зачётам.",
                regularFont);
            AddBody(document,
                $"По данным исходной сводки доля прошедших тестирование составила {report.ParticipationPercent}, доля не допущенных — {report.NotAdmittedPercent}, доля не явившихся — {report.AbsentPercent}.",
                regularFont);
            AddBody(document,
                "В таблицах сохранены только значения, которые удалось извлечь из источника. Неоднозначные показатели и отсутствующие наименования помечены прочерком или пояснением; отсутствующие значения не заменялись нулями и не дополнялись вымышленными данными.",
                regularFont);
        }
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
            .UseAllAvailableWidth()
            .SetMarginBottom(9)
            .SetKeepTogether(false);

    private static void AddStatistic(Table table, string label, int value, PdfFont regularFont, PdfFont boldFont)
    {
        table.AddCell(new Cell()
            .Add(new Paragraph(label).SetFont(regularFont).SetFontSize(8).SetTextAlignment(TextAlignment.CENTER))
            .Add(new Paragraph(value.ToString()).SetFont(boldFont).SetFontSize(15).SetTextAlignment(TextAlignment.CENTER))
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
            .SetPadding(7));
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
            .Add(new Paragraph(label)
                .SetFont(boldFont)
                .SetFontSize(8)
                .SetTextAlignment(TextAlignment.CENTER))
            .SetBackgroundColor(HeaderColor)
            .SetVerticalAlignment(VerticalAlignment.MIDDLE)
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.7f))
            .SetPadding(4));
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
                .Add(new Paragraph(value)
                    .SetFont(font)
                    .SetFontSize(fontSize))
                .SetBackgroundColor(alternate ? AlternateRowColor : ColorConstants.WHITE)
                .SetVerticalAlignment(VerticalAlignment.MIDDLE)
                .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
                .SetPadding(3);
            if (minimumHeight > 0)
                cell.SetMinHeight(minimumHeight);
            table.AddCell(cell);
        }
    }

    private static void AddHeading(Document document, string text, PdfFont font, float fontSize)
    {
        document.Add(new Paragraph(text)
            .SetFont(font)
            .SetFontSize(fontSize)
            .SetFontColor(ColorConstants.BLACK)
            .SetKeepWithNext(true)
            .SetMarginBottom(8));
    }

    private static void AddSubheading(Document document, string text, PdfFont font)
    {
        document.Add(new Paragraph(text)
            .SetFont(font)
            .SetFontSize(10)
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
        document.Add(new Paragraph(text)
            .SetFont(font)
            .SetFontSize(fontSize)
            .SetFontColor(color ?? ColorConstants.BLACK)
            .SetTextAlignment(TextAlignment.JUSTIFIED)
            .SetMarginBottom(6));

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
