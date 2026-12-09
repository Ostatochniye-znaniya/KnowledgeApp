using System.Globalization;
using iText.Kernel.Colors;
using iText.Kernel.Events;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Utils;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;
using KnowledgeApp.Application.DTOs;

namespace KnowledgeApp.Application.Services;

internal static class AnalyticalReportPdfTemplate
{
    private const string IntroductionKey = "introduction";
    private const string ConclusionKey = "conclusion";
    private const string ApprovalKey = "approval";
    private static readonly DeviceRgb HeaderColor = new(224, 222, 204);
    private static readonly DeviceRgb GroupColor = new(233, 230, 211);
    private static readonly DeviceRgb AlternateRowColor = new(247, 246, 238);
    private static readonly DeviceRgb MutedTextColor = new(85, 85, 85);
    private const string ResultsAppendixKey = "appendix:results";
    private const string AbbreviationsAppendixKey = "appendix:abbreviations";
    private const string GroupDetailsAppendixKey = "appendix:group-details";
    private const string SupportingDocumentsKey = "system-documents";
    private static readonly (string Name, string Abbreviation)[] DepartmentAbbreviations =
    [
        ("Кафедра \"Автоматика и управление\"", "АиУ"),
        ("Кафедра \"Аппаратурное оформление и автоматизация технологических производств имени профессора М.Б. Генералова\"", "АОиАТП"),
        ("Кафедра \"Гуманитарные дисциплины\"", "ГД"),
        ("Кафедра \"Дизайн\"", "Дизайн"),
        ("Кафедра \"Динамика, прочность машин и сопротивление материалов\"", "ДПМиСМ"),
        ("Кафедра \"Журналистика и массовые коммуникации имени М.Ф. Ненашева\"", "ЖиМК"),
        ("Кафедра \"Информационная безопасность\"", "ИБ"),
        ("Институт графики и искусства книги имени В.А. Фаворского", "ИГРИК"),
        ("Кафедра \"Издательское дело и книговедение\"", "ИДиК"),
        ("Институт издательского дела и журналистики", "ИИДиЖ"),
        ("Кафедра \"Информатика и информационные технологии\"", "ИиИТ"),
        ("Кафедра \"Иллюстрация и эстамп\"", "ИиЭ"),
        ("Кафедра \"Инфокогнитивные технологии\"", "ИКТ"),
        ("Кафедра \"Инновационные материалы принтмедиаиндустрии\"", "ИМП"),
        ("Кафедра \"Иностранные языки\"", "ИЯ"),
        ("Кафедра \"Математика\"", "Математика"),
        ("Кафедра \"Материаловедение\"", "Материаловедение"),
        ("Кафедра \"Менеджмент\"", "Менеджмент"),
        ("Кафедра \"Металлургия\"", "Металлургия"),
        ("Кафедра \"Машины и технологии литейного производства\"", "МиТЛП"),
        ("Кафедра \"Наземные транспортные средства\"", "НТС"),
        ("Кафедра \"Оборудование и технологии сварочного производства\"", "ОиТСП"),
        ("Кафедра \"Обработка материалов давлением и аддитивные технологии\"", "ОМДиАТ"),
        ("Кафедра \"Процессы и аппараты химической технологии\"", "ПАХТ"),
        ("Кафедра \"Промышленное и гражданское строительство\"", "ПГС"),
        ("Кафедра \"Прикладная информатика\"", "ПИ"),
        ("Полиграфический институт", "ПИ"),
        ("Кафедра \"Полиграфические системы\"", "ПС"),
        ("Кафедра \"Промышленная теплоэнергетика\"", "ПТ"),
        ("Кафедра \"Рисунок и живопись\"", "РиЖ"),
        ("Кафедра \"Реклама и связи с общественностью в медиаиндустрии\"", "РИСОМ"),
        ("Кафедра \"Русский язык и история литературы\"", "РЯиИЛ"),
        ("Кафедра \"СМАРТ-технологии\"", "СМАРТ"),
        ("Кафедра \"Стандартизация, метрология и сертификация\"", "СМиС"),
        ("Кафедра \"Технологии и оборудование машиностроения\"", "ТиОМ"),
        ("Кафедра \"Техника и технология горного и нефтегазового производства\"", "ТиТГНП"),
        ("Кафедра \"Техническая механика и компьютерное моделирование\"", "ТМиКМ"),
        ("Кафедра \"Техника низких температур имени П.Л.Капицы\"", "ТНТ"),
        ("Кафедра \"Технологии и управление качеством в полиграфическом и упаковочном производстве\"", "ТУКвПУП"),
        ("Транспортный факультет", "ТФ"),
        ("Кафедра \"Управление персоналом\"", "УП"),
        ("Кафедра \"Физическое воспитание\"", "ФВ"),
        ("Кафедра \"Физика\"", "Физика"),
        ("Факультет информационных технологий", "ФИТ"),
        ("Факультет машиностроения", "ФМ"),
        ("Факультет урбанистики и городского хозяйства", "ФУиГХ"),
        ("Факультет химической технологии и биотехнологии", "ФХТиБ"),
        ("Факультет экономики и управления", "ФЭиУ"),
        ("Кафедра \"ХимБиотех\"", "ХимБиотех"),
        ("Кафедра \"Художественно-техническое оформление печатной продукции\"", "ХТОПП"),
        ("Кафедра \"Экологическая безопасность технических систем\"", "ЭБТС"),
        ("Кафедра \"Энергоустановки для транспорта и малой энергетики\"", "ЭдТиМЭ"),
        ("Кафедра \"Экономика и организация\"", "ЭиО"),
        ("Кафедра \"Электрооборудование и промышленная электроника\"", "ЭиПЭ"),
        ("Кафедра \"Электротехника\"", "Электротехника")
    ];
    private static readonly IReadOnlyDictionary<string, string> DepartmentAbbreviationLookup =
        DepartmentAbbreviations.ToDictionary(
            item => NormalizeOrganizationName(item.Name),
            item => item.Abbreviation,
            StringComparer.OrdinalIgnoreCase);

