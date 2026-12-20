using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Utils;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;
using iText.Layout.Renderer;
using KnowledgeApp.Application.DTOs;

namespace KnowledgeApp.Application.Services;

internal static class AnalyticalReportPdfTemplate
{
    private const string IntroductionKey = "introduction";
    private const string ConclusionKey = "conclusion";
    private const string OrderKey = "appendix:order";
    private const string AbbreviationsKey = "appendix:abbreviations";
    private const string ApprovalKey = "approval";
    private const string ExamCategory = "Экзамен";
    private const string CreditCategory = "Зачёт";
    private const float BodyFontSize = 14;
    private const float CaptionFontSize = 12;
    private const float SummaryTableFontSize = 12;
    private const float SummaryHeaderFontSize = 11;
    private const float ResultTableFontSize = 7;
    private const float AppendixTableFontSize = 9;
    private const float FirstLineIndent = 35.4f;
    private const float LeftMargin = 85;
    private const float RightMargin = 42;
    private const float TopMargin = 56;
    private const float BottomMargin = 56;
    private const float AppendixLabelBand = 40;
    private const decimal ExamDeviationThreshold = 0.5m;
    private const decimal CreditDeviationThreshold = 20m;
    private static readonly DeviceRgb SummaryHeaderColor = new(226, 239, 217);
    private static readonly DeviceRgb ResultTitleColor = new(221, 217, 196);
    private static readonly DeviceRgb ResultHeaderColor = new(218, 238, 243);
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static byte[] Generate(
        AnalyticalReportPdfDto report,
        Func<(PdfFont regular, PdfFont bold)> loadFonts)
    {
        var model = ReportModel.Create(report);
        var (bodyPdf, bodyPages) = Render(loadFonts, (document, fonts, pages) =>
            AddBody(document, model, fonts, pages));
        var (tablesPdf, tablePages) = model.AbbreviationsAppendixNumber.HasValue || model.Faculties.Count > 0
            ? Render(loadFonts, (document, fonts, pages) => AddAppendixTables(document, model, fonts, pages))
            : (Array.Empty<byte>(), new Dictionary<string, int>());
        var bodyPageCount = CountPdfPages(bodyPdf);
        var tablesPageCount = tablesPdf.Length > 0 ? CountPdfPages(tablesPdf) : 0;
        var orderPageCount = model.Orders.Sum(document => CountPdfPages(document.Content));
        var otherPageCounts = model.OtherDocuments.Select(document => CountPdfPages(document.Content)).ToList();

        var frontPageCount = 2;
        var frontPdf = Array.Empty<byte>();
        var pageNumbers = new Dictionary<string, int>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            pageNumbers = ResolvePageNumbers(
                model,
                frontPageCount,
                bodyPages,
                bodyPageCount,
                orderPageCount,
                tablePages,
                tablesPageCount,
                otherPageCounts);
            var resolved = pageNumbers;
            (frontPdf, _) = Render(loadFonts, (document, fonts, _) =>
            {
                AddCover(document, model, fonts);
                document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
                AddContents(document, model, resolved, fonts);
            });
            var actualFrontPageCount = CountPdfPages(frontPdf);
            if (actualFrontPageCount == frontPageCount)
                break;
            frontPageCount = actualFrontPageCount;
        }

