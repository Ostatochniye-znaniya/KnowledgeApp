using KnowledgeApp.Application.DTOs;
using KnowledgeApp.Application.Services;
using KnowledgeApp.Domain.Entities;
using iText.IO.Font;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using Microsoft.Extensions.Logging.Abstractions;

namespace KnowledgeApp.UnitTests.Documents;

public class PdfGeneratorServiceTests
{
    private readonly PdfGeneratorService _service = new(NullLogger<PdfGeneratorService>.Instance);

    [Fact]
    public void GenerateTestingSchedulePdf_ContainsTitleAndRows()
    {
        var pdf = _service.GenerateTestingSchedulePdf(Schedule(), "Факультет информационных технологий", 1,
            "2026, осенний семестр", 4);

        var text = DocumentText.FromPdf(pdf);
        Assert.Contains("Факультет информационных технологий", text);
        Assert.Contains("График проверки остаточных знаний 2026, осенний семестр", text);
        Assert.Contains("221-321", text);
        Assert.Contains("221-322", text);
        Assert.Contains("Базы данных", text);
        Assert.Contains("Петров П.П.", text);
    }

    [Fact]
    public void GenerateTestingSchedulePdf_WithoutFilters_UsesGeneralTitle()
    {
        var text = DocumentText.FromPdf(_service.GenerateTestingSchedulePdf(Schedule()));

        Assert.Contains("Все факультеты", text);
        Assert.Contains("График проверки остаточных знаний", text);
        Assert.DoesNotContain("семестр", text);
    }

    [Fact]
    public void GenerateTestingSchedulePdf_AddsDeanSignaturePerFaculty()
    {
        var text = DocumentText.FromPdf(_service.GenerateTestingSchedulePdf(Schedule()));

        Assert.Contains("Декан факультета информационных технологий", text);
        Assert.Contains("Иванов И.И.", text);
    }

    [Fact]
    public void GenerateTestingSchedulePdf_EmptySchedule_ShowsPlaceholder()
    {
        var text = DocumentText.FromPdf(_service.GenerateTestingSchedulePdf(new List<TestingScheduleDto>()));

        Assert.Contains("Нет данных для отображения", text);
    }

    [Fact]
    public void GenerateGroupReportPdf_ContainsReportDetailsAndStudents()
    {
        var report = DocxGeneratorServiceTests.Report(5);

        var text = DocumentText.FromPdf(_service.GenerateGroupReportPdf(report));

        Assert.Contains("221-321", text);
        Assert.Contains("Базы данных", text);
        Assert.Contains("Веб-технологии", text);
        foreach (var name in report.StudentNames)
            Assert.Contains(name, text);
    }

    [Fact]
    public void GenerateAnalyticalReportPdf_ContainsAssessmentAndTestingResults()
    {
        var report = new AnalyticalReportPdfDto
        {
            Period = "весенний семестр 2025/2026 учебного года",
            FacultyName = "Институт информационных технологий",
            GeneratedAt = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc),
            OrderNumber = "579-ОД",
            OrderDate = new DateOnly(2026, 5, 14),
            TestingStartDate = new DateOnly(2026, 5, 14),
            TestingEndDate = new DateOnly(2026, 7, 10),
            Sections =
            [
                new AnalyticalReportSectionDto
                {
                    FacultyName = "Институт информационных технологий",
                    StudyProgramCode = "09.03.01",
                    StudyProgramName = "Информатика",
                    DepartmentName = "Кафедра \"Автоматика и управление\"",
                    TeacherName = "ППС-1, ППС-2",
                    GroupName = "221-321",
                    DisciplineName = "Базы данных",
                    AssessmentType = "Экзамен",
                    Students =
                    [
                        new AnalyticalStudentResultDto
                        {
                            StudentNumber = 1,
                            StudentName = "Иванов Иван",
                            InterimAssessment = "5",
                            TestingResult = "92"
                        },
                        new AnalyticalStudentResultDto
                        {
                            StudentNumber = 2,
                            StudentName = "Петров Пётр",
                            InterimAssessment = "4"
                        }
                    ]
                },
                new AnalyticalReportSectionDto
                {
                    FacultyName = "Институт информационных технологий",
                    StudyProgramCode = "09.03.01",
                    StudyProgramName = "Информатика",
                    DepartmentName = "Кафедра ИТ",
                    GroupName = "221-322",
                    DisciplineName = "Веб-технологии",
                    AssessmentType = "Экзамен",
                    Students =
                    [
                        new AnalyticalStudentResultDto
                        {
                            StudentNumber = 1,
                            StudentName = "Смирнов Сергей",
                            InterimAssessment = "3",
                            TestingResult = "80"
                        }
                    ]
                },
                new AnalyticalReportSectionDto
                {
                    FacultyName = "Факультет экономики",
                    StudyProgramCode = "38.03.01",
                    StudyProgramName = "Экономика",
                    DepartmentName = "Кафедра экономики",
                    GroupName = "231-321",
                    DisciplineName = "Экономическая теория",
                    AssessmentType = "Зачёт",
                    Students =
                    [
                        new AnalyticalStudentResultDto
                        {
                            StudentNumber = 1,
                            StudentName = "Сидорова Анна",
                            InterimAssessment = "Зачтено",
                            TestingResult = "80"
                        }
                    ]
                }
            ],
            AppendixDocuments =
            [
                new AnalyticalReportAppendixDocumentDto
                {
                    Title = "Приказ текущего семестра",
                    Content = OnePagePdf("Appended system document")
                }
            ]
        };