    public static byte[] Generate(
        AnalyticalReportPdfDto report,
        Func<(PdfFont regular, PdfFont bold)> loadFonts)
    {
        var sections = SortSections(report.Sections);
        var (measurementRegularFont, measurementBoldFont) = loadFonts();
        var pageNumbers = MeasureBodyPages(report, sections, measurementRegularFont, measurementBoldFont);
        var (contentsRegularFont, contentsBoldFont) = loadFonts();
        var tocPageCount = MeasureContentsPages(
            report,
            sections,
            pageNumbers,
            contentsRegularFont,
            contentsBoldFont);

        using var stream = new MemoryStream();
        using (var document = new Document(new PdfDocument(new PdfWriter(stream)), PageSize.A4))
        {
            var (regularFont, boldFont) = loadFonts();
            document.SetMargins(32, 38, 34, 38);
            AddPageNumberHandler(document, regularFont);
            AddCover(document, report, sections, regularFont, boldFont);
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddContents(document, report, sections, pageNumbers, tocPageCount, regularFont, boldFont);
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddReportBody(document, report, sections, pageNumbers, tocPageCount, regularFont, boldFont);
        }

        return MergeAppendixDocuments(stream.ToArray(), report.AppendixDocuments);
    }

    private static Dictionary<string, int> MeasureBodyPages(
        AnalyticalReportPdfDto report,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        using var stream = new MemoryStream();
        var pages = new Dictionary<string, int>();
        using (var document = new Document(new PdfDocument(new PdfWriter(stream)), PageSize.A4))
        {
            document.SetMargins(32, 38, 34, 38);
            AddPageNumberHandler(document, regularFont);
            AddCover(document, report, sections, regularFont, boldFont);
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddReportBody(document, report, sections, pages, 0, regularFont, boldFont);
            document.Flush();
        }

        return pages;
    }

    private static int MeasureContentsPages(
        AnalyticalReportPdfDto report,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        IReadOnlyDictionary<string, int> pageNumbers,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        using var stream = new MemoryStream();
        var pdf = new PdfDocument(new PdfWriter(stream));
        using (var document = new Document(pdf, PageSize.A4))
        {
            document.SetMargins(32, 38, 34, 38);
            AddContents(document, report, sections, pageNumbers, 1000, regularFont, boldFont);
            document.Flush();
            return Math.Max(1, pdf.GetNumberOfPages());
        }
    }

    private static void AddReportBody(
        Document document,
        AnalyticalReportPdfDto report,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        IDictionary<string, int> pageNumbers,
        int contentsPageCount,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        AddSummary(document, report, sections, pageNumbers, contentsPageCount, regularFont, boldFont);
        var tableNumber = 1;
        AddFacultyAnalysis(document, report, sections, pageNumbers, contentsPageCount, regularFont, boldFont, ref tableNumber);
        AddConclusions(document, sections, pageNumbers, contentsPageCount, regularFont, boldFont);
        AddAppendices(document, report, sections, pageNumbers, contentsPageCount, regularFont, boldFont, ref tableNumber);
        AddApprovalSheet(document, report, pageNumbers, contentsPageCount, regularFont, boldFont);
    }

    private static void AddCover(
        Document document,
        AnalyticalReportPdfDto report,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.Add(new Paragraph("МОСКОВСКИЙ ПОЛИТЕХНИЧЕСКИЙ УНИВЕРСИТЕТ")
            .SetFont(boldFont)
            .SetFontSize(13)
            .SetTextAlignment(TextAlignment.CENTER)
            .SetMarginTop(52)
            .SetMarginBottom(62));
        document.Add(new Paragraph("АНАЛИТИЧЕСКИЙ ОТЧЁТ")
            .SetFont(boldFont)
            .SetFontSize(24)
            .SetTextAlignment(TextAlignment.CENTER)
            .SetMarginBottom(12));
        document.Add(new Paragraph("по результатам проверки остаточных знаний обучающихся")
            .SetFont(boldFont)
            .SetFontSize(16)
            .SetTextAlignment(TextAlignment.CENTER)
            .SetMarginBottom(14));
        document.Add(new Paragraph(report.Period)
            .SetFont(regularFont)
            .SetFontSize(13)
            .SetTextAlignment(TextAlignment.CENTER)
            .SetMarginBottom(10));
        document.Add(new Paragraph(report.FacultyName)
            .SetFont(regularFont)
            .SetFontSize(12)
            .SetTextAlignment(TextAlignment.CENTER)
            .SetMarginBottom(36));

        var scope = new Table(UnitValue.CreatePercentArray([1f, 1f, 1f]))
            .UseAllAvailableWidth()
            .SetMarginTop(12);
        AddSummaryCell(scope, "Групп", CountGroups(sections).ToString(), regularFont, boldFont);
        AddSummaryCell(scope, "Групп / дисциплин", CountDisciplines(sections).ToString(), regularFont, boldFont);
        AddSummaryCell(scope, "Записей об обучающихся", CountUniqueStudents(sections).ToString(), regularFont, boldFont);
        document.Add(scope);
        document.Add(new Paragraph($"Дата формирования: {report.GeneratedAt:dd.MM.yyyy}")
            .SetFont(regularFont)
            .SetFontSize(10)
            .SetTextAlignment(TextAlignment.CENTER)
            .SetMarginTop(55));
    }