        var (approvalPdf, _) = Render(loadFonts, (document, fonts, _) => AddApproval(document, model, fonts));
        return MergeReportParts(model, frontPdf, bodyPdf, tablesPdf, approvalPdf, loadFonts);
    }

    private static Dictionary<string, int> ResolvePageNumbers(
        ReportModel model,
        int frontPageCount,
        IReadOnlyDictionary<string, int> bodyPages,
        int bodyPageCount,
        int orderPageCount,
        IReadOnlyDictionary<string, int> tablePages,
        int tablesPageCount,
        IReadOnlyList<int> otherPageCounts)
    {
        var result = new Dictionary<string, int>();
        var bodyStart = frontPageCount + 1;
        foreach (var (key, page) in bodyPages)
            result[key] = bodyStart + page - 1;

        var orderStart = bodyStart + bodyPageCount;
        if (model.Orders.Count > 0)
            result[OrderKey] = orderStart;

        var tablesStart = orderStart + orderPageCount;
        foreach (var (key, page) in tablePages)
            result[key] = tablesStart + page - 1;

        var next = tablesStart + tablesPageCount;
        for (var index = 0; index < otherPageCounts.Count; index++)
        {
            result[OtherDocumentKey(index)] = next;
            next += otherPageCounts[index];
        }

        result[ApprovalKey] = next;
        return result;
    }

    private static (byte[] Pdf, Dictionary<string, int> Pages) Render(
        Func<(PdfFont regular, PdfFont bold)> loadFonts,
        Action<Document, Fonts, Dictionary<string, int>> build)
    {
        var pages = new Dictionary<string, int>();
        var (regular, bold) = loadFonts();
        using var stream = new MemoryStream();
        using (var document = new Document(new PdfDocument(new PdfWriter(stream)), PageSize.A4))
        {
            document.SetMargins(TopMargin, RightMargin, BottomMargin, LeftMargin);
            build(document, new Fonts(regular, bold), pages);
        }

        return (stream.ToArray(), pages);
    }

    private static void AddCover(Document document, ReportModel model, Fonts fonts)
    {
        document.Add(CenteredLine("МИНИСТЕРСТВО НАУКИ И ВЫСШЕГО ОБРАЗОВАНИЯ РОССИЙСКОЙ ФЕДЕРАЦИИ", fonts.Regular, 10));
        document.Add(CenteredLine(
            "ФЕДЕРАЛЬНОЕ ГОСУДАРСТВЕННОЕ АВТОНОМНОЕ ОБРАЗОВАТЕЛЬНОЕ УЧРЕЖДЕНИЕ ВЫСШЕГО ОБРАЗОВАНИЯ",
            fonts.Regular,
            8).SetMarginTop(4));
        document.Add(CenteredLine("«МОСКОВСКИЙ ПОЛИТЕХНИЧЕСКИЙ УНИВЕРСИТЕТ»", fonts.Bold, 12).SetMarginTop(4));
        document.Add(CenteredLine("(МОСКОВСКИЙ ПОЛИТЕХ)", fonts.Bold, 14).SetMarginTop(4));

        var approvalLines = new[]
        {
            "УТВЕРЖДАЮ",
            "Директор департамента",
            "по образовательной политике",
            "______________ ______________",
            "«___» _____________ 20___"
        };
        for (var index = 0; index < approvalLines.Length; index++)
        {
            document.Add(new Paragraph(approvalLines[index])
                .SetFont(fonts.Regular)
                .SetFontSize(BodyFontSize)
                .SetMarginLeft(260)
                .SetMarginTop(index == 0 ? 36 : 4)
                .SetMarginBottom(0));
        }

        document.Add(CenteredLine("АНАЛИТИЧЕСКИЙ ОТЧЕТ", fonts.Bold, BodyFontSize).SetMarginTop(110));
        document.Add(CenteredLine(
                $"по результатам проверки остаточных знаний обучающихся за {model.PeriodForIntroduction}",
                fonts.Regular,
                BodyFontSize)
            .SetMultipliedLeading(1.5f)
            .SetMarginTop(2));

        var pageWidth = PageSize.A4.GetWidth() - LeftMargin - RightMargin;
        document.Add(CenteredLine($"Москва {model.ReportYear}", fonts.Regular, BodyFontSize)
            .SetFixedPosition(1, LeftMargin, 70, pageWidth));
    }

    private static void AddContents(
        Document document,
        ReportModel model,
        IReadOnlyDictionary<string, int> pageNumbers,
        Fonts fonts)
    {
        document.Add(CenteredLine("Содержание", fonts.Bold, CaptionFontSize).SetMarginBottom(10));
        var table = new Table(UnitValue.CreatePercentArray([8f, 85f, 7f]))
            .SetWidth(UnitValue.CreatePercentValue(100));
        table.AddCell(ContentsCell(new Paragraph("№").SetFont(fonts.Bold)));
        table.AddCell(ContentsCell(new Paragraph("Наименование").SetFont(fonts.Bold)));
        table.AddCell(ContentsCell(new Paragraph("Стр.").SetFont(fonts.Bold)));

        AddContentsRow(table, string.Empty, "Введение", Page(IntroductionKey), fonts);
        foreach (var faculty in model.Faculties)
        {
            AddContentsRow(
                table,
                faculty.Index.ToString(CultureInfo.InvariantCulture),
                $"Результаты проверки остаточных знаний {faculty.GenitiveName}",
                Page(FacultyKey(faculty.Index)),
                fonts);
        }

        AddContentsRow(table, string.Empty, "Выводы", Page(ConclusionKey), fonts);
        if (model.OrderAppendixNumber is { } orderAppendix)
            AddContentsAppendixRow(table, orderAppendix, model.Orders[0].Title, Page(OrderKey), fonts);
        if (model.AbbreviationsAppendixNumber is { } abbreviationsAppendix)
            AddContentsAppendixRow(table, abbreviationsAppendix, "Список используемых сокращений", Page(AbbreviationsKey), fonts);
        foreach (var faculty in model.Faculties)
        {
            AddContentsAppendixRow(
                table,
                faculty.AppendixNumber,
                $"Таблица результаты проверки остаточных знаний {faculty.Code}",
                Page(FacultyAppendixKey(faculty.Index)),
                fonts);
        }

        for (var index = 0; index < model.OtherDocuments.Count; index++)
        {
            AddContentsAppendixRow(
                table,
                model.FirstOtherAppendixNumber + index,
                model.OtherDocuments[index].Title,
                Page(OtherDocumentKey(index)),
                fonts);
        }

        AddContentsRow(table, string.Empty, "Лист согласования", Page(ApprovalKey), fonts);
        document.Add(table);

        int Page(string key) => pageNumbers.TryGetValue(key, out var page) ? page : 1;
    }

    private static void AddContentsRow(Table table, string number, string title, int page, Fonts fonts)
    {
        table.AddCell(ContentsCell(new Paragraph(number).SetFont(fonts.Regular)));
        table.AddCell(ContentsCell(new Paragraph(ReportPdfText.NormalizeDashes(title))
            .SetFont(fonts.Regular)
            .SetTextAlignment(TextAlignment.JUSTIFIED).SetSpacingRatio(1f)).SetPaddingRight(10));
        table.AddCell(ContentsCell(new Paragraph(page.ToString(CultureInfo.InvariantCulture))
            .SetFont(fonts.Regular)));
    }

    private static void AddContentsAppendixRow(Table table, int appendixNumber, string title, int page, Fonts fonts)
    {
        var paragraph = new Paragraph()
            .Add(new Text($"Приложение {appendixNumber}.").SetFont(fonts.Bold))
            .Add(new Text(" " + ReportPdfText.NormalizeDashes(title)).SetFont(fonts.Regular))
            .SetTextAlignment(TextAlignment.JUSTIFIED).SetSpacingRatio(1f);
        table.AddCell(ContentsCell(paragraph, colSpan: 2).SetPaddingRight(10));
        table.AddCell(ContentsCell(new Paragraph(page.ToString(CultureInfo.InvariantCulture))
            .SetFont(fonts.Regular)));
    }

    private static Cell ContentsCell(Paragraph paragraph, int colSpan = 1) =>
        new Cell(1, colSpan)
            .Add(paragraph.SetFontSize(CaptionFontSize).SetMultipliedLeading(1f).SetMargin(0))
            .SetBorder(Border.NO_BORDER)
            .SetPaddingTop(0)
            .SetPaddingBottom(1)
            .SetPaddingLeft(0)
            .SetPaddingRight(2);

    private static void AddBody(Document document, ReportModel model, Fonts fonts, Dictionary<string, int> pages)
    {
        AddIntroduction(document, model, fonts, pages);
        var tableNumber = 4;
        foreach (var faculty in model.Faculties)
        {
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddFacultySection(document, model, faculty, fonts, pages, ref tableNumber);
        }

        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        AddConclusions(document, model, fonts, pages);
    }

    private static void AddIntroduction(Document document, ReportModel model, Fonts fonts, Dictionary<string, int> pages)
    {
        var report = model.Report;
        document.Add(TrackedHeading("Введение", IntroductionKey, fonts.Bold, pages));
        var reportPeriod = model.OrderAppendixNumber is { } orderAppendix
            ? $"Проверка остаточных знаний (далее – ПОЗ, проверка ОЗ) обучающихся университета за " +
              $"{model.PeriodForIntroduction} проводилась во исполнение {FormatOrderReference(report)} (Приложение {orderAppendix})."
            : $"Отчёт о проверке остаточных знаний (далее – ПОЗ, проверка ОЗ) составлен за {model.PeriodForIntroduction}.";
        AddParagraph(document,
            "Проверка остаточных знаний в Московском политехническом университете является инструментом " +
            "мониторинга оценки уровня знаний обучающихся по ранее изученным дисциплинам (модулям), который " +
            $"проводится два раза в год не ранее чем через 3 месяца после завершения изучения курса. {reportPeriod}",
            fonts.Regular);
        AddParagraph(document,
            "Основная цель проверки остаточных знаний — оценка уровня остаточных знаний обучающихся по ранее " +
            "изученным дисциплинам (модулям) в контексте мониторинга эффективности реализуемых образовательных " +
            "программ и повышения качества подготовки квалифицированных специалистов.",
            fonts.Regular);
        AddParagraph(document, "Основные задачи проверки остаточных знаний:", fonts.Regular);
        AddParagraph(document,
            "1. Сбор и анализ информации об уровне остаточных знаний и умений после завершения изучения " +
            "дисциплин (модулей).",
            fonts.Regular);
        AddParagraph(document,
            "2. Сравнительный анализ результатов промежуточной аттестации и проверки остаточных знаний " +
            "обучающихся.",
            fonts.Regular);
        if (report.TestingStartDate is { } start && report.TestingEndDate is { } end)
            AddParagraph(document, $"Период проведения проверки: с {FormatDate(start)} по {FormatDate(end)}.", fonts.Regular);
        else if (report.TestingStartDate is { } startOnly)
            AddParagraph(document, $"Дата начала проверки: {FormatDate(startOnly)}.", fonts.Regular);
        else if (report.TestingEndDate is { } endOnly)
            AddParagraph(document, $"Дата окончания проверки: {FormatDate(endOnly)}.", fonts.Regular);

        if (model.Faculties.Count == 0)
        {
            AddParagraph(document, "За выбранный семестр нет данных о результатах проверки.", fonts.Regular);
            return;
        }

        AddParagraph(document, "В отчёт вошли данные по следующим факультетам и институтам:", fonts.Regular);
        foreach (var faculty in model.Faculties)
        {
            var groupCount = CountGroups(faculty.Sections);
            AddParagraph(document,
                $"{faculty.Index}) {faculty.Name} (далее – {faculty.Code}) – {groupCount} " +
                $"{Plural(groupCount, "учебная группа", "учебные группы", "учебных групп")}.",
                fonts.Regular);
        }

        AddParagraph(document,
            "Информация о количестве обучающихся, принявших участие в проверке ОЗ по факультетам/институтам " +
            "приведена в Таблице 1.",
            fonts.Regular);
        AddCaption(document,
            "Таблица 1 – Количество обучающихся, принявших участие в проверке остаточных знаний по " +
            "факультетам/институтам",
            fonts.Regular);
        var attendanceTable = SummaryTable([5f, 25f, 17.5f, 17.5f, 17.5f, 17.5f]);
        AddSummaryHeader(attendanceTable,
            ["№", "Факультет/ институт", "Списочный состав групп (чел.)", "Прошли тестирование (%)",
                "Не допущены к тестированию (%)", "Не явилось на тестирование (%)"],
            fonts.Bold,
            SummaryHeaderColor);
        foreach (var faculty in model.Faculties)
        {
            var attendance = faculty.Attendance;
            AddSummaryRow(attendanceTable,
                faculty.Index.ToString(CultureInfo.InvariantCulture),
                faculty.Code,
                [
                    attendance.Roster.ToString(CultureInfo.InvariantCulture),
                    FormatPercent(attendance.Passed, attendance.Roster),
                    FormatPercent(attendance.NotAdmitted, attendance.Roster),
                    FormatPercent(attendance.Absent, attendance.Roster)
                ],
                fonts.Regular);
        }

        var total = model.Attendance;
        AddSummaryTotal(attendanceTable,
            "Всего по Университету:",
            [
                total.Roster.ToString(CultureInfo.InvariantCulture),
                FormatPercent(total.Passed, total.Roster),
                FormatPercent(total.NotAdmitted, total.Roster),
                FormatPercent(total.Absent, total.Roster)
            ],
            fonts.Regular);
        document.Add(attendanceTable);

        AddParagraph(document,
            "В Таблице 2 представлены данные о количестве групп, дисциплин и формах контроля (экзамены и зачеты) " +
            "по факультетам/институтам университета.",
            fonts.Regular,
            marginTop: 12);
        AddCaption(document,
            "Таблица 2 – Количество групп, дисциплин, форм контроля по факультетам/ институтам",
            fonts.Regular);
        var formsTable = SummaryTable([5f, 27f, 17f, 17f, 17f, 17f]);
        AddSummaryHeader(formsTable,
            ["№", "Факультет/институт", "Количество групп", "Количество дисциплин",
                "Форма контроля «экзамен»", "Форма контроля «зачет»"],
            fonts.Bold,
            null);
        foreach (var faculty in model.Faculties)
        {
            AddSummaryRow(formsTable,
                faculty.Index.ToString(CultureInfo.InvariantCulture),
                faculty.Code,
                [
                    CountGroups(faculty.Sections).ToString(CultureInfo.InvariantCulture),
                    CountDisciplines(faculty.Sections).ToString(CultureInfo.InvariantCulture),
                    CountDisciplines(faculty.Sections, ExamCategory).ToString(CultureInfo.InvariantCulture),
                    CountDisciplines(faculty.Sections, CreditCategory).ToString(CultureInfo.InvariantCulture)
                ],
                fonts.Regular);
        }

        var groupCountTotal = CountGroups(model.Sections);
        var disciplineCountTotal = CountDisciplines(model.Sections);
        var examCountTotal = CountDisciplines(model.Sections, ExamCategory);
        var creditCountTotal = CountDisciplines(model.Sections, CreditCategory);
        AddSummaryTotal(formsTable,
            "Итого:",
            [
                groupCountTotal.ToString(CultureInfo.InvariantCulture),
                disciplineCountTotal.ToString(CultureInfo.InvariantCulture),
                examCountTotal.ToString(CultureInfo.InvariantCulture),
                creditCountTotal.ToString(CultureInfo.InvariantCulture)
            ],
            fonts.Regular);
        document.Add(formsTable);
        AddParagraph(document,
            $"В отчёт вошли данные по {groupCountTotal} " +
            $"{Plural(groupCountTotal, "учебной группе", "учебным группам", "учебным группам")} и " +
            $"{disciplineCountTotal} {Plural(disciplineCountTotal, "дисциплине", "дисциплинам", "дисциплинам")}. " +
            $"Из них: {DisciplineCount(examCountTotal)} с формой контроля «экзамен» и " +
            $"{DisciplineCount(creditCountTotal)} с формой контроля «зачет».",
            fonts.Regular,
            marginTop: 12);
        AddParagraph(document,
            "В Таблице 3 представлены данные о количестве образовательных программ (далее – ОП), охваченных " +
            "при проведении ПОЗ обучающихся по факультетам/институтам.",
            fonts.Regular);
        AddCaption(document, "Таблица 3 – Количество образовательных программ", fonts.Regular);
        var programsTable = SummaryTable([5f, 31f, 16f, 16f, 16f, 16f]);
        AddSummaryHeader(programsTable,
            ["№", "Факультет/институт", "ОП (шт.)", "БАК.", "СПЕЦ.", "МАГ."],
            fonts.Bold,
            null);
        foreach (var faculty in model.Faculties)
        {
            var programs = CountPrograms(faculty.Sections);
            AddSummaryRow(programsTable,
                faculty.Index.ToString(CultureInfo.InvariantCulture),
                faculty.Code,
                [
                    FormatCount(programs.Total),
                    FormatCount(programs.Bachelor),
                    FormatCount(programs.Specialist),
                    FormatCount(programs.Master)
                ],
                fonts.Regular);
        }

        var allPrograms = CountPrograms(model.Sections);
        AddSummaryTotal(programsTable,
            "Итого:",
            [
                FormatCount(allPrograms.Total),
                FormatCount(allPrograms.Bachelor),
                FormatCount(allPrograms.Specialist),
                FormatCount(allPrograms.Master)
            ],
            fonts.Regular);
        document.Add(programsTable);
        AddParagraph(document,
            $"В рамках проверки было охвачено {allPrograms.Total} ОП. Из них: {allPrograms.Bachelor} ОП " +
            $"бакалавриата, {allPrograms.Specialist} ОП специалитета, {allPrograms.Master} ОП магистратуры.",
            fonts.Regular,
            marginTop: 12);
        if (model.AbbreviationsAppendixNumber is { } abbreviationsAppendix)
            AddParagraph(document, $"Список используемых сокращений приведен в Приложении {abbreviationsAppendix}.",
                fonts.Regular);
    }

    private static void AddFacultySection(
        Document document,
        ReportModel model,
        FacultyModel faculty,
        Fonts fonts,
        Dictionary<string, int> pages,
        ref int tableNumber)
    {
        document.Add(TrackedHeading(
            $"{faculty.Index} Результаты проверки остаточных знаний\n{faculty.GenitiveName}",
            FacultyKey(faculty.Index),
            fonts.Bold,
            pages));

        var groupCount = CountGroups(faculty.Sections);
        var disciplineCount = CountDisciplines(faculty.Sections);
        var examCount = CountDisciplines(faculty.Sections, ExamCategory);
        var creditCount = CountDisciplines(faculty.Sections, CreditCategory);
        AddParagraph(document,
            $"В проверке остаточных знаний {faculty.Code} приняли участие обучающиеся {groupCount} " +
            $"{Plural(groupCount, "учебной группы", "учебных групп", "учебных групп")} по {disciplineCount} " +
            $"{Plural(disciplineCount, "дисциплине", "дисциплинам", "дисциплинам")} {model.PeriodGenitive}, " +
            $"из которых {DisciplineCount(examCount)} с формой контроля «экзамен» и " +
            $"{DisciplineCount(creditCount)} с формой контроля «зачет».",
            fonts.Regular);
        AddParagraph(document, FormatAttendanceSentence("Проверку ОЗ прошли", faculty.Attendance), fonts.Regular);
        AddParagraph(document,
            $"Подробные результаты по группам приведены в Приложении {faculty.AppendixNumber}.",
            fonts.Regular);

        var categories = faculty.Sections
            .GroupBy(section => AssessmentCategory(section.AssessmentType))
            .OrderBy(group => AssessmentCategoryOrder(group.Key))
            .ThenBy(group => group.Key, StringComparer.CurrentCulture)
            .ToList();
        var tableReference = categories.Count == 1
            ? $"таблице {tableNumber}"
            : $"таблицах {tableNumber}-{tableNumber + categories.Count - 1}";
        AddParagraph(document,
            $"Результаты проверки ОЗ обучающихся {faculty.Code} приведены в {tableReference}.",
            fonts.Regular);

        foreach (var category in categories)
        {
            var isCredit = category.Key == CreditCategory;
            var rows = category.Select(section =>
            {
                var attendance = SectionAttendance(section);
                return new ResultRow(section, attendance, TestingScore(section, attendance, isCredit));
            }).ToList();
            AddCaption(document,
                $"Таблица {tableNumber} – Результаты проверки ОЗ обучающихся {faculty.Code} по дисциплинам " +
                $"с формой контроля «{CategoryLabel(category.Key)}»",
                fonts.Regular);
            document.Add(CreateResultTable(tableNumber, faculty.Code, category.Key, rows, fonts));
            AddParagraph(document,
                $"В таблице {tableNumber} приведены результаты ПОЗ по дисциплинам с формой контроля " +
                $"«{CategoryLabel(category.Key)}». {DescribeScoreRange(rows, isCredit)} {DescribeTableAttendance(rows)}",
                fonts.Regular);
            tableNumber++;
        }
    }

    private static Table CreateResultTable(
        int tableNumber,
        string facultyCode,
        string category,
        IReadOnlyList<ResultRow> rows,
        Fonts fonts)
    {
        var isCredit = category == CreditCategory;
        var table = new Table(UnitValue.CreatePercentArray([5.5f, 9f, 25.5f, 11f, 11f, 9f, 9.6f, 9.7f, 9.7f]))
            .SetWidth(UnitValue.CreatePercentValue(100))
            .SetMarginBottom(12);
        table.AddHeaderCell(new Cell(1, 9)
            .Add(new Paragraph($"Продолжение Таблицы {tableNumber}")
                .SetFont(fonts.Regular)
                .SetFontSize(CaptionFontSize)
                .SetMargin(0))
            .SetBorder(Border.NO_BORDER)
            .SetPaddingLeft(0)
            .SetPaddingBottom(4));
        table.SetSkipFirstHeader(true);

        table.AddCell(ResultCell(facultyCode, fonts.Bold, TextAlignment.CENTER, colSpan: 9, background: ResultTitleColor));
        table.AddCell(ResultCell("№", fonts.Bold, TextAlignment.CENTER, rowSpan: 2, background: ResultHeaderColor));
        table.AddCell(ResultCell("Группа", fonts.Bold, TextAlignment.CENTER, rowSpan: 2, background: ResultHeaderColor));
        table.AddCell(ResultCell(
            $"Дисциплина\nс формой контроля «{CategoryLabel(category)}»",
            fonts.Bold,
            TextAlignment.CENTER,
            rowSpan: 2,
            background: ResultHeaderColor));
        table.AddCell(ResultCell(isCredit ? "%" : "Средний балл", fonts.Bold, TextAlignment.CENTER,
            colSpan: 2, background: ResultHeaderColor));
        table.AddCell(ResultCell("Количество обучающихся", fonts.Bold, TextAlignment.CENTER,
            colSpan: 4, background: ResultHeaderColor));
        foreach (var label in new[]
                 {
                     "Промежуточная аттестация", "Тестирование", "Всего в группе (чел.)",
                     "Прошли тестирование (чел.)", "Не допущены к тестированию (чел.)",
                     "Не явилось на тестирование (чел.)"
                 })
            table.AddCell(ResultCell(label, fonts.Bold, TextAlignment.CENTER, background: ResultHeaderColor));

        var programNumber = 0;
        var total = new Attendance();
        foreach (var program in ResultRowsByProgram(rows))
        {
            programNumber++;
            table.AddCell(ResultCell($"{programNumber}. ОП «{program.Key}»", fonts.Bold, TextAlignment.CENTER,
                colSpan: 9, background: ResultTitleColor));
            var rowNumber = 0;
            foreach (var row in program
                         .OrderBy(item => item.Section.GroupName, StringComparer.CurrentCulture)
                         .ThenBy(item => item.Section.DisciplineName, StringComparer.CurrentCulture))
            {
                rowNumber++;
                var section = row.Section;
                var attendance = row.Attendance;
                total += attendance;
                var interim = isCredit
                    ? FormatPercent(attendance.Roster - attendance.NotAdmitted, attendance.Roster, decimals: 0)
                    : FormatAverage(AverageInterimGrade(section));
                table.AddCell(ResultCell($"{programNumber}.{rowNumber}.", fonts.Regular, TextAlignment.LEFT));
                table.AddCell(ResultCell(section.GroupName, fonts.Regular, TextAlignment.LEFT));
                table.AddCell(ResultCell(section.DisciplineName, fonts.Regular, TextAlignment.LEFT));
                table.AddCell(ResultCell(interim, fonts.Regular, TextAlignment.CENTER));
                table.AddCell(ResultCell(FormatTestingScore(row.Score, isCredit), fonts.Regular, TextAlignment.CENTER));
                table.AddCell(ResultCell(attendance.Roster.ToString(CultureInfo.InvariantCulture), fonts.Regular,
                    TextAlignment.CENTER));
                table.AddCell(ResultCell(attendance.Passed.ToString(CultureInfo.InvariantCulture), fonts.Regular,
                    TextAlignment.CENTER));
                table.AddCell(ResultCell(attendance.NotAdmitted.ToString(CultureInfo.InvariantCulture),
                    fonts.Regular, TextAlignment.CENTER));
                table.AddCell(ResultCell(attendance.Absent.ToString(CultureInfo.InvariantCulture), fonts.Regular,
                    TextAlignment.CENTER));
            }
        }

        table.AddCell(ResultCell("Всего (чел.):", fonts.Bold, TextAlignment.LEFT, colSpan: 5));
        foreach (var value in new[] { total.Roster, total.Passed, total.NotAdmitted, total.Absent })
            table.AddCell(ResultCell(value.ToString(CultureInfo.InvariantCulture), fonts.Regular, TextAlignment.CENTER));
        return table;
    }

    private static IOrderedEnumerable<IGrouping<string, ResultRow>> ResultRowsByProgram(IEnumerable<ResultRow> rows) =>
        rows.GroupBy(row => row.Section.StudyProgramName.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.CurrentCulture);

    private static string DescribeScoreRange(IReadOnlyList<ResultRow> rows, bool isCredit)
    {
        var scored = rows.Where(row => row.Score.HasValue).ToList();
        if (scored.Count == 0)
            return "Для расчёта показателей ПОЗ нет данных.";

        var minimum = scored.Min(row => row.Score);
        var maximum = scored.Max(row => row.Score);
        var metric = isCredit ? "Доля положительных результатов" : "Средний балл";
        var minText = FormatTestingScore(minimum, isCredit);
        if (scored.Count == 1)
            return $"{metric} по дисциплине «{scored[0].Section.DisciplineName}»: {minText}.";

        if (minimum == maximum)
            return $"{metric} во всех строках с результатами: {minText}.";

        var best = scored.Where(row => row.Score == maximum).ToList();
        var weakest = scored.Where(row => row.Score == minimum).ToList();
        var maxText = FormatTestingScore(maximum, isCredit);
        return $"{metric} по строкам таблицы: от {minText} до {maxText}. " +
               $"Дисциплины с наибольшим результатом ({maxText}): {DescribeExtremes(best, weakest)}. " +
               $"Дисциплины с наименьшим результатом ({minText}): {DescribeExtremes(weakest, best)}.";
    }

    private static string DescribeExtremes(IEnumerable<ResultRow> rows, IEnumerable<ResultRow> opposite)
    {
        var comparer = StringComparer.CurrentCultureIgnoreCase;
        var sharedNames = opposite.Select(row => row.Section.DisciplineName.Trim()).ToHashSet(comparer);
        return FormatShortList(rows.GroupBy(row => row.Section.DisciplineName.Trim(), comparer)
            .OrderBy(group => group.Key, comparer)
            .Select(group =>
            {
                if (!sharedNames.Contains(group.Key))
                    return $"«{group.Key}»";

                var groups = group.Select(row => row.Section.GroupName).Distinct(comparer).OrderBy(name => name, comparer);
                return $"«{group.Key}» (гр. {FormatShortList(groups)})";
            }));
    }

    private static string DescribeTableAttendance(IReadOnlyList<ResultRow> rows)
    {
        var roster = rows.Sum(row => row.Attendance.Roster);
        if (roster == 0)
            return "Данных для расчёта посещаемости нет.";

        var absences = rows.Sum(row => row.Attendance.Absent);
        if (absences == 0)
            return "По данным таблицы неявок нет.";

        var programs = ResultRowsByProgram(rows)
            .Select(group => (Name: group.Key, Absences: group.Sum(row => row.Attendance.Absent)))
            .ToList();
        var maximum = programs.Max(program => program.Absences);
        var affectedPrograms = programs
            .Where(program => program.Absences == maximum && !string.IsNullOrWhiteSpace(program.Name))
            .Select(program => $"«{program.Name}»")
            .ToList();
        var focus = affectedPrograms.Count > 0
            ? $", особенно на ОП {FormatShortList(affectedPrograms)}, где неявок больше всего"
            : string.Empty;
        return $"Доля неявок по строкам таблицы - {FormatPercent(absences, roster)} " +
               $"({absences} {Plural(absences, "случай", "случая", "случаев")}). " +
               $"Следует уделить внимание посещаемости{focus}.";
    }

    private static string FormatShortList(IEnumerable<string> names)
    {
        const int maxNames = 4;
        var items = names.ToList();
        return items.Count switch
        {
            0 or 1 => string.Join(", ", items),
            <= maxNames => $"{string.Join(", ", items.Take(items.Count - 1))} и {items[^1]}",
            _ => $"{string.Join(", ", items.Take(maxNames))} и ещё {items.Count - maxNames}"
        };
    }

    private static Cell ResultCell(
        string text,
        PdfFont font,
        TextAlignment alignment,
        int rowSpan = 1,
        int colSpan = 1,
        Color? background = null)
    {
        var cell = new Cell(rowSpan, colSpan)
            .Add(new Paragraph(ReportPdfText.NormalizeDashes(text))
                .SetFont(font)
                .SetFontSize(ResultTableFontSize)
                .SetMultipliedLeading(1f)
                .SetMargin(0)
                .SetTextAlignment(alignment))
            .SetVerticalAlignment(VerticalAlignment.MIDDLE)
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
            .SetPaddingTop(0.5f)
            .SetPaddingBottom(0.5f)
            .SetPaddingLeft(2)
            .SetPaddingRight(2);
        if (background is not null)
            cell.SetBackgroundColor(background);
        return cell;
    }

    private static void AddConclusions(Document document, ReportModel model, Fonts fonts, Dictionary<string, int> pages)
    {
        document.Add(TrackedHeading("Выводы", ConclusionKey, fonts.Bold, pages));
        var programCount = CountPrograms(model.Sections).Total;
        var groupCount = CountGroups(model.Sections);
        AddParagraph(document,
            $"Охват проверки в {model.PeriodPrepositional}: {programCount} " +
            $"{Plural(programCount, "образовательная программа", "образовательные программы", "образовательных программ")} " +
            $"и {groupCount} {Plural(groupCount, "учебная группа", "учебные группы", "учебных групп")}.",
            fonts.Regular);

        AddParagraph(document,
            model.Attendance.Roster > 0
                ? FormatAttendanceSentence("Проверку остаточных знаний прошли", model.Attendance)
                : "Нет данных для расчёта доли участия в проверке.",
            fonts.Regular);

        var (analysis, deviations) = SummarizeResultComparison(model.Sections);
        if (deviations > 0)
        {
            analysis += $" Критическим считается различие средних баллов более чем на {ExamDeviationThreshold.ToString(Russian)} " +
                        $"балла или долей положительных результатов по зачётам более чем на {CreditDeviationThreshold.ToString(Russian)} п. п. " +
                        "Рекомендуется рассмотреть эти результаты на заседаниях соответствующих кафедр.";
        }

        AddParagraph(document, analysis, fonts.Regular);
    }

    private static (string Text, int Deviations) SummarizeResultComparison(
        IReadOnlyCollection<AnalyticalReportSectionDto> sections)
    {
        var comparable = sections.Where(HasComparableResults).ToList();
        if (comparable.Count == 0)
            return ("Данных для сравнения результатов промежуточной аттестации и ПОЗ недостаточно.", 0);

        var deviations = comparable.Count(HasCriticalDeviation);
        var summary = "Результаты промежуточной аттестации и ПОЗ сопоставлены по " +
                      $"{comparable.Count} {Plural(comparable.Count, "позиции", "позициям", "позициям")} " +
                      $"из {sections.Count} (группа и дисциплина).";
        var deviationSummary = deviations == 0
            ? "Критических отклонений не выявлено."
            : $"Критические отклонения выявлены по {deviations} {Plural(deviations, "позиции", "позициям", "позициям")}.";
        return ($"{summary} {deviationSummary}", deviations);
    }

    private static void AddAppendixTables(Document document, ReportModel model, Fonts fonts, Dictionary<string, int> pages)
    {
        if (model.AbbreviationsAppendixNumber is { } abbreviationsAppendix)
        {
            document.Add(TrackedAppendixLabel(abbreviationsAppendix, AbbreviationsKey, fonts.Bold, pages));
            document.Add(CenteredLine("Список используемых сокращений", fonts.Bold, CaptionFontSize).SetMarginBottom(4));
            var abbreviations = new Table(UnitValue.CreatePercentArray([8f, 70f, 22f]))
                .SetWidth(UnitValue.CreatePercentValue(100));
            foreach (var label in new[] { "№", "Наименование", "Сокращение" })
                abbreviations.AddHeaderCell(AppendixCell(label, fonts.Bold, CaptionFontSize, TextAlignment.CENTER));
            for (var index = 0; index < model.Abbreviations.Count; index++)
            {
                var item = model.Abbreviations[index];
                abbreviations.AddCell(AppendixCell((index + 1).ToString(CultureInfo.InvariantCulture), fonts.Regular,
                    CaptionFontSize, TextAlignment.LEFT));
                abbreviations.AddCell(AppendixCell(item.Name, fonts.Regular, CaptionFontSize, TextAlignment.JUSTIFIED));
                abbreviations.AddCell(AppendixCell(item.Code, fonts.Bold, CaptionFontSize, TextAlignment.LEFT));
            }

            document.Add(abbreviations);
        }

        // Faculty group tables are landscape, as in the sample report.
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4.Rotate());
        foreach (var faculty in model.Faculties)
        {
            if (faculty.Index > 1 || model.AbbreviationsAppendixNumber.HasValue)
                document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            document.Add(TrackedAppendixLabel(faculty.AppendixNumber, FacultyAppendixKey(faculty.Index), fonts.Bold,
                pages));
            document.Add(CenteredLine(faculty.Name.ToUpper(Russian), fonts.Bold, CaptionFontSize).SetMarginBottom(6));
            document.Add(CreateGroupDetailsTable(model, faculty, fonts));
        }
    }

    private static Table CreateGroupDetailsTable(ReportModel model, FacultyModel faculty, Fonts fonts)
    {
        var table = new Table(UnitValue.CreatePercentArray([5f, 10f, 16f, 18f, 21f, 12f, 18f]))
            .SetWidth(UnitValue.CreatePercentValue(100));
        foreach (var label in new[]
                 {
                     "№", "Группа", "Шифр и наименование направления (специальности)", "Образовательная программа",
                     "Дисциплина", "Кафедра", "ФИО ППС"
                 })
            table.AddHeaderCell(AppendixCell(label, fonts.Bold, AppendixTableFontSize, TextAlignment.CENTER));

        var groupNumber = 0;
        foreach (var group in faculty.Sections
                     .GroupBy(section => (section.GroupName, section.StudyProgramCode, section.StudyProgramName))
                     .OrderBy(item => item.Key.GroupName, StringComparer.CurrentCulture)
                     .ThenBy(item => item.Key.StudyProgramCode, StringComparer.CurrentCulture))
        {
            groupNumber++;
            var rows = group.OrderBy(section => section.DisciplineName, StringComparer.CurrentCulture).ToList();
            table.AddCell(AppendixCell(groupNumber.ToString(CultureInfo.InvariantCulture), fonts.Regular,
                AppendixTableFontSize, TextAlignment.LEFT, rows.Count));
            table.AddCell(AppendixCell(group.Key.GroupName, fonts.Regular, AppendixTableFontSize, TextAlignment.LEFT,
                rows.Count));
            table.AddCell(AppendixCell(group.Key.StudyProgramCode, fonts.Regular, AppendixTableFontSize,
                TextAlignment.LEFT, rows.Count));
            table.AddCell(AppendixCell(group.Key.StudyProgramName, fonts.Regular, AppendixTableFontSize,
                TextAlignment.LEFT, rows.Count));
            foreach (var section in rows)
            {
                table.AddCell(AppendixCell(section.DisciplineName, fonts.Regular, AppendixTableFontSize,
                    TextAlignment.LEFT));
                table.AddCell(AppendixCell(model.AbbreviationFor(section.DepartmentName), fonts.Regular,
                    AppendixTableFontSize, TextAlignment.LEFT));
                table.AddCell(AppendixCell(section.TeacherName, fonts.Regular, AppendixTableFontSize,
                    TextAlignment.LEFT));
            }
        }

        return table;
    }

    private static Cell AppendixCell(
        string text,
        PdfFont font,
        float fontSize,
        TextAlignment alignment,
        int rowSpan = 1) =>
        new Cell(rowSpan, 1)
            .Add(new Paragraph(ReportPdfText.NormalizeDashes(text))
                .SetFont(font)
                .SetFontSize(fontSize)
                .SetMultipliedLeading(1f)
                .SetMargin(0)
                .SetSpacingRatio(1f)
                .SetTextAlignment(alignment))
            .SetVerticalAlignment(VerticalAlignment.TOP)
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
            .SetPaddingTop(1)
            .SetPaddingBottom(1)
            .SetPaddingLeft(3)
            .SetPaddingRight(3);

    private static void AddApproval(Document document, ReportModel model, Fonts fonts)
    {
        document.Add(CenteredLine("Лист согласования", fonts.Bold, BodyFontSize).SetMarginBottom(14));
        var table = new Table(UnitValue.CreatePercentArray([46f, 30f, 24f]))
            .SetWidth(UnitValue.CreatePercentValue(100));
        AddApprovalRow(table, "Начальник отдела контроля образовательного процесса",
            model.Report.EducationControlDepartmentHead, fonts);
        AddApprovalRow(table, "Начальник Центра по учебно-методической работе",
            model.Report.EducationalMethodicalCenterHead, fonts);
        document.Add(table);
    }

    private static void AddApprovalRow(Table table, string position, string? name, Fonts fonts)
    {
        table.AddCell(new Cell()
            .Add(new Paragraph(position)
                .SetFont(fonts.Regular)
                .SetFontSize(BodyFontSize)
                .SetMultipliedLeading(1f)
                .SetTextAlignment(TextAlignment.JUSTIFIED).SetSpacingRatio(1f))
            .SetBorder(Border.NO_BORDER)
            .SetPaddingBottom(28)
            .SetPaddingLeft(0));
        table.AddCell(new Cell()
            .Add(new Paragraph("__________________")
                .SetFont(fonts.Regular)
                .SetFontSize(BodyFontSize)
                .SetMarginTop(10)
                .SetMarginBottom(0)
                .SetTextAlignment(TextAlignment.CENTER))
            .Add(new Paragraph("подпись")
                .SetFont(fonts.Regular)
                .SetFontSize(8)
                .SetItalic()
                .SetMargin(0)
                .SetTextAlignment(TextAlignment.CENTER))
            .SetBorder(Border.NO_BORDER)
            .SetPaddingBottom(28));
        table.AddCell(new Cell()
            .Add(new Paragraph(string.IsNullOrWhiteSpace(name) ? "________________" : ReportPdfText.NormalizeDashes(name.Trim()))
                .SetFont(fonts.Regular)
                .SetFontSize(BodyFontSize)
                .SetMarginTop(10)
                .SetTextAlignment(TextAlignment.LEFT))
            .SetBorder(Border.NO_BORDER)
            .SetPaddingBottom(28)
            .SetPaddingRight(0));
    }

    private static byte[] MergeReportParts(
        ReportModel model,
        byte[] frontPdf,
        byte[] bodyPdf,
        byte[] tablesPdf,
        byte[] approvalPdf,
        Func<(PdfFont regular, PdfFont bold)> loadFonts)
    {
        using var output = new MemoryStream();
        using (var destination = new PdfDocument(new PdfWriter(output)))
        {
            var (regular, bold) = loadFonts();
            var merger = new PdfMerger(destination);
            MergePdf(merger, frontPdf);
            MergePdf(merger, bodyPdf);
            if (model.OrderAppendixNumber is { } orderAppendix)
            {
                var firstPage = destination.GetNumberOfPages() + 1;
                foreach (var order in model.Orders)
                    MergePdf(merger, order.Content);
                FitAppendixPages(destination, firstPage, orderAppendix, bold);
            }

            if (tablesPdf.Length > 0)
                MergePdf(merger, tablesPdf);
            for (var index = 0; index < model.OtherDocuments.Count; index++)
            {
                var firstPage = destination.GetNumberOfPages() + 1;
                MergePdf(merger, model.OtherDocuments[index].Content);
                FitAppendixPages(destination, firstPage, model.FirstOtherAppendixNumber + index, bold);
            }

            MergePdf(merger, approvalPdf);
            for (var pageNumber = 2; pageNumber <= destination.GetNumberOfPages(); pageNumber++)
                StampPageNumber(destination, destination.GetPage(pageNumber), pageNumber, regular);
        }

        return output.ToArray();
    }

    private static void MergePdf(PdfMerger merger, byte[] pdfBytes)
    {
        using var sourceStream = new MemoryStream(pdfBytes, writable: false);
        using var source = new PdfDocument(new PdfReader(sourceStream));
        merger.Merge(source, 1, source.GetNumberOfPages());
    }

    private static void FitAppendixPages(PdfDocument document, int firstPage, int appendixNumber, PdfFont boldFont)
    {
        for (var pageNumber = firstPage; pageNumber <= document.GetNumberOfPages(); pageNumber++)
        {
            var page = document.GetPage(pageNumber);
            var isFirst = pageNumber == firstPage;
            FitAppendixPageToA4(page, document, isFirst ? AppendixLabelBand : 0);
            if (!isFirst)
                continue;

            var label = $"Приложение {appendixNumber}";
            var (displayWidth, displayHeight) = DisplayedSize(page);
            var x = displayWidth - RightMargin - boldFont.GetWidth(label, BodyFontSize);
            DrawOnDisplayedPage(page, document, canvas => canvas
                .BeginText()
                .SetFontAndSize(boldFont, BodyFontSize)
                .MoveText(x, displayHeight - 28)
                .ShowText(label)
                .EndText());
        }
    }

    private static void StampPageNumber(PdfDocument document, PdfPage page, int pageNumber, PdfFont font)
    {
        const float fontSize = 11;
        var label = pageNumber.ToString(CultureInfo.InvariantCulture);
        var x = (DisplayedSize(page).Width - font.GetWidth(label, fontSize)) / 2;
        DrawOnDisplayedPage(page, document, canvas => canvas
            .BeginText()
            .SetFontAndSize(font, fontSize)
            .MoveText(x, 22)
            .ShowText(label)
            .EndText());
    }

    private static (float Width, float Height) DisplayedSize(PdfPage page)
    {
        var media = page.GetMediaBox();
        return NormalizeRotation(page.GetRotation()) % 180 == 0
            ? (media.GetWidth(), media.GetHeight())
            : (media.GetHeight(), media.GetWidth());
    }

    // Maps display coordinates to the page's unrotated user space, so labels stay upright.
    private static void DrawOnDisplayedPage(PdfPage page, PdfDocument document, Action<PdfCanvas> draw)
    {
        var media = page.GetMediaBox();
        var canvas = new PdfCanvas(page.NewContentStreamAfter(), page.GetResources(), document).SaveState();
        switch (NormalizeRotation(page.GetRotation()))
        {
            case 90:
                canvas.ConcatMatrix(0, 1, -1, 0, media.GetX() + media.GetWidth(), media.GetY());
                break;
            case 180:
                canvas.ConcatMatrix(-1, 0, 0, -1, media.GetX() + media.GetWidth(), media.GetY() + media.GetHeight());
                break;
            case 270:
                canvas.ConcatMatrix(0, -1, 1, 0, media.GetX(), media.GetY() + media.GetHeight());
                break;
            default:
                canvas.ConcatMatrix(1, 0, 0, 1, media.GetX(), media.GetY());
                break;
        }

        draw(canvas);
        canvas.RestoreState();
    }

    private static int NormalizeRotation(int rotation) => (rotation % 360 + 360) % 360;

    private static void FitAppendixPageToA4(PdfPage page, PdfDocument document, float topBand)
    {
        var source = page.GetCropBox();
        var rotation = NormalizeRotation(page.GetRotation());
        // Keep the source orientation (landscape schedules stay landscape, as in the sample) so the page is filled.
        var target = source.GetWidth() > source.GetHeight() ? PageSize.A4.Rotate() : PageSize.A4;
        var media = page.GetMediaBox();
        var unit = page.GetPdfObject().GetAsNumber(PdfName.UserUnit)?.FloatValue() ?? 1;
        if (topBand <= 0 &&
            unit == 1 &&
            Math.Abs(media.GetWidth() - target.GetWidth()) <= 1 &&
            Math.Abs(media.GetHeight() - target.GetHeight()) <= 1 &&
            Math.Abs(source.GetWidth() - target.GetWidth()) <= 1 &&
            Math.Abs(source.GetHeight() - target.GetHeight()) <= 1)
            return;

        var area = rotation switch
        {
            90 => new Rectangle(topBand, 0, target.GetWidth() - topBand, target.GetHeight()),
            180 => new Rectangle(0, topBand, target.GetWidth(), target.GetHeight() - topBand),
            270 => new Rectangle(0, 0, target.GetWidth() - topBand, target.GetHeight()),
            _ => new Rectangle(0, 0, target.GetWidth(), target.GetHeight() - topBand)
        };
        var scale = Math.Min(area.GetWidth() / source.GetWidth(), area.GetHeight() / source.GetHeight());
        var freeX = area.GetWidth() - source.GetWidth() * scale;
        var freeY = area.GetHeight() - source.GetHeight() * scale;
        // Center across the page, but pin to the displayed top so no gap appears under the appendix label.
        var (offsetX, offsetY) = rotation switch
        {
            90 => (0f, freeY / 2),
            180 => (freeX / 2, 0f),
            270 => (freeX, freeY / 2),
            _ => (freeX / 2, freeY)
        };
        var x = area.GetX() + offsetX - source.GetX() * scale;
        var y = area.GetY() + offsetY - source.GetY() * scale;

        // Wrap the existing streams so text stays selectable and the original crop is respected.
        new PdfCanvas(page.NewContentStreamBefore(), page.GetResources(), document)
            .SaveState().ConcatMatrix(scale, 0, 0, scale, x, y)
            .Rectangle(source).Clip().EndPath();
        page.NewContentStreamAfter().GetOutputStream().WriteBytes("Q\n"u8.ToArray());

        foreach (var annotation in page.GetAnnotations())
        {
            var rectangle = annotation.GetRectangle().ToRectangle();
            annotation.SetRectangle(new PdfArray(new Rectangle(
                rectangle.GetX() * scale + x, rectangle.GetY() * scale + y,
                rectangle.GetWidth() * scale, rectangle.GetHeight() * scale)));
            if (annotation.GetPdfObject().GetAsArray(PdfName.QuadPoints) is { } points)
            {
                for (var index = 0; index < points.Size(); index++)
                    points.Set(index, new PdfNumber(points.GetAsNumber(index).FloatValue() * scale +
                                                    (index % 2 == 0 ? x : y)));
            }
        }

        page.SetMediaBox(target).SetCropBox(target);
        var pageObject = page.GetPdfObject();
        pageObject.Remove(PdfName.UserUnit);
        // Source trim/bleed/art boxes no longer match the rescaled content.
        pageObject.Remove(PdfName.TrimBox);
        pageObject.Remove(PdfName.BleedBox);
        pageObject.Remove(PdfName.ArtBox);
    }

    private static int CountPdfPages(byte[] content)
    {
        using var sourceStream = new MemoryStream(content, writable: false);
        using var source = new PdfDocument(new PdfReader(sourceStream));
        return source.GetNumberOfPages();
    }

    private static Paragraph TrackedHeading(string text, string key, PdfFont font, IDictionary<string, int> pages)
    {
        var paragraph = CenteredLine(text, font, BodyFontSize)
            .SetMultipliedLeading(1.5f)
            .SetKeepWithNext(true)
            .SetMarginBottom(2);
        paragraph.SetNextRenderer(new PageTrackingRenderer(paragraph, pages, key));
        return paragraph;
    }

    private static Paragraph TrackedAppendixLabel(
        int appendixNumber,
        string key,
        PdfFont font,
        IDictionary<string, int> pages)
    {
        var paragraph = new Paragraph($"Приложение {appendixNumber}")
            .SetFont(font)
            .SetFontSize(BodyFontSize)
            .SetTextAlignment(TextAlignment.RIGHT)
            .SetKeepWithNext(true)
            .SetMarginTop(0)
            .SetMarginBottom(6);
        paragraph.SetNextRenderer(new PageTrackingRenderer(paragraph, pages, key));
        return paragraph;
    }

    private static Paragraph CenteredLine(string text, PdfFont font, float fontSize) =>
        new Paragraph(ReportPdfText.NormalizeDashes(text))
            .SetFont(font)
            .SetFontSize(fontSize)
            .SetTextAlignment(TextAlignment.CENTER)
            .SetMultipliedLeading(1.15f)
            .SetMarginTop(0)
            .SetMarginBottom(0);

    private static void AddParagraph(Document document, string text, PdfFont font, float marginTop = 0) =>
        document.Add(new Paragraph(ReportPdfText.NormalizeDashes(text))
            .SetFont(font)
            .SetFontSize(BodyFontSize)
            .SetMultipliedLeading(1.5f)
            .SetFirstLineIndent(FirstLineIndent)
            .SetTextAlignment(TextAlignment.JUSTIFIED).SetSpacingRatio(1f)
            .SetMarginTop(marginTop)
            .SetMarginBottom(0));

    private static void AddCaption(Document document, string text, PdfFont font) =>
        document.Add(new Paragraph(ReportPdfText.NormalizeDashes(text))
            .SetFont(font)
            .SetFontSize(CaptionFontSize)
            .SetMultipliedLeading(1.3f)
            .SetFirstLineIndent(FirstLineIndent)
            .SetTextAlignment(TextAlignment.JUSTIFIED).SetSpacingRatio(1f)
            .SetKeepWithNext(true)
            .SetMarginTop(12)
            .SetMarginBottom(3));

    private static Table SummaryTable(float[] widths) =>
        new Table(UnitValue.CreatePercentArray(widths))
            .SetWidth(UnitValue.CreatePercentValue(100));

    private static void AddSummaryHeader(Table table, IReadOnlyList<string> labels, PdfFont font, Color? background)
    {
        foreach (var label in labels)
        {
            var cell = SummaryCell(label, font, SummaryHeaderFontSize, TextAlignment.CENTER)
                .SetVerticalAlignment(VerticalAlignment.TOP);
            if (background is not null)
                cell.SetBackgroundColor(background);
            table.AddHeaderCell(cell);
        }
    }

    private static void AddSummaryRow(
        Table table,
        string number,
        string name,
        IReadOnlyList<string> values,
        PdfFont font)
    {
        table.AddCell(SummaryCell(number, font, SummaryTableFontSize, TextAlignment.CENTER));
        table.AddCell(SummaryCell(name, font, SummaryTableFontSize, TextAlignment.LEFT));
        foreach (var value in values)
            table.AddCell(SummaryCell(value, font, SummaryTableFontSize, TextAlignment.CENTER));
    }

    private static void AddSummaryTotal(Table table, string label, IReadOnlyList<string> values, PdfFont font)
    {
        table.AddCell(SummaryCell(label, font, SummaryTableFontSize, TextAlignment.LEFT, colSpan: 2));
        foreach (var value in values)
            table.AddCell(SummaryCell(value, font, SummaryTableFontSize, TextAlignment.CENTER));
    }

    private static Cell SummaryCell(string text, PdfFont font, float fontSize, TextAlignment alignment, int colSpan = 1) =>
        new Cell(1, colSpan)
            .Add(new Paragraph(ReportPdfText.NormalizeDashes(text))
                .SetFont(font)
                .SetFontSize(fontSize)
                .SetMultipliedLeading(1f)
                .SetMargin(0)
                .SetTextAlignment(alignment))
            .SetVerticalAlignment(VerticalAlignment.MIDDLE)
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
            .SetPaddingTop(0.5f)
            .SetPaddingBottom(1)
            .SetPaddingLeft(3)
            .SetPaddingRight(3);

    private static string FormatOrderReference(AnalyticalReportPdfDto report)
    {
        var builder = new StringBuilder("Приказа");
        if (!string.IsNullOrWhiteSpace(report.OrderNumber))
            builder.Append(" №").Append(report.OrderNumber.Trim());
        if (report.OrderDate is { } orderDate)
            builder.Append(" от ").Append(orderDate.ToString("dd.MM.yyyy", Russian));
        var name = string.IsNullOrWhiteSpace(report.OrderName)
            ? "О проведении проверки остаточных знаний обучающихся"
            : report.OrderName.Trim().Trim('«', '»', '"');
        return builder.Append(" «").Append(name).Append('»').ToString();
    }

    private static string FormatAttendanceSentence(string prefix, Attendance attendance) =>
        $"{prefix} {attendance.Passed} обучающихся ({FormatPercent(attendance.Passed, attendance.Roster)}). " +
        $"Не допущены к тестированию {attendance.NotAdmitted} обучающихся " +
        $"({FormatPercent(attendance.NotAdmitted, attendance.Roster)}). " +
        $"Не явилось на тестирование {attendance.Absent} обучающихся " +
        $"({FormatPercent(attendance.Absent, attendance.Roster)}).";

    private static string FormatDate(DateOnly date) => date.ToString("dd.MM.yyyy", Russian);

    private static string FormatPercent(int part, int total, int decimals = 1)
    {
        if (total <= 0)
            return "-";

        var value = RoundedPercentage(part, total, decimals);
        return value.ToString(decimals == 0 ? "0" : "0.#", Russian) + "%";
    }

    private static decimal RoundedPercentage(int part, int total, int decimals) =>
        Math.Round(part * 100m / total, decimals, MidpointRounding.AwayFromZero);

    private static string FormatTestingScore(decimal? score, bool isCredit) =>
        isCredit && score is { } percentage ? percentage.ToString("0", Russian) + "%" : FormatAverage(score);

    private static string FormatAverage(decimal? value) =>
        value?.ToString("0.0", Russian) ?? "-";

    private static string FormatCount(int value) =>
        value == 0 ? "-" : value.ToString(CultureInfo.InvariantCulture);

    private static string DisciplineCount(int count) =>
        $"{count} {Plural(count, "дисциплина", "дисциплины", "дисциплин")}";

    private static string Plural(int count, string one, string few, string many)
    {
        var lastTwo = Math.Abs(count) % 100;
        if (lastTwo is >= 11 and <= 14)
            return many;

        return (lastTwo % 10) switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many
        };
    }

    private static string CategoryLabel(string category) =>
        category switch
        {
            ExamCategory => "экзамен",
            CreditCategory => "зачет",
            _ => category.ToLower(Russian)
        };

    private static string AssessmentCategory(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant().Replace('ё', 'е');
        if (normalized is "экзамен" or "exam")
            return ExamCategory;
        if (normalized is "зачет" or "credit")
            return CreditCategory;
        return string.IsNullOrWhiteSpace(value) || normalized is "unknown" or "не определен"
            ? "Не определён"
            : "Смешанный тип";
    }

    private static int AssessmentCategoryOrder(string category) =>
        category switch
        {
            ExamCategory => 0,
            CreditCategory => 1,
            _ => 2
        };

    private static int CountGroups(IEnumerable<AnalyticalReportSectionDto> sections) =>
        sections.Select(GroupKey).Distinct().Count();

    private static int CountDisciplines(IEnumerable<AnalyticalReportSectionDto> sections, string? category = null) =>
        sections.Where(section => category is null || AssessmentCategory(section.AssessmentType) == category)
            .Select(section => (GroupKey(section), section.DisciplineName))
            .Distinct()
            .Count();

    private static (int Total, int Bachelor, int Specialist, int Master) CountPrograms(
        IEnumerable<AnalyticalReportSectionDto> sections)
    {
        var programs = sections
            .Select(section => (section.FacultyName, Code: section.StudyProgramCode.Trim(),
                Name: section.StudyProgramName.Trim()))
            .Distinct()
            .ToList();
        return (
            programs.Count,
            programs.Count(program => ProgramLevel(program.Code) == "03"),
            programs.Count(program => ProgramLevel(program.Code) == "05"),
            programs.Count(program => ProgramLevel(program.Code) == "04"));
    }

    private static string? ProgramLevel(string code)
    {
        var match = Regex.Match(code, @"^\s*\d{2}\.(\d{2})\.\d{2}");
        return match.Success ? match.Groups[1].Value : null;
    }

    private static (string FacultyName, string StudyProgramCode, string GroupName) GroupKey(
        AnalyticalReportSectionDto section) =>
        (section.FacultyName, section.StudyProgramCode, section.GroupName);

    private static Attendance SectionAttendance(AnalyticalReportSectionDto section) =>
        CreateAttendance(
            section.RosterStudentCount,
            section.Students.Select(student => (TookTesting(student), IsNotAdmitted(student))).ToList());

    private static Attendance GroupAttendance(IEnumerable<AnalyticalReportSectionDto> groupSections)
    {
        var sections = groupSections.ToList();
        var students = sections.SelectMany(section => section.Students)
            .GroupBy(student => student.StudentNumber)
            .Select(student => (student.Any(TookTesting), student.Any(IsNotAdmitted)))
            .ToList();
        return CreateAttendance(sections.Max(section => section.RosterStudentCount ?? 0), students);
    }

    private static Attendance AttendanceByGroups(IEnumerable<AnalyticalReportSectionDto> sections) =>
        sections.GroupBy(GroupKey)
            .Select(GroupAttendance)
            .Aggregate(new Attendance(), (total, group) => total + group);

    private static Attendance CreateAttendance(int? rosterCount, IReadOnlyList<(bool Passed, bool NotAdmitted)> students)
    {
        var passed = students.Count(student => student.Passed);
        var notAdmitted = students.Count(student => !student.Passed && student.NotAdmitted);
        var roster = Math.Max(rosterCount ?? 0, 0);
        if (roster == 0)
            roster = students.Count;
        roster = Math.Max(roster, passed + notAdmitted);
        return new Attendance(roster, passed, notAdmitted, roster - passed - notAdmitted);
    }

    private static decimal? AverageInterimGrade(AnalyticalReportSectionDto section) =>
        Average(section.Students.Select(student => ToFivePointGrade(student.InterimAssessment)));

    private static decimal? AverageTestingGrade(AnalyticalReportSectionDto section) =>
        Average(section.Students.Where(TookTesting).Select(student => ToFivePointGrade(student.TestingResult)));

    private static decimal? Average(IEnumerable<decimal?> values)
    {
        var numbers = values.Where(value => value.HasValue).Select(value => value!.Value).ToList();
        return numbers.Count == 0 ? null : numbers.Average();
    }

    private static decimal? TestingScore(AnalyticalReportSectionDto section, Attendance attendance, bool isCredit)
    {
        if (!isCredit)
            return AverageTestingGrade(section) is { } average
                ? Math.Round(average, 1, MidpointRounding.AwayFromZero)
                : null;

        var outcomes = section.Students.Where(TookTesting).Select(student => IsPositiveResult(student.TestingResult)).ToList();
        return attendance.Roster > 0 && outcomes.Any(outcome => outcome.HasValue)
            ? RoundedPercentage(outcomes.Count(outcome => outcome == true), attendance.Roster, decimals: 0)
            : null;
    }

    private static bool HasComparableResults(AnalyticalReportSectionDto section) =>
        AssessmentCategory(section.AssessmentType) == CreditCategory
            ? section.Students.Any(student =>
                TookTesting(student) && IsPositiveResult(student.InterimAssessment) is not null &&
                IsPositiveResult(student.TestingResult) is not null)
            : AverageInterimGrade(section).HasValue && AverageTestingGrade(section).HasValue;

    private static bool HasCriticalDeviation(AnalyticalReportSectionDto section)
    {
        if (AssessmentCategory(section.AssessmentType) != CreditCategory)
            return Math.Abs(AverageInterimGrade(section)!.Value - AverageTestingGrade(section)!.Value) >
                   ExamDeviationThreshold;

        var students = section.Students.Where(student =>
                TookTesting(student) && IsPositiveResult(student.InterimAssessment) is not null &&
                IsPositiveResult(student.TestingResult) is not null)
            .ToList();
        var interimShare = students.Count(student => IsPositiveResult(student.InterimAssessment) == true) * 100m /
                           students.Count;
        var testingShare = students.Count(student => IsPositiveResult(student.TestingResult) == true) * 100m /
                           students.Count;
        return Math.Abs(interimShare - testingShare) > CreditDeviationThreshold;
    }

    private static bool TookTesting(AnalyticalStudentResultDto student) =>
        !string.IsNullOrWhiteSpace(student.TestingResult) &&
        !IsAbsenceMark(student.TestingResult) &&
        !IsNotAdmittedMark(student.TestingResult);

    private static bool IsNotAdmitted(AnalyticalStudentResultDto student) =>
        IsNotAdmittedMark(student.TestingResult) ||
        IsNotAdmittedMark(student.InterimAssessment) ||
        IsAbsenceMark(student.InterimAssessment) ||
        IsPositiveResult(student.InterimAssessment) == false;

    private static bool IsAbsenceMark(string? value)
    {
        var letters = Letters(value);
        return letters is "ня" or "absent" || letters.Contains("неяв") || letters.Contains("отсутств");
    }

    private static bool IsNotAdmittedMark(string? value) => Letters(value).Contains("недоп");

    private static bool? IsPositiveResult(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var letters = Letters(value);
        if (letters.Contains("незач") || letters.Contains("неуд") || letters.Contains("непринят") || letters == "fail")
            return false;
        if (letters.Contains("зач") || letters.Contains("отл") || letters.Contains("хор") ||
            letters.Contains("удовл") || letters == "pass")
            return true;
        return ToFivePointGrade(value) is { } grade ? grade >= 3 : null;
    }

    // Testing systems may return either a 5-point grade or a percentage score; percentages use the agreed bands: >=85 -> 5, >=70 -> 4, >=50 -> 3, otherwise 2.
    private static decimal? ToFivePointGrade(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var letters = Letters(value);
        if (letters.Contains("неуд"))
            return 2;
        if (letters.Contains("отл"))
            return 5;
        if (letters.Contains("хор"))
            return 4;
        if (letters.Contains("удовл"))
            return 3;

        var normalized = value.Trim().TrimEnd('%').Trim().Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var number))
            return null;

        return number switch
        {
            >= 0 and <= 5 => number,
            > 5 and <= 100 => number >= 85 ? 5 : number >= 70 ? 4 : number >= 50 ? 3 : 2,
            _ => null
        };
    }

    private static string Letters(string? value) =>
        value is null
            ? string.Empty
            : new string(value.ToLowerInvariant().Replace('ё', 'е').Where(char.IsLetter).ToArray());

    private static string FacultyKey(int index) => $"faculty:{index}";

    private static string FacultyAppendixKey(int index) => $"appendix:faculty:{index}";

    private static string OtherDocumentKey(int index) => $"appendix:document:{index}";

    private static string ToGenitive(string name)
    {
        var words = name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < Math.Min(words.Length, 4); index++)
        {
            if (HeadNounGenitives.TryGetValue(words[index], out var noun))
            {
                words[index] = MatchCase(words[index], noun);
                for (var adjective = 0; adjective < index; adjective++)
                    words[adjective] = MatchCase(words[adjective], AdjectiveGenitive(words[adjective])!);
                return string.Join(' ', words);
            }

            if (AdjectiveGenitive(words[index]) is null)
                return name.Trim();
        }

        return name.Trim();
    }

    private static readonly Dictionary<string, string> HeadNounGenitives = new(StringComparer.OrdinalIgnoreCase)
    {
        ["институт"] = "института",
        ["факультет"] = "факультета",
        ["школа"] = "школы",
        ["академия"] = "академии",
        ["центр"] = "центра",
        ["колледж"] = "колледжа",
        ["отделение"] = "отделения",
        ["департамент"] = "департамента"
    };

    private static readonly (string Suffix, string Replacement)[] AdjectiveEndings =
    [
        ("кий", "кого"), ("гий", "гого"), ("хий", "хого"), ("ший", "шего"), ("щий", "щего"), ("жий", "жего"),
        ("чий", "чего"), ("ый", "ого"), ("ий", "его"), ("ой", "ого"), ("шая", "шей"), ("щая", "щей"),
        ("жая", "жей"), ("чая", "чей"), ("ая", "ой"), ("яя", "ей"), ("ое", "ого"), ("ее", "его")
    ];

    private static string? AdjectiveGenitive(string word)
    {
        var lower = word.ToLower(Russian);
        foreach (var (suffix, replacement) in AdjectiveEndings)
        {
            if (lower.Length > suffix.Length + 1 && lower.EndsWith(suffix, StringComparison.Ordinal))
                return lower[..^suffix.Length] + replacement;
        }

        return null;
    }

    private static string MatchCase(string original, string replacement) =>
        original.Length > 0 && char.IsUpper(original[0])
            ? char.ToUpper(replacement[0], Russian) + replacement[1..]
            : replacement;

    private static IReadOnlyList<OrganizationAbbreviation> CreateOrganizationAbbreviations(
        IEnumerable<AnalyticalReportSectionDto> sections)
    {
        var names = sections.SelectMany(section => new[] { section.FacultyName, section.DepartmentName })
            .Where(name => !string.IsNullOrWhiteSpace(name) && !name.Contains("не указан", StringComparison.OrdinalIgnoreCase))
            .GroupBy(NormalizeOrganizationName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First().Trim())
            .ToList();
        var usedCodes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        return names
            .OrderBy(name => name, StringComparer.CurrentCulture)
            .Select(name =>
            {
                var code = CreateOrganizationCode(name);
                usedCodes.TryGetValue(code, out var count);
                usedCodes[code] = ++count;
                return new OrganizationAbbreviation(name, count == 1 ? code : $"{code}-{count}");
            })
            .OrderBy(item => item.Code, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    private static readonly HashSet<string> SkippedAbbreviationWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "в", "во", "с", "со", "по", "на", "для", "к", "о", "об"
    };

    private static string CreateOrganizationCode(string name)
    {
        var text = Regex.Replace(name.Trim(), @"^кафедра\s+", string.Empty, RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "[\"«»“”']", string.Empty);
        text = Regex.Replace(text, @"\s+(имени|им\.)\s.*$", string.Empty, RegexOptions.IgnoreCase);
        var words = Regex.Split(text, @"[\s\-–—,.()/]+").Where(word => word.Length > 0).ToList();
        if (words.Count == 0)
            return "-";
        if (words.Count == 1)
            return char.ToUpper(words[0][0], Russian) + words[0][1..];

        var builder = new StringBuilder();
        foreach (var word in words)
        {
            if (string.Equals(word, "и", StringComparison.OrdinalIgnoreCase))
                builder.Append('и');
            else if (word.All(char.IsDigit))
                builder.Append(word);
            else if (!SkippedAbbreviationWords.Contains(word))
                builder.Append(char.ToUpper(word[0], Russian));
        }

        return builder.ToString();
    }

    private static string NormalizeOrganizationName(string name)
    {
        var normalized = Regex.Replace(name.Trim(), @"^кафедра\s+", string.Empty, RegexOptions.IgnoreCase);
        normalized = Regex.Replace(normalized, "[\"«»“”]", string.Empty).Replace('ё', 'е').Replace('Ё', 'Е');
        return string.Join(' ', normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();
    }

    private sealed record Fonts(PdfFont Regular, PdfFont Bold);

    private sealed record OrganizationAbbreviation(string Name, string Code);

    private sealed record FacultyModel(
        int Index,
        string Name,
        string Code,
        string GenitiveName,
        IReadOnlyList<AnalyticalReportSectionDto> Sections,
        Attendance Attendance,
        int AppendixNumber);

    private sealed record ResultRow(AnalyticalReportSectionDto Section, Attendance Attendance, decimal? Score);

    private readonly record struct Attendance(int Roster, int Passed, int NotAdmitted, int Absent)
    {
        public static Attendance operator +(Attendance left, Attendance right) =>
            new(left.Roster + right.Roster,
                left.Passed + right.Passed,
                left.NotAdmitted + right.NotAdmitted,
                left.Absent + right.Absent);
    }

    private sealed class ReportModel
    {
        public required AnalyticalReportPdfDto Report { get; init; }
        public required IReadOnlyList<AnalyticalReportSectionDto> Sections { get; init; }
        public required IReadOnlyList<FacultyModel> Faculties { get; init; }
        public required IReadOnlyList<OrganizationAbbreviation> Abbreviations { get; init; }
        public required IReadOnlyList<AnalyticalReportAppendixDocumentDto> Orders { get; init; }
        public required IReadOnlyList<AnalyticalReportAppendixDocumentDto> OtherDocuments { get; init; }
        public required Attendance Attendance { get; init; }
        public int? OrderAppendixNumber { get; init; }
        public int? AbbreviationsAppendixNumber { get; init; }
        public int FirstOtherAppendixNumber { get; init; }

        public string PeriodForIntroduction =>
            Report.Period.Replace(" учебного года", " года обучения", StringComparison.OrdinalIgnoreCase);

        public string PeriodGenitive =>
            Report.Period
                .Replace("осенний семестр", "осеннего семестра", StringComparison.OrdinalIgnoreCase)
                .Replace("весенний семестр", "весеннего семестра", StringComparison.OrdinalIgnoreCase);

        public string PeriodPrepositional =>
            Report.Period
                .Replace("осенний семестр", "осеннем семестре", StringComparison.OrdinalIgnoreCase)
                .Replace("весенний семестр", "весеннем семестре", StringComparison.OrdinalIgnoreCase)
                .Replace('/', '-');

        // Moscow time is UTC+3 all year.
        public int ReportYear => Report.GeneratedAt.AddHours(Report.GeneratedAt.Kind == DateTimeKind.Utc ? 3 : 0).Year;

        public string AbbreviationFor(string organizationName)
        {
            var normalized = NormalizeOrganizationName(organizationName);
            return Abbreviations.FirstOrDefault(item =>
                    string.Equals(NormalizeOrganizationName(item.Name), normalized, StringComparison.OrdinalIgnoreCase))
                ?.Code ?? organizationName;
        }

        public static ReportModel Create(AnalyticalReportPdfDto report)
        {
            var sections = report.Sections
                .OrderBy(section => section.FacultyName, StringComparer.CurrentCulture)
                .ThenBy(section => section.GroupName, StringComparer.CurrentCulture)
                .ThenBy(section => section.DisciplineName, StringComparer.CurrentCulture)
                .ToList();
            var abbreviations = CreateOrganizationAbbreviations(sections);
            var orders = report.AppendixDocuments.Where(document => document.IsOrder).ToList();
            var others = report.AppendixDocuments.Where(document => !document.IsOrder).ToList();
            var nextAppendix = 1;
            int? orderAppendix = orders.Count > 0 ? nextAppendix++ : null;
            int? abbreviationsAppendix = abbreviations.Count > 0 ? nextAppendix++ : null;
            var facultyGroups = sections
                .GroupBy(section => section.FacultyName)
                .OrderBy(group => group.Key, StringComparer.CurrentCulture)
                .ToList();
            var faculties = new List<FacultyModel>();
            foreach (var group in facultyGroups)
            {
                var name = group.Key.Trim();
                var normalized = NormalizeOrganizationName(name);
                var code = abbreviations.FirstOrDefault(item =>
                        string.Equals(NormalizeOrganizationName(item.Name), normalized, StringComparison.OrdinalIgnoreCase))
                    ?.Code ?? CreateOrganizationCode(name);
                var facultySections = group.ToList();
                faculties.Add(new FacultyModel(
                    faculties.Count + 1,
                    name,
                    code,
                    ToGenitive(name),
                    facultySections,
                    AttendanceByGroups(facultySections),
                    nextAppendix++));
            }

            return new ReportModel
            {
                Report = report,
                Sections = sections,
                Faculties = faculties,
                Abbreviations = abbreviations,
                Orders = orders,
                OtherDocuments = others,
                Attendance = faculties.Aggregate(new Attendance(), (total, faculty) => total + faculty.Attendance),
                OrderAppendixNumber = orderAppendix,
                AbbreviationsAppendixNumber = abbreviationsAppendix,
                FirstOtherAppendixNumber = nextAppendix
            };
        }
    }

    private sealed class PageTrackingRenderer(Paragraph paragraph, IDictionary<string, int> pages, string key)
        : ParagraphRenderer(paragraph)
    {
        public override IRenderer GetNextRenderer() =>
            new PageTrackingRenderer((Paragraph)GetModelElement(), pages, key);

        public override void Draw(DrawContext drawContext)
        {
            pages.TryAdd(key, GetOccupiedArea().GetPageNumber());
            base.Draw(drawContext);
        }
    }
}