        var pdf = _service.GenerateAnalyticalReportPdf(report);
        var text = DocumentText.FromPdf(pdf, out var pageCount);

        Assert.Contains("АНАЛИТИЧЕСКИЙ ОТЧЁТ", text);
        Assert.Contains("Содержание", text);
        Assert.Contains("Введение 3", text);
        Assert.Contains("Введение. Сводные результаты проверки", text);
        Assert.Contains("является инструментом мониторинга оценки уровня знаний обучающихся", text);
        Assert.Contains("весенний семестр 2025/2026 года обучения", text);
        Assert.Contains("Приказа №579-ОД от 14.05.2026", text);
        Assert.Contains("Период проведения проверки: с 14.05.2026 по 10.07.2026.", text);
        Assert.Contains("Результаты проверки остаточных знаний Институт информационных технологий", text);
        Assert.Contains("учебных групп — 2", text);
        Assert.Contains("экзамен — 2, зачёт — 0", text);
        Assert.Contains("Число обучающихся, по которым есть записи, — 3", text);
        Assert.Contains("тестовый результат сохранён для 2", text);
        Assert.Contains("недопуск и неявка в переданных данных отдельно не указаны", text);
        Assert.Contains("Сводка по факультетам и институтам", text);
        Assert.Contains("Выводы", text);
        Assert.DoesNotContain("Приложение. График ПОЗ", text);
        Assert.DoesNotContain("График ПОЗ — Факультет экономики", text);
        Assert.Contains("Приложение 1. Сводные таблицы результатов проверки", text);
        Assert.Contains("Приложение 2. Список сокращений", text);
        Assert.Contains("Приложение 3. Сведения по учебным группам", text);
        Assert.Contains("АОиАТП", text);
        Assert.Contains("Электротехника", text);
        Assert.Contains("АиУ", text);
        Assert.Contains("ППС-1", text);
        Assert.Contains("ППС-2", text);
        Assert.Contains("Приказ текущего семестра", text);
        Assert.Contains("Appended system document", text);
        Assert.Contains("Лист согласования", text);
        Assert.Contains("а не успеваемость всего контингента", text);
        Assert.Contains("весенний семестр 2025/2026", text);
        Assert.Contains("результаты по дисциплинам с формой контроля", text);
        Assert.Contains("Средний балл", text);
        Assert.Contains("Промежуточная", text);
        Assert.Contains("1.1.", text);
        Assert.Contains("1.2.", text);
        Assert.Contains("221-321", text);
        Assert.Contains("221-322", text);
        Assert.Contains("Всего в группе", text);
        Assert.Contains("Прошли", text);
        Assert.Contains("Не допущены", text);
        Assert.Contains("Не явились", text);
        Assert.Contains("92", text);
        Assert.Contains("4,5", text);
        Assert.DoesNotContain("Иванов Иван", text);
        Assert.DoesNotContain("Петров Пётр", text);
        Assert.Contains("Без результата тестирования", text);
        Assert.Contains("Есть результат тестирования", text);
        Assert.Contains("Стр. 1", text);
        Assert.True(pageCount >= 9, $"Expected a full report and appended PDF, got {pageCount} pages.");