    private static void AddContents(
        Document document,
        AnalyticalReportPdfDto report,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        IReadOnlyDictionary<string, int> pageNumbers,
        int pageOffset,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        AddHeading(document, "Содержание", boldFont, 18);
        var table = CreateTable([0.55f, 5.3f, 0.65f]);
        AddContentsHeader(table, boldFont);

        AddContentsRow(table, string.Empty, "Введение", GetPage(IntroductionKey), pageOffset, regularFont, boldFont);
        var facultyIndex = 1;
        foreach (var faculty in GroupByFaculty(sections))
        {
            AddContentsRow(
                table,
                facultyIndex.ToString(),
                $"Результаты проверки остаточных знаний {faculty.Key}",
                GetPage(FacultyKey(faculty.Key)),
                pageOffset,
                regularFont,
                boldFont);
            facultyIndex++;
        }

        AddContentsRow(table, string.Empty, "Выводы", GetPage(ConclusionKey), pageOffset, regularFont, boldFont);
        var appendixIndex = 1;
        if (sections.Count > 0)
        {
            AddContentsRow(
                table,
                appendixIndex.ToString(),
                "Приложение 1. Сводные таблицы результатов проверки",
                GetPage(ResultsAppendixKey),
                pageOffset,
                regularFont,
                boldFont);
            appendixIndex++;
        }
        AddContentsRow(
            table,
            appendixIndex.ToString(),
            "Приложение 2. Список сокращений",
            GetPage(AbbreviationsAppendixKey),
            pageOffset,
            regularFont,
            boldFont);
        appendixIndex++;
        if (sections.Count > 0)
        {
            AddContentsRow(
                table,
                appendixIndex.ToString(),
                "Приложение 3. Сведения по учебным группам",
                GetPage(GroupDetailsAppendixKey),
                pageOffset,
                regularFont,
                boldFont);
            appendixIndex++;
        }
        if (report.AppendixDocuments.Count > 0)
        {
            AddContentsRow(
                table,
                appendixIndex.ToString(),
                "Приложение. Документы системы (кроме отчётов преподавателей)",
                GetPage(SupportingDocumentsKey),
                pageOffset,
                regularFont,
                boldFont);
        }
        AddContentsRow(table, string.Empty, "Лист согласования", GetPage(ApprovalKey), pageOffset, regularFont, boldFont);
        document.Add(table);

        int GetPage(string key) => pageNumbers.TryGetValue(key, out var page) ? page : 1;
    }

    private static void AddSummary(
        Document document,
        AnalyticalReportPdfDto report,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        IDictionary<string, int> pageNumbers,
        int pageOffset,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        AddTrackedHeading(document, "Введение. Сводные результаты проверки", IntroductionKey,
            pageNumbers, pageOffset, boldFont, 16);
        AddBody(document,
            $"Проверка остаточных знаний в Московском политехническом университете является инструментом мониторинга оценки уровня знаний обучающихся по ранее изученным дисциплинам (модулям), который проводится два раза в год не ранее чем через 3 месяца после завершения изучения курса. Проверка остаточных знаний (далее — ПОЗ) обучающихся университета за {AcademicPeriodForIntroduction(report.Period)} проводилась во исполнение Приказа №{report.OrderNumber ?? "не указан"} от {FormatDate(report.OrderDate)} «О проведении проверки остаточных знаний обучающихся» (далее — Приказ).",
            regularFont);
        AddBody(document,
            "Основная цель проверки остаточных знаний — оценка уровня остаточных знаний обучающихся по ранее изученным дисциплинам (модулям) в контексте мониторинга эффективности реализуемых образовательных программ и повышения качества подготовки квалифицированных специалистов.",
            regularFont);
        AddBody(document, "Основные задачи проверки остаточных знаний:", regularFont);
        AddBody(document,
            "1. Сбор и анализ информации об уровне остаточных знаний и умений после завершения изучения дисциплин (модулей).",
            regularFont);
        AddBody(document,
            "2. Сравнительный анализ результатов промежуточной аттестации и проверки остаточных знаний обучающихся.",
            regularFont);
        AddBody(document,
            $"Период проведения проверки: с {FormatDate(report.TestingStartDate)} по {FormatDate(report.TestingEndDate)}.",
            regularFont);
        AddBody(document,
            "В отчёт включены только группы и дисциплины, для которых в системе сохранены результаты аттестации и/или тестирования.",
            regularFont);

        var students = GetUniqueStudents(sections);
        var interimCount = students.Count(student => student.Rows.Any(HasInterimResult));
        var testingCount = students.Count(student => student.Rows.Any(HasTestingResult));
        var summary = CreateTable([3.2f, 1.4f]);
        AddSimpleHeader(summary, ["Показатель", "Значение"], boldFont);
        AddDataRow(summary, ["Факультет / институт", report.FacultyName], regularFont);
        AddDataRow(summary, ["Период", report.Period], regularFont);
        AddDataRow(summary, ["Группы", CountGroups(sections).ToString()], regularFont);
        AddDataRow(summary, ["Группы / дисциплины", CountDisciplines(sections).ToString()], regularFont);
        AddDataRow(summary, ["Записи об обучающихся с данными", students.Count.ToString()], regularFont);
        AddDataRow(summary, ["Есть результат промежуточной аттестации", interimCount.ToString()], regularFont);
        AddDataRow(summary, ["Есть результат тестирования", testingCount.ToString()], regularFont);
        AddDataRow(summary, ["Без результата тестирования", (students.Count - testingCount).ToString()], regularFont);
        document.Add(summary);

        AddSubheading(document, "Сводка по факультетам и институтам", boldFont);
        var facultyTable = CreateTable([3f, 0.8f, 1f, 1.2f, 1.2f]);
        AddSimpleHeader(facultyTable,
            ["Факультет / институт", "Группы", "Дисциплины", "С результатом ПА", "С результатом тестирования"],
            boldFont);
        foreach (var faculty in GroupByFaculty(sections))
        {
            var facultyRows = faculty.ToList();
            var facultyStudents = GetUniqueStudents(facultyRows);
            AddDataRow(facultyTable,
            [
                faculty.Key,
                CountGroups(facultyRows).ToString(),
                CountDisciplines(facultyRows).ToString(),
                facultyStudents.Count(student => student.Rows.Any(HasInterimResult)).ToString(),
                facultyStudents.Count(student => student.Rows.Any(HasTestingResult)).ToString()
            ], regularFont, 8);
        }
        document.Add(facultyTable);
        AddBody(document,
            "Число обучающихся в этом отчёте — количество записей, присутствующих хотя бы в одном источнике, а не нормативная численность групп. Если сведения о допуске или явке отсутствуют, в таблицах указано «—».",
            regularFont,
            9,
            MutedTextColor);
    }