        using var pdfDocument = new iText.Kernel.Pdf.PdfDocument(
            new iText.Kernel.Pdf.PdfReader(new MemoryStream(pdf)));
        Assert.True(pdfDocument.GetPage(1).GetPageSize().GetWidth() <
                    pdfDocument.GetPage(1).GetPageSize().GetHeight());
        Assert.Contains(Enumerable.Range(1, pdfDocument.GetNumberOfPages()), page =>
            pdfDocument.GetPage(page).GetPageSize().GetWidth() >
            pdfDocument.GetPage(page).GetPageSize().GetHeight());
    }

    [Fact]
    public void GenerateHistoricalAggregateReportPdf_RendersSummaryResultsAndAppendix()
    {
        var report = new HistoricalReportAggregateDto
        {
            Period = "весенний семестр 2023/2024 учебного года",
            GeneratedAt = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc),
            TotalRosterCount = 100,
            ParticipationPercent = "78,9%",
            NotAdmittedPercent = "11,7%",
            AbsentPercent = "9,4%",
            TotalGroupCount = 1,
            TotalGroupDisciplineCount = 1,
            TotalExamCount = 1,
            TotalCreditCount = 0,
            TotalProgramCount = 1,
            TotalBachelorProgramCount = 1,
            IntroductionParagraphs = ["Оригинальный текст введения для проверки."],
            OriginalOrderAppendixPdf = OnePagePdf("Source order appendix"),
            Abbreviations =
            [
                new HistoricalReportAbbreviationDto
                {
                    Number = 1,
                    SourceText = "Кафедра автоматизации и управления — АиУ"
                }
            ],
            Faculties =
            [
                new HistoricalReportFacultyDto
                {
                    Abbreviation = "ИГРИК",
                    Name = "Институт графики и искусства книги",
                    RosterCount = 100,
                    ParticipationPercent = "78,9%",
                    NotAdmittedPercent = "11,7%",
                    AbsentPercent = "9,4%",
                    GroupCount = 1,
                    GroupDisciplineCount = 1,
                    ExamCount = 1,
                    ProgramCount = 1,
                    BachelorProgramCount = 1,
                    SpecialistProgramCount = 0,
                    MasterProgramCount = 0
                }
            ],
            AssessmentTables =
            [
                new HistoricalReportAssessmentTableDto
                {
                    TableNumber = 4,
                    FacultyAbbreviation = "ИГРИК",
                    AssessmentType = "экзамен",
                    Rows =
                    [
                        new HistoricalReportAssessmentRowDto
                        {
                            Number = "1.1",
                            GroupName = "231-822",
                            DisciplineName = "Графический дизайн",
                            FirstResult = "4,5",
                            SecondResult = "4,7",
                            RosterCount = 30,
                            PassedCount = 24,
                            NotAdmittedCount = 4,
                            AbsentCount = 2
                        }
                    ]
                }
            ],
            Appendices =
            [
                new HistoricalReportAppendixDto
                {
                    Number = 3,
                    FacultyAbbreviation = "ИГРИК",
                    Groups =
                    [
                        new HistoricalReportAppendixGroupDto
                        {
                            GroupName = "231-822",
                            SourceDetails = "54.03.01 Дизайн · История дизайна · Кафедра · Преподаватель"
                        }
                    ]
                }
            ]
        };

        var pdf = _service.GenerateHistoricalAggregateReportPdf(report);
        var text = DocumentText.FromPdf(pdf, out var pageCount);

        Assert.Contains("АНАЛИТИЧЕСКИЙ ОТЧЁТ", text);
        Assert.Contains("Введение", text);
        Assert.Contains("Оригинальный текст введения", text);
        Assert.Contains("Сводные результаты проверки", text);
        Assert.Contains("По данным сводки: списочный состав — 100; прошли проверку — 79 (78,9%)", text);
        Assert.Contains("По сводным данным: учебных групп — 1; сочетаний", text);
        Assert.Contains("экзамен — 1; зачёт — 0.", text);
        Assert.Contains("Количество образовательных программ — 1", text);
        Assert.Contains("учебных групп — 1", text);
        Assert.Contains("сочетаний «группа — дисциплина» — 1", text);
        Assert.Contains("Промежуточная аттестация, средний балл: 4,5", text);
        Assert.Contains("тестирование, средний балл: 4,7", text);
        Assert.Contains("Число прошедших проверку ОЗ — 79 (78,9%)", text);
        Assert.Contains("число не допущенных к тестированию — 12 (11,7%)", text);
        Assert.Contains("число не явившихся — 9 (9,4%)", text);
        Assert.Contains("Результаты представлены в таблицах 4", text);
        Assert.DoesNotContain("Оригинальное описание раздела факультета", text);
        Assert.DoesNotContain("Оригинальный анализ результатов таблицы 4", text);
        Assert.Contains("Списочный состав — 100; учебных групп — 1", text);
        Assert.Contains("Таблица 1", text);
        Assert.Contains("Таблица 2", text);
        Assert.Contains("Таблица 3", text);
        Assert.Contains("Таблица 4", text);
        Assert.Contains("231-822", text);
        Assert.Contains("Графический дизайн", text);
        Assert.Contains("Приложение 3", text);
        Assert.Contains("Приложение 1", text);
        Assert.Contains("Приложение 2", text);
        Assert.Contains("Source order appendix", text);
        Assert.Contains("Кафедра автоматизации и управления", text);
        Assert.Contains("54.03.01 Дизайн", text);
        Assert.Contains("Лист согласования", text);
        Assert.True(pageCount >= 7, $"Expected a full aggregate report, got {pageCount} pages.");

        using var pdfDocument = new iText.Kernel.Pdf.PdfDocument(
            new iText.Kernel.Pdf.PdfReader(new MemoryStream(pdf)));
        var contentsText = iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(pdfDocument.GetPage(2));
        var normalizedContents = string.Join(
            " ",
            contentsText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("Стр.", contentsText);
        Assert.Matches(@"Введение\s+3(?:\s|$)", normalizedContents);
        Assert.All(Enumerable.Range(1, pdfDocument.GetNumberOfPages()), page =>
            Assert.True(
                pdfDocument.GetPage(page).GetPageSize().GetWidth() <
                pdfDocument.GetPage(page).GetPageSize().GetHeight(),
                $"Page {page} must fit portrait A4."));
    }

    [Fact]
    public void RemoveLastAppendixNonTableBlocks_PreservesPageCount()
    {
        var source = new MemoryStream();
        using (var pdf = new PdfDocument(new PdfWriter(source)))
        {
            var fontPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Fonts", "times.ttf");
            var font = PdfFontFactory.CreateFont(fontPath, PdfEncodings.IDENTITY_H,
                PdfFontFactory.EmbeddingStrategy.PREFER_EMBEDDED);
            var canvas = new PdfCanvas(pdf.AddNewPage(PageSize.A4));
            AddText(canvas, font, 100, 650, "Заведующий кафедрой (наименование кафедры) ______ /ФИО");
            AddText(canvas, font, 400, 635, "подпись");
            AddText(canvas, font, 100, 600, "Декан факультета/Директор института (наименование Ф/И) ___ /ФИО");
            AddText(canvas, font, 400, 585, "подпись");
            AddText(canvas, font, 100, 200, "О проведении проверки остаточных знаний");
            AddText(canvas, font, 100, 189, "Исп.: А.В. Машалов");
            AddText(canvas, font, 100, 178, "ИД 2910849");
            AddText(canvas, font, 285, 60, "42");
        }

        var updated = new MemoryStream();
        using (var pdf = new PdfDocument(
                   new PdfReader(new MemoryStream(source.ToArray())),
                   new PdfWriter(updated)))
        {
            HistoricalReportAggregateParser.RemoveLastAppendixNonTableBlocks(pdf);
            Assert.Equal(1, pdf.GetNumberOfPages());
        }

        static void AddText(PdfCanvas canvas, PdfFont font, float x, float y, string value) =>
            canvas.BeginText()
                .SetFontAndSize(font, 9)
                .MoveText(x, y)
                .ShowText(value)
                .EndText();
    }

    private static List<TestingScheduleDto> Schedule() =>
    [
        Row(1, "221-321", "Базы данных", "Петров П.П.", new DateTime(2026, 11, 24), new TimeSpan(9, 0, 0)),
        Row(2, "221-321", "Веб-программирование", "Сидоров С.С.", new DateTime(2026, 11, 25), new TimeSpan(10, 40, 0)),
        Row(3, "221-322", "Базы данных", "Петров П.П.", new DateTime(2026, 11, 24), new TimeSpan(12, 40, 0)),
    ];

    private static byte[] OnePagePdf(string text)
    {
        using var stream = new MemoryStream();
        var pdf = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(stream));
        var document = new iText.Layout.Document(pdf);
        document.Add(new iText.Layout.Element.Paragraph(text));
        document.Close();
        return stream.ToArray();
    }

    private static TestingScheduleDto Row(int id, string group, string discipline, string teacher, DateTime date, TimeSpan time) => new()
    {
        Id = id,
        Number = id,
        FacultyId = 1,
        SemesterId = 4,
        GroupName = group,
        ProgramName = "Веб-технологии",
        DisciplineName = discipline,
        FacultyName = "Факультет информационных технологий",
        FacultyDeanName = "Иванов И.И.",
        DepartmentName = "ИиИТ",
        TeacherName = teacher,
        Date = date,
        Time = time,
        Room = "Пр2301",
        IsInPerson = true
    };
}