    private static void AddFacultyAnalysis(
        Document document,
        AnalyticalReportPdfDto report,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        IDictionary<string, int> pageNumbers,
        int pageOffset,
        PdfFont regularFont,
        PdfFont boldFont,
        ref int tableNumber)
    {
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4.Rotate());
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));

        var facultyIndex = 1;
        foreach (var faculty in GroupByFaculty(sections))
        {
            if (facultyIndex > 1)
                document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));

            var heading = $"{facultyIndex}. Результаты проверки остаточных знаний {faculty.Key}";
            AddTrackedHeading(document, heading, FacultyKey(faculty.Key), pageNumbers, pageOffset, boldFont, 14);
            var facultyRows = faculty.ToList();
            var facultyStudents = GetUniqueStudents(facultyRows);
            AddBody(document,
                BuildFacultyOverview(report.Period, facultyRows, facultyStudents),
                regularFont);
            AddAssessmentTables(document, facultyRows, regularFont, boldFont, ref tableNumber);

            facultyIndex++;
        }
    }

    private static void AddConclusions(
        Document document,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        IDictionary<string, int> pageNumbers,
        int pageOffset,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        AddTrackedHeading(document, "Выводы", ConclusionKey, pageNumbers, pageOffset, boldFont, 16);

        var students = GetUniqueStudents(sections);
        var interimCount = students.Count(student => student.Rows.Any(HasInterimResult));
        var testingCount = students.Count(student => student.Rows.Any(HasTestingResult));
        AddBody(document,
            $"В доступных данных отражены {CountGroups(sections)} групп, {CountDisciplines(sections)} групп / дисциплин и {students.Count} записей об обучающихся.",
            regularFont);
        AddBody(document,
            $"Результаты промежуточной аттестации сохранены для {interimCount} записей; результаты тестирования — для {testingCount}.",
            regularFont);
        AddBody(document,
            "Эти показатели описывают полноту доступных записей, а не успеваемость всего контингента. Без данных о составе групп, максимальном балле теста, недопуске и явке нельзя корректно рассчитать соответствующие доли или сделать вывод о причинах отсутствия результата.",
            regularFont);
    }

    private static void AddAppendices(
        Document document,
        AnalyticalReportPdfDto report,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        IDictionary<string, int> pageNumbers,
        int pageOffset,
        PdfFont regularFont,
        PdfFont boldFont,
        ref int tableNumber)
    {
        if (sections.Count > 0)
        {
            document.GetPdfDocument().SetDefaultPageSize(PageSize.A4.Rotate());
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddTrackedHeading(document,
                "Приложение 1. Сводные таблицы результатов проверки",
                ResultsAppendixKey,
                pageNumbers,
                pageOffset,
                boldFont,
                14);
            foreach (var faculty in GroupByFaculty(sections))
            {
                AddSubheading(document, faculty.Key, boldFont);
                AddAssessmentTables(document, faculty.ToList(), regularFont, boldFont, ref tableNumber);
            }
        }

        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4.Rotate());
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        AddTrackedHeading(document,
            "Приложение 2. Список сокращений",
            AbbreviationsAppendixKey,
            pageNumbers,
            pageOffset,
            boldFont,
            14);
        var abbreviationsTable = CreateTable([0.45f, 7.5f, 1.2f]);
        AddSimpleHeader(abbreviationsTable, ["№", "Наименование", "Сокращение"], boldFont);
        for (var index = 0; index < DepartmentAbbreviations.Length; index++)
        {
            var abbreviation = DepartmentAbbreviations[index];
            AddDataRow(abbreviationsTable,
                [(index + 1).ToString(CultureInfo.InvariantCulture), abbreviation.Name, abbreviation.Abbreviation],
                regularFont,
                7);
        }
        document.Add(abbreviationsTable);

        if (sections.Count > 0)
        {
            document.GetPdfDocument().SetDefaultPageSize(PageSize.A4.Rotate());
            document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
            AddTrackedHeading(document,
                "Приложение 3. Сведения по учебным группам",
                GroupDetailsAppendixKey,
                pageNumbers,
                pageOffset,
                boldFont,
                14);
            foreach (var faculty in GroupByFaculty(sections))
            {
                AddSubheading(document, faculty.Key, boldFont);
                AddGroupDetailsTable(document, faculty.ToList(), regularFont, boldFont);
            }
        }

        if (report.AppendixDocuments.Count > 0)
            AddSupportingDocumentsIndex(document, report, pageNumbers, pageOffset, regularFont, boldFont);
    }

    private static void AddGroupDetailsTable(
        Document document,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        var table = CreateTable([0.45f, 0.9f, 1.35f, 1.8f, 2.15f, 1.0f, 1.7f]);
        AddSimpleHeader(table,
            ["№", "Группа", "Шифр направления", "Образовательная программа", "Дисциплина", "Кафедра", "ФИО ППС"],
            boldFont);

        var groupNumber = 0;
        var programGroups = sections
            .GroupBy(section => new
            {
                section.StudyProgramCode,
                section.StudyProgramName,
                section.GroupName
            })
            .OrderBy(group => group.Key.StudyProgramCode, StringComparer.CurrentCulture)
            .ThenBy(group => group.Key.StudyProgramName, StringComparer.CurrentCulture)
            .ThenBy(group => group.Key.GroupName, StringComparer.CurrentCulture);

        foreach (var programGroup in programGroups)
        {
            groupNumber++;
            var rows = programGroup
                .OrderBy(section => section.DisciplineName, StringComparer.CurrentCulture)
                .ToList();
            if (rows.Count == 1)
            {
                var section = rows[0];
                AddDataRow(table,
                    [
                        groupNumber.ToString(CultureInfo.InvariantCulture),
                        section.GroupName,
                        section.StudyProgramCode,
                        section.StudyProgramName,
                        section.DisciplineName,
                        AbbreviateDepartment(section.DepartmentName),
                        section.TeacherName
                    ],
                    regularFont,
                    7);
                continue;
            }

            AddRowSpanCell(table, groupNumber.ToString(CultureInfo.InvariantCulture), rows.Count, regularFont,
                TextAlignment.CENTER);
            AddRowSpanCell(table, programGroup.Key.GroupName, rows.Count, regularFont, TextAlignment.CENTER);
            AddRowSpanCell(table, programGroup.Key.StudyProgramCode, rows.Count, regularFont, TextAlignment.LEFT);
            AddRowSpanCell(table, programGroup.Key.StudyProgramName, rows.Count, regularFont, TextAlignment.LEFT);
            foreach (var section in rows)
                AddDataRow(table,
                    [
                        section.DisciplineName,
                        AbbreviateDepartment(section.DepartmentName),
                        section.TeacherName
                    ],
                    regularFont,
                    7);
        }

        document.Add(table);
    }

    private static void AddRowSpanCell(
        Table table,
        string value,
        int rowSpan,
        PdfFont font,
        TextAlignment alignment)
    {
        table.AddCell(new Cell(rowSpan, 1)
            .Add(new Paragraph(value)
                .SetFont(font)
                .SetFontSize(7)
                .SetTextAlignment(alignment))
            .SetVerticalAlignment(VerticalAlignment.MIDDLE)
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
            .SetPadding(3));
    }

    private static string AbbreviateDepartment(string departmentName) =>
        DepartmentAbbreviationLookup.TryGetValue(NormalizeOrganizationName(departmentName), out var abbreviation)
            ? abbreviation
            : departmentName;

    private static string NormalizeOrganizationName(string name)
    {
        var normalized = name.Trim();
        if (normalized.StartsWith("Кафедра ", StringComparison.OrdinalIgnoreCase))
            normalized = normalized["Кафедра ".Length..];
        normalized = normalized
            .Replace("\"", string.Empty)
            .Replace("«", string.Empty)
            .Replace("»", string.Empty)
            .Replace("ё", "е", StringComparison.OrdinalIgnoreCase);
        return string.Join(" ", normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();
    }

    private static void AddSupportingDocumentsIndex(
        Document document,
        AnalyticalReportPdfDto report,
        IDictionary<string, int> pageNumbers,
        int pageOffset,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        AddTrackedHeading(document,
            "Приложение. Документы системы",
            SupportingDocumentsKey,
            pageNumbers,
            pageOffset,
            boldFont,
            14);
        AddBody(document,
            "Далее объединены графики ПОЗ, сформированные системой по данным расписания для каждого факультета, а также сохранённые PDF-графики и приказы выбранного семестра. Отчёты преподавателей и индивидуальные формы отчётов ПОЗ не включены.",
            regularFont);

        var table = CreateTable([0.6f, 8.8f]);
        AddSimpleHeader(table, ["№", "Документ"], boldFont);
        for (var index = 0; index < report.AppendixDocuments.Count; index++)
            AddDataRow(table, [(index + 1).ToString(), report.AppendixDocuments[index].Title], regularFont, 8);
        document.Add(table);
    }

    private static byte[] MergeAppendixDocuments(
        byte[] reportPdf,
        IReadOnlyList<AnalyticalReportAppendixDocumentDto> appendixDocuments)
    {
        if (appendixDocuments.Count == 0)
            return reportPdf;

        using var output = new MemoryStream();
        using (var destination = new PdfDocument(new PdfWriter(output)))
        {
            var merger = new PdfMerger(destination);
            using (var sourceStream = new MemoryStream(reportPdf, writable: false))
            using (var source = new PdfDocument(new PdfReader(sourceStream)))
                merger.Merge(source, 1, source.GetNumberOfPages());

            foreach (var appendix in appendixDocuments)
            {
                using var sourceStream = new MemoryStream(appendix.Content, writable: false);
                using var source = new PdfDocument(new PdfReader(sourceStream));
                merger.Merge(source, 1, source.GetNumberOfPages());
            }
        }

        return output.ToArray();
    }

    private static void AddAssessmentTables(
        Document document,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        PdfFont regularFont,
        PdfFont boldFont,
        ref int tableNumber)
    {
        var categories = sections
            .GroupBy(section => AssessmentCategory(section.AssessmentType))
            .OrderBy(group => AssessmentCategoryOrder(group.Key));
        foreach (var category in categories)
        {
            var sectionsForType = category
                .OrderBy(section => section.StudyProgramCode)
                .ThenBy(section => section.StudyProgramName)
                .ThenBy(section => section.GroupName)
                .ThenBy(section => section.DisciplineName)
                .ToList();
            var isCredit = category.Key == "Зачёт";
            AddSubheading(document,
                $"Таблица {tableNumber++} — результаты по дисциплинам с формой контроля «{category.Key.ToLowerInvariant()}»",
                boldFont);
            AddBody(document,
                isCredit
                    ? "Для зачётных дисциплин промежуточные результаты показаны как распределение зачтённых и незачтённых оценок."
                    : "Средние значения рассчитаны только по числовым результатам, сохранённым в источниках.",
                regularFont,
                8,
                MutedTextColor);

            var table = CreateComparisonTable(isCredit, boldFont);
            var programGroups = sectionsForType
                .GroupBy(section => (section.StudyProgramCode, section.StudyProgramName))
                .OrderBy(group => group.Key.StudyProgramCode)
                .ThenBy(group => group.Key.StudyProgramName);
            var programNumber = 0;
            foreach (var programGroup in programGroups)
            {
                programNumber++;
                AddProgramHeader(table,
                    $"{programNumber}. ОП «{programGroup.Key.StudyProgramName}»",
                    boldFont);
                var disciplineNumber = 0;
                foreach (var section in programGroup)
                {
                    disciplineNumber++;
                    AddComparisonRow(
                        table,
                        $"{programNumber}.{disciplineNumber}.",
                        section,
                        isCredit,
                        regularFont);
                }
            }
            document.Add(table);
        }
    }

    private static void AddApprovalSheet(
        Document document,
        AnalyticalReportPdfDto report,
        IDictionary<string, int> pageNumbers,
        int pageOffset,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        document.GetPdfDocument().SetDefaultPageSize(PageSize.A4);
        document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));
        AddTrackedHeading(document, "Лист согласования", ApprovalKey, pageNumbers, pageOffset, boldFont, 16);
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

    private static Table CreateComparisonTable(bool isCredit, PdfFont boldFont)
    {
        var table = CreateTable([0.5f, 0.95f, 2.45f, 1.2f, 1.2f, 0.9f, 1.05f, 0.95f, 0.95f]);
        AddHeaderCell(table, "№", boldFont, rowSpan: 2);
        AddHeaderCell(table, "Группа", boldFont, rowSpan: 2);
        AddHeaderCell(table, "Дисциплина", boldFont, rowSpan: 2);
        AddHeaderCell(table, isCredit ? "Результаты аттестации" : "Средний балл", boldFont, colSpan: 2);
        AddHeaderCell(table, "Количество обучающихся", boldFont, colSpan: 4);
        AddHeaderCell(table, "Промежуточная аттестация", boldFont);
        AddHeaderCell(table, "Тестирование", boldFont);
        AddHeaderCell(table, "Всего в группе (чел.)", boldFont);
        AddHeaderCell(table, "Прошли тестирование (чел.)", boldFont);
        AddHeaderCell(table, "Не допущены к тестированию (чел.)", boldFont);
        AddHeaderCell(table, "Не явились на тестирование (чел.)", boldFont);
        return table;
    }

    private static void AddComparisonRow(
        Table table,
        string number,
        AnalyticalReportSectionDto section,
        bool isCredit,
        PdfFont font)
    {
        var students = section.Students;
        var availableRecords = students.Count(student =>
            HasInterimResult(student) || HasTestingResult(student.TestingResult));
        var interimValues = students.Select(student => student.InterimAssessment).ToList();
        var testingValues = students.Select(student => student.TestingResult).ToList();
        var results = new[]
        {
            number,
            section.GroupName,
            section.DisciplineName,
            FormatAssessmentMetric(interimValues, isCredit),
            FormatAssessmentMetric(testingValues, isCredit),
            availableRecords.ToString(CultureInfo.InvariantCulture),
            students.Count(student => HasTestingResult(student.TestingResult)).ToString(),
            "—",
            "—"
        };
        AddDataRow(table, results, font, 8);
    }

    private static void AddProgramHeader(Table table, string name, PdfFont boldFont) =>
        table.AddCell(new Cell(1, 9)
            .Add(new Paragraph(name)
                .SetFont(boldFont)
                .SetFontSize(8)
                .SetTextAlignment(TextAlignment.LEFT))
            .SetBackgroundColor(GroupColor)
            .SetBorder(new SolidBorder(0.7f))
            .SetPadding(4));

    private static void AddContentsHeader(Table table, PdfFont boldFont)
    {
        foreach (var label in new[] { "№", "Наименование", "Стр." })
        {
            table.AddHeaderCell(new Cell()
                .Add(new Paragraph(label)
                    .SetFont(boldFont)
                    .SetFontSize(10)
                    .SetTextAlignment(TextAlignment.CENTER))
                .SetBackgroundColor(HeaderColor)
                .SetBorder(new SolidBorder(0.7f))
                .SetPadding(5));
        }
    }

    private static void AddContentsRow(
        Table table,
        string number,
        string title,
        int page,
        int pageOffset,
        PdfFont regularFont,
        PdfFont boldFont)
    {
        var bold = title.StartsWith("Приложение", StringComparison.Ordinal) ||
                   title.StartsWith("Выводы", StringComparison.Ordinal);
        var font = bold ? boldFont : regularFont;
        var pageNumber = Math.Max(1, page + pageOffset);
        AddDataRow(table, [number, title, pageNumber.ToString()], font, 9, TextAlignment.LEFT);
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
        TextAlignment alignment = TextAlignment.LEFT,
        float minimumHeight = 0)
    {
        var alternate = table.GetNumberOfRows() % 2 != 0;
        foreach (var value in values)
        {
            var cell = new Cell()
                .Add(new Paragraph(value)
                    .SetFont(font)
                    .SetFontSize(fontSize)
                    .SetTextAlignment(alignment))
                .SetBackgroundColor(alternate ? AlternateRowColor : ColorConstants.WHITE)
                .SetVerticalAlignment(VerticalAlignment.MIDDLE)
                .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
                .SetPadding(3);
            if (minimumHeight > 0)
                cell.SetMinHeight(minimumHeight);
            table.AddCell(cell);
        }
    }

    private static Table CreateTable(float[] widths) =>
        new Table(UnitValue.CreatePercentArray(widths))
            .UseAllAvailableWidth()
            .SetMarginBottom(10)
            .SetKeepTogether(false);

    private static void AddSummaryCell(Table table, string label, string value, PdfFont regularFont, PdfFont boldFont)
    {
        table.AddCell(new Cell()
            .Add(new Paragraph(label).SetFont(regularFont).SetFontSize(8).SetTextAlignment(TextAlignment.CENTER))
            .Add(new Paragraph(value).SetFont(boldFont).SetFontSize(15).SetTextAlignment(TextAlignment.CENTER))
            .SetBorder(new SolidBorder(ColorConstants.BLACK, 0.5f))
            .SetPadding(7));
    }

    private static void AddTrackedHeading(
        Document document,
        string text,
        string key,
        IDictionary<string, int> pageNumbers,
        int pageOffset,
        PdfFont font,
        float fontSize)
    {
        AddHeading(document, text, font, fontSize);
        pageNumbers[key] = Math.Max(1, document.GetPdfDocument().GetNumberOfPages() - pageOffset);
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
            .SetMarginBottom(8));

    private static string AcademicPeriodForIntroduction(string period) =>
        period.Replace(" учебного года", " года обучения", StringComparison.OrdinalIgnoreCase);

    private static string FormatDate(DateOnly? date) =>
        date?.ToString("dd.MM.yyyy", CultureInfo.GetCultureInfo("ru-RU")) ?? "не указана";

    private static string FormatAssessmentMetric(IEnumerable<string?> source, bool isCredit)
    {
        var values = source.Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .ToList();
        if (values.Count == 0)
            return "—";

        if (isCredit)
        {
            var passed = values.Count(IsCreditPassed);
            var failed = values.Count(IsCreditFailed);
            if (passed + failed > 0)
                return $"Зачтено: {passed}; не зачтено: {failed}";
        }

        var numeric = values.Select(TryParseNumber).ToList();
        if (numeric.Any(value => value is null))
            return "—";

        var average = numeric.Average(value => value!.Value);
        return average.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU"));
    }

    private static decimal? TryParseNumber(string value)
    {
        var normalized = value.Trim().Replace(',', '.');
        return decimal.TryParse(
            normalized,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : null;
    }

    private static bool IsCreditPassed(string value)
    {
        var normalized = NormalizeCreditValue(value);
        return normalized.Contains("зачт") || normalized.Contains("зачет") || normalized == "pass";
    }

    private static bool IsCreditFailed(string value)
    {
        var normalized = NormalizeCreditValue(value);
        return normalized.Contains("незачт") || normalized.Contains("незачет") ||
               normalized == "непринято" || normalized == "fail";
    }

    private static string NormalizeCreditValue(string value) =>
        new(value.ToLowerInvariant()
            .Replace('ё', 'е')
            .Where(char.IsLetter)
            .ToArray());

    private static string AssessmentCategory(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant().Replace('ё', 'е');
        if (normalized is "экзамен" or "exam")
            return "Экзамен";
        if (normalized is "зачет" or "credit")
            return "Зачёт";
        return string.IsNullOrWhiteSpace(value) || normalized is "unknown" or "не определен"
            ? "Не определён"
            : "Смешанный тип";
    }

    private static int AssessmentCategoryOrder(string category) =>
        category switch
        {
            "Экзамен" => 0,
            "Зачёт" => 1,
            _ => 2
        };

    private static string FormatResult(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private static bool HasInterimResult(AnalyticalStudentResultDto student) =>
        !string.IsNullOrWhiteSpace(student.InterimAssessment);

    private static bool HasTestingResult(string? value) =>
        !string.IsNullOrWhiteSpace(value);

    private static int CountGroups(IEnumerable<AnalyticalReportSectionDto> sections) =>
        sections.Select(section => (section.FacultyName, section.StudyProgramCode, section.GroupName))
            .Distinct()
            .Count();

    private static int CountDisciplines(IEnumerable<AnalyticalReportSectionDto> sections) =>
        sections.Select(section =>
                (section.FacultyName, section.StudyProgramCode, section.GroupName, section.DisciplineName))
            .Distinct()
            .Count();

    private static int CountDisciplinesByAssessmentType(
        IEnumerable<AnalyticalReportSectionDto> sections,
        string assessmentType) =>
        CountDisciplines(sections.Where(section =>
            string.Equals(
                AssessmentCategory(section.AssessmentType),
                assessmentType,
                StringComparison.Ordinal)));

    private static string BuildFacultyOverview(
        string period,
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        IReadOnlyList<StudentRow> students)
    {
        var studentsWithTestingResults = students.Count(student =>
            student.Rows.Any(HasTestingResult));
        var facultyName = sections[0].FacultyName;
        return
            $"По данным БД и API за {period} по подразделению «{facultyName}»: учебных групп — {CountGroups(sections)}; " +
            $"сочетаний «группа — дисциплина» — {CountDisciplines(sections)} " +
            $"(экзамен — {CountDisciplinesByAssessmentType(sections, "Экзамен")}, " +
            $"зачёт — {CountDisciplinesByAssessmentType(sections, "Зачёт")}). " +
            $"Число обучающихся, по которым есть записи, — {students.Count}; " +
            $"тестовый результат сохранён для {studentsWithTestingResults}. " +
            "Полный списочный состав, недопуск и неявка в переданных данных отдельно не указаны, " +
            "поэтому количества и доли по этим категориям не рассчитываются.";
    }

    private static int CountUniqueStudents(IEnumerable<AnalyticalReportSectionDto> sections) =>
        GetUniqueStudents(sections).Count;

    private static List<StudentRow> GetUniqueStudents(IEnumerable<AnalyticalReportSectionDto> sections) =>
        sections.SelectMany(section => section.Students.Select(student => new
            {
                section.FacultyName,
                section.StudyProgramCode,
                section.GroupName,
                Student = student
            }))
            .GroupBy(item => (
                item.FacultyName,
                item.StudyProgramCode,
                item.GroupName,
                item.Student.StudentNumber))
            .Select(group => new StudentRow(group.Select(item => item.Student).ToList()))
            .ToList();

    private static bool HasTestingResult(AnalyticalStudentResultDto student) =>
        !string.IsNullOrWhiteSpace(student.TestingResult);

    private static IReadOnlyList<AnalyticalReportSectionDto> SortSections(
        IEnumerable<AnalyticalReportSectionDto> sections) =>
        sections.OrderBy(section => section.FacultyName)
            .ThenBy(section => section.GroupName)
            .ThenBy(section => section.DisciplineName)
            .ToList();

    private static List<IGrouping<string, AnalyticalReportSectionDto>> GroupByFaculty(
        IEnumerable<AnalyticalReportSectionDto> sections) =>
        sections.GroupBy(section => section.FacultyName)
            .OrderBy(group => group.Key)
            .ToList();

    private static string FacultyKey(string facultyName) => $"faculty:{facultyName}";

    private static void AddPageNumberHandler(Document document, PdfFont regularFont) =>
        document.GetPdfDocument().AddEventHandler(
            PdfDocumentEvent.END_PAGE,
            new PageNumberEventHandler(regularFont));

    private sealed record StudentRow(IReadOnlyList<AnalyticalStudentResultDto> Rows);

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