public class OrderPdfGeneratorTests
{
    private readonly OrderPdfGenerator _generator = new();

    [Fact]
    public void Generate_ContainsRequisitesAndTitle()
    {
        var text = DocumentText.FromPdf(_generator.Generate(Order()), out var pages);

        Assert.True(pages >= 3, "Приказ и два приложения");
        Assert.Contains("ПРИКАЗ", text);
        Assert.Contains("05.11.2026", text);
        Assert.Contains("1234-ОД", text);
        Assert.Contains(OrderPdfGenerator.OrderName, text);
    }

    [Fact]
    public void Generate_DeclinesResponsiblePersons()
    {
        var text = DocumentText.FromPdf(_generator.Generate(Order()));

        // Начальнику управления — дательный падеж, руководителя центра — винительный
        Assert.Contains("А.С. Кузнецову", text);
        Assert.Contains("Е.В. Смирнову", text);
    }

    [Fact]
    public void Generate_ContainsAppendices()
    {
        var text = DocumentText.FromPdf(_generator.Generate(Order()));

        Assert.Contains("Приложение № 1 к приказу Московского Политеха", text);
        Assert.Contains("Приложение № 2 к приказу Московского Политеха", text);
    }

    private static OrderModel Order() => new()
    {
        Id = 1,
        Number = "1234-ОД",
        Name = OrderPdfGenerator.OrderName,
        OrderDate = new DateOnly(2026, 11, 5),
        SemesterId = 4,
        SemesterYear = 2026,
        SemesterPart = 2,
        EducationControlDepartmentHead = "Кузнецов Андрей Сергеевич",
        EducationalMethodicalCenterHead = "Смирнова Елена Викторовна",
        InspectionSummaryDeadline = new DateOnly(2026, 12, 20),
        SurveySummaryDeadline = new DateOnly(2026, 12, 22),
        PaperReportDeadline = new DateOnly(2026, 12, 25),
        ElectronicReportDeadline = new DateOnly(2026, 12, 18),
        TestingStartDate = new DateOnly(2026, 11, 23),
        TestingEndDate = new DateOnly(2026, 12, 12),
        SurveyStartDate = new DateOnly(2026, 11, 23),
        SurveyEndDate = new DateOnly(2026, 12, 12),
        PreparationStartDate = new DateOnly(2026, 11, 9),
        PreparationEndDate = new DateOnly(2026, 11, 20),
        ResultsProcessingStartDate = new DateOnly(2026, 12, 14)
    };
}
