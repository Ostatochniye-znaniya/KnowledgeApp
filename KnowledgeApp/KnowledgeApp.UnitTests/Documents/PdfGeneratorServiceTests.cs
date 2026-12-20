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
    public void GenerateAnalyticalReportPdf_FollowsSampleStructure()
    {
        var report = new AnalyticalReportPdfDto
        {
            Period = "весенний семестр 2025/2026 учебного года",
            FacultyName = "Все факультеты",
            GeneratedAt = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc),
            OrderNumber = "579-ОД",
            OrderDate = new DateOnly(2026, 5, 14),
            OrderName = "О проведении проверки остаточных знаний обучающихся",
            EducationControlDepartmentHead = "Карпова Е.А.",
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
                    GroupName = "221–321",
                    DisciplineName = "Базы данных",
                    AssessmentType = "Экзамен",
                    RosterStudentCount = 2,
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
                    StudyProgramCode = "09.04.01",
                    StudyProgramName = "Информатика",
                    DepartmentName = "Кафедра ИТ",
                    GroupName = "221-322",
                    DisciplineName = "Веб-технологии",
                    AssessmentType = "Экзамен",
                    RosterStudentCount = 1,
                    Students =
                    [
                        new AnalyticalStudentResultDto
                        {
                            StudentNumber = 1,
                            StudentName = "Смирнов Сергей",
                            InterimAssessment = "3",
                            TestingResult = "60"
                        }
                    ]
                },
                new AnalyticalReportSectionDto
                {
                    FacultyName = "Факультет экономики и управления",
                    StudyProgramCode = "38.05.01",
                    StudyProgramName = "Экономическая безопасность",
                    DepartmentName = "Кафедра экономики",
                    GroupName = "231-321",
                    DisciplineName = "Экономическая теория",
                    AssessmentType = "Зачёт",
                    RosterStudentCount = 1,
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
                    Title = "График проверки остаточных знаний обучающихся — Факультет экономики и управления",
                    Content = OnePagePdf("Appended schedule document", PageSize.A4, rotation: 90)
                },
                new AnalyticalReportAppendixDocumentDto
                {
                    Title = "Приказ №579-ОД от 14.05.2026 «О проведении проверки остаточных знаний обучающихся»",
                    Content = OnePagePdf("Appended order document"),
                    IsOrder = true
                }
            ]
        };

        var pdf = _service.GenerateAnalyticalReportPdf(report);
        var text = Normalize(DocumentText.FromPdf(pdf, out var pageCount));

        Assert.DoesNotContain("–", text);
        Assert.DoesNotContain("—", text);
        Assert.Contains("АНАЛИТИЧЕСКИЙ ОТЧЕТ", text);
        Assert.Contains("УТВЕРЖДАЮ", text);
        Assert.Contains("Москва 2026", text);
        Assert.Contains("№ Наименование Стр.", text);
        Assert.Contains("1 Результаты проверки остаточных знаний Института информационных технологий", text);
        Assert.Contains("2 Результаты проверки остаточных знаний Факультета экономики и управления", text);
        Assert.Contains("Приложение 1. Приказ №579-ОД от 14.05.2026", text);
        Assert.Contains("Приложение 2. Список используемых сокращений", text);
        Assert.Contains("Приложение 3. Таблица результаты проверки остаточных знаний ИИТ", text);
        Assert.Contains("Приложение 5. График проверки остаточных знаний обучающихся - Факультет", text);
        Assert.Contains("является инструментом мониторинга оценки уровня знаний обучающихся", text);
        Assert.Contains(
            "за весенний семестр 2025/2026 года обучения проводилась во исполнение Приказа №579-ОД от 14.05.2026 " +
            "«О проведении проверки остаточных знаний обучающихся» (Приложение 1).",
            text);
        Assert.Contains("Период проведения проверки: с 14.05.2026 по 10.07.2026.", text);
        Assert.Contains("1) Институт информационных технологий (далее - ИИТ) - 2 учебные группы.", text);
        Assert.Contains("2) Факультет экономики и управления (далее - ФЭиУ) - 1 учебная группа.", text);
        Assert.Contains("Таблица 1 - Количество обучающихся, принявших участие в проверке остаточных знаний", text);
        Assert.Contains("Всего по Университету: 4 75% 0% 25%", text);
        Assert.Contains("Таблица 2 - Количество групп, дисциплин, форм контроля", text);
        Assert.Contains("Итого: 3 3 2 1", text);
        Assert.Contains("Из них: 2 дисциплины с формой контроля «экзамен» и 1 дисциплина с формой контроля «зачет».",
            text);
        Assert.Contains("Таблица 3 - Количество образовательных программ", text);
        Assert.Contains("Итого: 3 1 1 1", text);
        Assert.Contains("Из них: 1 ОП бакалавриата, 1 ОП специалитета, 1 ОП магистратуры.", text);
        Assert.Contains("Список используемых сокращений приведен в Приложении 2.", text);
        Assert.Contains("Проверку ОЗ прошли 2 обучающихся (66,7%).", text);
        Assert.Contains("Подробные результаты по группам приведены в Приложении 3.", text);
        Assert.DoesNotContain("в срок и в полном объеме", text);
        Assert.Contains("Результаты проверки ОЗ обучающихся ИИТ приведены в таблице 4.", text);
        Assert.Contains("Таблица 4 - Результаты проверки ОЗ обучающихся ИИТ по дисциплинам с формой контроля «экзамен»",
            text);
        Assert.Contains("Таблица 5 - Результаты проверки ОЗ обучающихся ФЭиУ по дисциплинам с формой контроля «зачет»",
            text);
        Assert.Contains("1. ОП «Информатика»", text);
        Assert.Contains("221-321 Базы данных 4,5 5,0 2 1 0 1", text);
        Assert.Contains("231-321 Экономическая теория 100% 100% 1 1 0 0", text);
        Assert.Contains("Средний балл по строкам таблицы: от 3,0 до 5,0. " +
                        "Дисциплины с наибольшим результатом (5,0): «Базы данных». " +
                        "Дисциплины с наименьшим результатом (3,0): «Веб-технологии».", text);
        Assert.Contains("Доля неявок по строкам таблицы - 33,3% (1 случай). " +
                        "Следует уделить внимание посещаемости, особенно на ОП «Информатика», где неявок больше всего.", text);
        Assert.Contains("Выводы Охват проверки в весеннем семестре 2025-2026 учебного года: " +
                        "3 образовательные программы и 3 учебные группы.", text);
        Assert.Contains("Проверку остаточных знаний прошли 3 обучающихся (75%).", text);
        Assert.Contains("Результаты промежуточной аттестации и ПОЗ сопоставлены по 3 позициям из 3 " +
                        "(группа и дисциплина). Критических отклонений не выявлено.", text);
        Assert.Contains("АиУ", text);
        Assert.Contains("ППС-1, ППС-2", text);
        Assert.DoesNotContain("Иванов Иван", text);
        Assert.True(
            text.IndexOf("Appended order document", StringComparison.Ordinal) <
            text.IndexOf("Appended schedule document", StringComparison.Ordinal));
        Assert.True(
            text.IndexOf("Appended schedule document", StringComparison.Ordinal) <
            text.LastIndexOf("Лист согласования", StringComparison.Ordinal));

        using var pdfDocument = new PdfDocument(new PdfReader(new MemoryStream(pdf)));
        var orderPageText = iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(
            pdfDocument.GetPage(FindPage(pdfDocument, "Appended order document")));
        Assert.Contains("Приложение 1", orderPageText);
        var finalPageText = iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(
            pdfDocument.GetPage(pageCount));
        Assert.Contains("Начальник отдела контроля", finalPageText);
        Assert.Contains("Карпова Е.А.", finalPageText);
        Assert.Contains("подпись", finalPageText);
        Assert.Contains(pageCount.ToString(), finalPageText);
    }

    [Fact]
    public void GenerateAnalyticalReportPdf_WithNoStudentRecords_DoesNotCalculatePercentages()
    {
        var report = new AnalyticalReportPdfDto
        {
            Period = "осенний семестр 2025/2026 учебного года",
            FacultyName = "Институт информационных технологий",
            GeneratedAt = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc),
            Sections =
            [
                new AnalyticalReportSectionDto
                {
                    FacultyName = "Институт информационных технологий",
                    StudyProgramCode = "09.03.01",
                    StudyProgramName = "Информатика",
                    DepartmentName = "Кафедра ИТ",
                    GroupName = "221-321",
                    DisciplineName = "Базы данных",
                    AssessmentType = "Экзамен"
                }
            ]
        };

        var text = Normalize(DocumentText.FromPdf(_service.GenerateAnalyticalReportPdf(report)));

        Assert.Contains("Всего по Университету: 0 - - -", text);
        Assert.Contains("В таблице 4 приведены результаты ПОЗ по дисциплинам с формой контроля «экзамен». " +
                        "Для расчёта показателей ПОЗ нет данных. Данных для расчёта посещаемости нет.", text);
        Assert.Contains("Нет данных для расчёта доли участия в проверке.", text);
        Assert.DoesNotContain("NaN", text);
        Assert.DoesNotContain("Infinity", text);
    }

    [Fact]
    public void GenerateAnalyticalReportPdf_DerivesAttendanceAndDeviations()
    {
        var report = new AnalyticalReportPdfDto
        {
            Period = "осенний семестр 2026/2027 учебного года",
            FacultyName = "Демо-институт",
            GeneratedAt = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc),
            Sections =
            [
                new AnalyticalReportSectionDto
                {
                    FacultyName = "Демо-институт",
                    StudyProgramCode = "09.03.01",
                    StudyProgramName = "Информатика",
                    GroupName = "101-01",
                    DisciplineName = "Алгоритмы",
                    AssessmentType = "Экзамен",
                    RosterStudentCount = 5,
                    Students =
                    [
                        new AnalyticalStudentResultDto { StudentNumber = 1, InterimAssessment = "5", TestingResult = "40" },
                        new AnalyticalStudentResultDto { StudentNumber = 2, InterimAssessment = "5", TestingResult = "45" },
                        new AnalyticalStudentResultDto { StudentNumber = 3, InterimAssessment = "2" },
                        new AnalyticalStudentResultDto { StudentNumber = 4, InterimAssessment = "4" }
                    ]
                }
            ]
        };

        var text = Normalize(DocumentText.FromPdf(_service.GenerateAnalyticalReportPdf(report)));

        Assert.Contains("Проверку ОЗ прошли 2 обучающихся (40%). Не допущены к тестированию 1 обучающихся (20%). " +
                        "Не явилось на тестирование 2 обучающихся (40%).", text);
        Assert.Contains("101-01 Алгоритмы 4,0 2,0 5 2 1 2", text);
        Assert.Contains("Средний балл по дисциплине «Алгоритмы»: 2,0. Доля неявок по строкам таблицы - 40% (2 случая).", text);
        Assert.Contains("Результаты промежуточной аттестации и ПОЗ сопоставлены по 1 позиции из 1 " +
                        "(группа и дисциплина). Критические отклонения выявлены по 1 позиции.", text);
        Assert.Contains("Рекомендуется рассмотреть эти результаты на заседаниях соответствующих кафедр.", text);
    }

    [Theory]
    [InlineData(1, "67%", "Критических отклонений не выявлено.")]
    [InlineData(2, "50%", "Критические отклонения выявлены по 1 позиции.")]
    [InlineData(5, "0%", "Критические отклонения выявлены по 1 позиции.")]
    public void GenerateAnalyticalReportPdf_SeparatesCreditTableScoreFromPairedComparison(
        int failedTests, string expectedScore, string expectedFinding)
    {
        var students = Enumerable.Range(1, 5)
            .Select(number => new AnalyticalStudentResultDto
            {
                StudentNumber = number,
                InterimAssessment = "Зачтено",
                TestingResult = number <= failedTests ? "Не зачтено" : "Зачтено"
            })
            .Append(new AnalyticalStudentResultDto { StudentNumber = 6, InterimAssessment = "Зачтено" })
            .ToList();
        var report = new AnalyticalReportPdfDto
        {
            Period = "осенний семестр 2026/2027 учебного года",
            FacultyName = "Демо-институт",
            GeneratedAt = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc),
            Sections =
            [
                new AnalyticalReportSectionDto
                {
                    FacultyName = "Демо-институт",
                    StudyProgramCode = "09.03.01",
                    StudyProgramName = "Информатика",
                    GroupName = "101-01",
                    DisciplineName = "Базы данных",
                    AssessmentType = "Зачёт",
                    RosterStudentCount = students.Count,
                    Students = students
                }
            ]
        };

        var text = Normalize(DocumentText.FromPdf(_service.GenerateAnalyticalReportPdf(report)));

        Assert.Contains($"Доля положительных результатов по дисциплине «Базы данных»: {expectedScore}.", text);
        Assert.Contains("Результаты промежуточной аттестации и ПОЗ сопоставлены по 1 позиции из 1 " +
                        $"(группа и дисциплина). {expectedFinding}", text);
    }

    [Fact]
    public void GenerateAnalyticalReportPdf_DescribesCreditExtremesAndAttendance()
    {
        var sections = new[]
        {
            (Group: "101-01", Program: "Дизайн", Discipline: "Педагогика", Roster: 4, Passed: 4),
            (Group: "101-02", Program: "Дизайн", Discipline: "Английский язык", Roster: 6, Passed: 6),
            (Group: "101-03", Program: "Инженерия", Discipline: "Педагогика", Roster: 11, Passed: 7),
            (Group: "101-04", Program: "Инженерия", Discipline: "Проектирование", Roster: 1, Passed: 0)
        }.Select(item => new AnalyticalReportSectionDto
        {
            FacultyName = "Демо-институт",
            StudyProgramCode = "09.03.01",
            StudyProgramName = item.Program,
            GroupName = item.Group,
            DisciplineName = item.Discipline,
            AssessmentType = "Зачёт",
            RosterStudentCount = item.Roster,
            Students = Enumerable.Range(1, item.Roster)
                .Select(number => new AnalyticalStudentResultDto
                {
                    StudentNumber = number,
                    InterimAssessment = "Зачтено",
                    TestingResult = number <= item.Passed ? "Зачтено" : null
                }).ToList()
        }).ToList();
        var report = new AnalyticalReportPdfDto
        {
            Period = "осенний семестр 2026/2027 учебного года",
            FacultyName = "Демо-институт",
            GeneratedAt = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc),
            Sections = sections
        };

        var text = Normalize(DocumentText.FromPdf(_service.GenerateAnalyticalReportPdf(report)));

        Assert.Contains("101-04 Проектирование 100% - 1 0 0 1", text);
        Assert.Contains("Доля положительных результатов по строкам таблицы: от 64% до 100%. " +
                        "Дисциплины с наибольшим результатом (100%): «Английский язык» и «Педагогика» (гр. 101-01). " +
                        "Дисциплины с наименьшим результатом (64%): «Педагогика» (гр. 101-03).", text);
        Assert.Contains("Доля неявок по строкам таблицы - 22,7% (5 случаев). " +
                        "Следует уделить внимание посещаемости, особенно на ОП «Инженерия», где неявок больше всего.", text);
    }

    [Fact]
    public void GenerateAnalyticalReportPdf_CreatesSeparateTableRangesForManyFaculties()
    {
        var sections = Enumerable.Range(1, 10)
            .SelectMany(facultyIndex => new[] { "Экзамен", "Зачёт" }
                .Select((assessmentType, assessmentIndex) => new AnalyticalReportSectionDto
                {
                    FacultyName = $"Демо-институт {facultyIndex:D2}",
                    StudyProgramCode = $"09.03.{facultyIndex:D2}",
                    StudyProgramName = $"Программа {facultyIndex:D2}",
                    GroupName = $"{facultyIndex:D3}-{assessmentIndex + 1:D2}",
                    DisciplineName = $"Дисциплина {assessmentIndex + 1}",
                    AssessmentType = assessmentType,
                    Students =
                    [
                        new AnalyticalStudentResultDto
                        {
                            StudentNumber = 1,
                            InterimAssessment = assessmentType == "Зачёт" ? "Зачтено" : "4",
                            TestingResult = (60 + facultyIndex).ToString()
                        }
                    ]
                }))
            .ToList();
        var report = new AnalyticalReportPdfDto
        {
            Period = "осенний семестр 2026/2027 учебного года",
            FacultyName = "Все факультеты",
            GeneratedAt = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc),
            Sections = sections
        };

        var text = Normalize(DocumentText.FromPdf(_service.GenerateAnalyticalReportPdf(report)));
        var tableHeadings = System.Text.RegularExpressions.Regex.Matches(text, @"Таблица \d+ -");

        Assert.Equal(23, tableHeadings.Count);
        for (var tableNumber = 1; tableNumber <= 23; tableNumber++)
            Assert.Contains($"Таблица {tableNumber} -", text);
        Assert.Contains("Результаты проверки ОЗ обучающихся ДИ10 приведены в таблицах 22-23.", text.Replace("- ", "-"));
        Assert.Contains("Приложение 1. Список используемых сокращений", text);
        Assert.Contains("Приложение 11. Таблица результаты проверки остаточных знаний ДИ10", text);
    }

    [Fact]
    public void GenerateAnalyticalReportPdf_WithSampleSizedSyntheticData_PaginatesTablesAndAppendices()
    {
        var sections = new List<AnalyticalReportSectionDto>();
        var groupCounts = new[] { 11, 9, 13, 29, 41, 42, 17, 21, 15, 5 };
        var facultyNames = new[]
        {
            "Факультет базовых компетенций", "Факультет информационных технологий", "Факультет машиностроения",
            "Факультет урбанистики и городского хозяйства", "Факультет химической технологии и биотехнологии",
            "Факультет экономики и управления", "Полиграфический институт", "Транспортный факультет",
            "Институт издательского дела и журналистики", "Институт графики и искусства книги имени В.А. Фаворского"
        };
        var levels = new[] { "03", "03", "05", "04" };
        for (var facultyIndex = 1; facultyIndex <= 10; facultyIndex++)
        {
            for (var groupIndex = 1; groupIndex <= groupCounts[facultyIndex - 1]; groupIndex++)
            {
                var programIndex = (groupIndex - 1) / 5 + 1;
                var disciplineCount = facultyIndex <= 3 && groupIndex == groupCounts[facultyIndex - 1] ? 1 : 2;
                for (var disciplineIndex = 1; disciplineIndex <= disciplineCount; disciplineIndex++)
                {
                    var assessmentType = disciplineIndex % 2 == 0 ? "Зачёт" : "Экзамен";
                    sections.Add(new AnalyticalReportSectionDto
                    {
                        FacultyName = facultyNames[facultyIndex - 1],
                        StudyProgramCode = $"{facultyIndex + 8:D2}.{levels[programIndex % levels.Length]}.{programIndex:D2}",
                        StudyProgramName = $"Информационные системы и технологии {programIndex}",
                        DepartmentName = disciplineIndex == 1
                            ? "Кафедра \"Информационные системы и технологии\""
                            : "Кафедра \"Аппаратурное оформление и автоматизация технологических производств имени профессора М.Б. Генералова\"",
                        TeacherName = "Иванова А.А., Петров П.П.",
                        GroupName = $"{200 + facultyIndex}-{groupIndex:D3}",
                        DisciplineName = disciplineIndex == 1
                            ? "Проектирование информационных систем"
                            : "Базы данных и методы анализа",
                        AssessmentType = assessmentType,
                        RosterStudentCount = 25,
                        Students = Enumerable.Range(1, 25)
                            .Select(studentIndex => new AnalyticalStudentResultDto
                            {
                                StudentNumber = facultyIndex * 100000 + groupIndex * 100 + studentIndex,
                                StudentName = $"Тестовый обучающийся {studentIndex}",
                                InterimAssessment = assessmentType == "Зачёт"
                                    ? studentIndex % 9 == 0 ? "Не зачтено" : "Зачтено"
                                    : (studentIndex % 9 == 0 ? 2 : 3 + studentIndex % 3).ToString(),
                                TestingResult = studentIndex % 9 == 0 || studentIndex % 11 == 0
                                    ? null
                                    : ((assessmentType == "Зачёт" ? 40 : 50) + (studentIndex * 7 + groupIndex) % 50).ToString()
                            })
                            .ToList()
                    });
                }
            }
        }

        var order = OrderPdfGeneratorTests.CreateSampleOrder();
        order.Number = "0000-ОД";
        var orderPdf = new OrderPdfGenerator().Generate(order);
        var report = new AnalyticalReportPdfDto
        {
            Period = "осенний семестр 2026/2027 учебного года",
            FacultyName = "Все факультеты",
            GeneratedAt = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc),
            OrderNumber = order.Number,
            OrderDate = order.OrderDate,
            OrderName = order.Name,
            EducationControlDepartmentHead = order.EducationControlDepartmentHead,
            EducationalMethodicalCenterHead = order.EducationalMethodicalCenterHead,
            TestingStartDate = order.TestingStartDate,
            TestingEndDate = order.TestingEndDate,
            Sections = sections,
            AppendixDocuments =
            [
                new AnalyticalReportAppendixDocumentDto
                {
                    Title = $"Приказ №{order.Number} от {order.OrderDate:dd.MM.yyyy} «{order.Name}»",
                    Content = orderPdf,
                    IsOrder = true
                },
                new AnalyticalReportAppendixDocumentDto
                {
                    Title = "График проверки остаточных знаний обучающихся. Факультет информационных технологий",
                    Content = _service.GenerateTestingSchedulePdf(
                        SyntheticSchedule(sections, facultyNames[1], order.TestingStartDate),
                        facultyNames[1], 2, "2026, осенний семестр", order.SemesterId)
                }
            ]
        };

        var pdf = _service.GenerateAnalyticalReportPdf(report);
        if (Environment.GetEnvironmentVariable("ANALYTICAL_REPORT_PREVIEW_PATH") is { Length: > 0 } previewPath)
            File.WriteAllBytes(previewPath, pdf);
        var text = Normalize(DocumentText.FromPdf(pdf, out var pageCount));

        Assert.Equal(403, sections.Count);
        Assert.Equal(203, sections.Select(section => section.GroupName).Distinct().Count());
        var tableHeadings = System.Text.RegularExpressions.Regex.Matches(text, @"Таблица \d+ -");
        Assert.Equal(23, tableHeadings.Count);
        Assert.Equal(20, System.Text.RegularExpressions.Regex.Matches(text, @"В таблице \d+ приведены результаты ПОЗ").Count);
        for (var index = 3; index < tableHeadings.Count; index++)
        {
            var start = tableHeadings[index].Index;
            var end = index + 1 < tableHeadings.Count
                ? tableHeadings[index + 1].Index
                : text.IndexOf("Выводы Охват проверки", start, StringComparison.Ordinal);
            var block = text[start..end];
            var totals = block.IndexOf("Всего (чел.):", StringComparison.Ordinal);
            Assert.True(totals >= 0, $"Table {index + 1} must include totals.");
            Assert.Contains($"В таблице {index + 1} приведены результаты ПОЗ", block[totals..]);
        }
        Assert.Contains("Продолжение Таблицы", text);
        Assert.Contains("В отчёт вошли данные по 203 учебным группам и 403 дисциплинам", text);
        Assert.Contains("Факультета урбанистики и городского хозяйства", text);
        Assert.Contains("(далее - ФУиГХ)", text);
        Assert.Contains("АОиАТП", text);
        Assert.Contains("Приложение 1. Приказ №0000-ОД от 05.11.2026", text);
        Assert.Contains("ПРИКАЗЫВАЮ:", text);
        Assert.Contains("Приложение № 1 к приказу Московского Политеха", text);
        Assert.Contains("Приложение № 2 к приказу Московского Политеха", text);
        Assert.DoesNotContain("ДЕМОНСТРАЦИОННЫЙ ПРИКАЗ", text);
        Assert.DoesNotContain("ЧЕРНОВИК", text);
        Assert.DoesNotContain("Перечень учебных групп", text);
        Assert.Contains("График проверки остаточных знаний 2026, осенний семестр", text);
        Assert.Contains($"Лист согласования {pageCount}", text);

        using var pdfDocument = new PdfDocument(new PdfReader(new MemoryStream(pdf)));
        using var orderDocument = new PdfDocument(new PdfReader(new MemoryStream(orderPdf)));
        var orderStart = FindPage(pdfDocument, "ПРИКАЗЫВАЮ:");
        var orderEnd = orderStart + orderDocument.GetNumberOfPages();
        var appendixTablePages = 0;
        foreach (var pageNumber in Enumerable.Range(1, pageCount))
        {
            var page = pdfDocument.GetPage(pageNumber);
            var size = page.GetPageSizeWithRotation();
            var isLandscape = size.GetWidth() > size.GetHeight();
            Assert.Equal(PageSize.A4.GetWidth(), Math.Min(size.GetWidth(), size.GetHeight()), 1);
            Assert.Equal(PageSize.A4.GetHeight(), Math.Max(size.GetWidth(), size.GetHeight()), 1);
            if (pageNumber >= orderStart && pageNumber < orderEnd)
                continue;

            var pageText = iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(page);
            Assert.DoesNotContain("–", pageText);
            Assert.DoesNotContain("—", pageText);
            if (pageText.Contains("Шифр", StringComparison.Ordinal))
            {
                Assert.True(isLandscape, $"Faculty appendix page {pageNumber} must be landscape.");
                Assert.Contains("направления", pageText);
                Assert.Contains("Образовательная", pageText);
                Assert.Contains("Кафедра", pageText);
                Assert.Contains("ФИО ППС", pageText);
                Assert.DoesNotContain("ФИО ППС 1 2 3 4 5 6 7", Normalize(pageText));
                appendixTablePages++;
            }
            if (pageText.Contains("Иванова", StringComparison.Ordinal))
                Assert.Contains("Шифр", pageText);
        }
        Assert.True(appendixTablePages > groupCounts.Length, "Faculty tables must continue with repeated headers.");
        var finalPageText = iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(
            pdfDocument.GetPage(pdfDocument.GetNumberOfPages()));
        Assert.Contains("Лист согласования", finalPageText);
        Assert.Contains("Начальник отдела контроля", finalPageText);
        Assert.Contains("Начальник Центра", finalPageText);
        Assert.Contains(pageCount.ToString(), finalPageText);
    }

    private static string Normalize(string text) =>
        string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static int FindPage(PdfDocument document, string marker)
    {
        for (var pageNumber = 1; pageNumber <= document.GetNumberOfPages(); pageNumber++)
        {
            if (iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(document.GetPage(pageNumber))
                .Contains(marker, StringComparison.Ordinal))
                return pageNumber;
        }

        throw new InvalidOperationException($"Page with '{marker}' was not found.");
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
        Assert.Contains("По данным сводки: списочный состав - 100; прошли проверку - 79 (78,9%)", text);
        Assert.Contains("По сводным данным: учебных групп - 1; сочетаний", text);
        Assert.Contains("экзамен - 1; зачёт - 0.", text);
        Assert.Contains("Количество образовательных программ - 1", text);
        Assert.Contains("учебных групп - 1", text);
        Assert.Contains("сочетаний «группа - дисциплина» - 1", text);
        Assert.Contains("Промежуточная аттестация, средний балл: 4,5", text);
        Assert.Contains("тестирование, средний балл: 4,7", text);
        Assert.Contains("Число прошедших проверку ОЗ - 79 (78,9%)", text);
        Assert.Contains("число не допущенных к тестированию - 12 (11,7%)", text);
        Assert.Contains("число не явившихся - 9 (9,4%)", text);
        Assert.Contains("Результаты представлены в таблицах 4", text);
        Assert.DoesNotContain("Оригинальное описание раздела факультета", text);
        Assert.DoesNotContain("Оригинальный анализ результатов таблицы 4", text);
        Assert.Contains("Списочный состав - 100; учебных групп - 1", text);
        Assert.DoesNotContain("—", text);
        Assert.DoesNotContain("–", text);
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

    [Fact]
    public void GenerateAnalyticalReportPdf_KeepsLandscapeAppendixOnLandscapePage()
    {
        var report = new AnalyticalReportPdfDto
        {
            Period = "осенний семестр 2026/2027 учебного года",
            FacultyName = "Все факультеты",
            GeneratedAt = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc),
            AppendixDocuments =
            [
                new AnalyticalReportAppendixDocumentDto
                {
                    Title = "График проверки остаточных знаний обучающихся",
                    Content = OnePagePdf("Landscape appendix marker", PageSize.A4.Rotate())
                }
            ]
        };

        var pdf = _service.GenerateAnalyticalReportPdf(report);

        using var pdfDocument = new PdfDocument(new PdfReader(new MemoryStream(pdf)));
        float? markerY = null;
        PdfPage? markerPage = null;
        for (var pageNumber = 1; pageNumber <= pdfDocument.GetNumberOfPages() && markerY is null; pageNumber++)
        {
            var listener = new TextPositionListener("Landscape appendix marker");
            markerPage = pdfDocument.GetPage(pageNumber);
            new iText.Kernel.Pdf.Canvas.Parser.PdfCanvasProcessor(listener).ProcessPageContent(markerPage);
            markerY = listener.Y;
        }

        Assert.NotNull(markerY);
        var media = markerPage!.GetMediaBox();
        Assert.Equal(PageSize.A4.GetHeight(), media.GetWidth(), 1f);
        Assert.Equal(PageSize.A4.GetWidth(), media.GetHeight(), 1f);
        Assert.True(markerY > media.GetHeight() * 0.75f,
            $"Landscape appendix must start near the top of the page, but starts at y={markerY}.");
    }

    private sealed class TextPositionListener(string marker) : iText.Kernel.Pdf.Canvas.Parser.Listener.IEventListener
    {
        public float? Y { get; private set; }

        public void EventOccurred(iText.Kernel.Pdf.Canvas.Parser.Data.IEventData data,
            iText.Kernel.Pdf.Canvas.Parser.EventType type)
        {
            if (data is iText.Kernel.Pdf.Canvas.Parser.Data.TextRenderInfo info && info.GetText().Contains(marker))
                Y ??= info.GetBaseline().GetStartPoint().Get(1);
        }

        public ICollection<iText.Kernel.Pdf.Canvas.Parser.EventType> GetSupportedEvents() =>
            new[] { iText.Kernel.Pdf.Canvas.Parser.EventType.RENDER_TEXT };
    }

    private static List<TestingScheduleDto> SyntheticSchedule(
        IEnumerable<AnalyticalReportSectionDto> sections, string facultyName, DateOnly firstTestingDate) =>
        sections.Where(section => section.FacultyName == facultyName)
            .Select((section, index) => new TestingScheduleDto
            {
                Id = index + 1,
                Number = index + 1,
                FacultyId = 2,
                SemesterId = 4,
                GroupName = section.GroupName,
                ProgramName = section.StudyProgramName,
                DisciplineName = section.DisciplineName,
                FacultyName = facultyName,
                FacultyDeanName = "Иванов И.И.",
                DepartmentName = section.DepartmentName ?? string.Empty,
                TeacherName = index % 3 == 0 ? "Сидорова Е.В., Кузнецов Д.А." : "Кузнецов Д.А.",
                Date = firstTestingDate.AddDays(index / 3).ToDateTime(TimeOnly.MinValue),
                Time = new TimeSpan(9 + index % 3 * 2, 0, 0),
                Room = index % 4 == 0 ? null : $"Пр{1200 + index}",
                LmsUrl = index % 4 == 0 ? "https://online.mospolytech.ru/course/view.php?id=1001" : null,
                IsInPerson = index % 4 != 0
            })
            .ToList();

    private static byte[] OnePagePdf(string text, PageSize? pageSize = null, int rotation = 0)
    {
        using var stream = new MemoryStream();
        var pdf = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(stream));
        var document = new iText.Layout.Document(pdf, pageSize ?? PageSize.A4);
        document.Add(new iText.Layout.Element.Paragraph(text));
        if (rotation != 0)
            pdf.GetPage(1).SetRotation(rotation);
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
        var text = DocumentText.FromPdf(_generator.Generate(CreateSampleOrder()), out var pages);

        Assert.True(pages >= 3, "Приказ и два приложения");
        Assert.Contains("ПРИКАЗ", text);
        Assert.Contains("05.11.2026", text);
        Assert.Contains("1234-ОД", text);
        Assert.Contains(OrderPdfGenerator.OrderName, text);
    }

    [Fact]
    public void Generate_DeclinesResponsiblePersons()
    {
        var text = DocumentText.FromPdf(_generator.Generate(CreateSampleOrder()));

        // Начальнику управления — дательный падеж, руководителя центра — винительный
        Assert.Contains("А.С. Кузнецову", text);
        Assert.Contains("Е.В. Смирнову", text);
    }

    [Fact]
    public void Generate_ContainsAppendices()
    {
        var text = DocumentText.FromPdf(_generator.Generate(CreateSampleOrder()));

        Assert.Contains("Приложение № 1 к приказу Московского Политеха", text);
        Assert.Contains("Приложение № 2 к приказу Московского Политеха", text);
    }

    internal static OrderModel CreateSampleOrder() => new()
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
        PaperReportDeadline = new DateOnly(2026, 12, 18),
        ElectronicReportDeadline = new DateOnly(2026, 12, 18),
        TestingStartDate = new DateOnly(2026, 11, 23),
        TestingEndDate = new DateOnly(2026, 12, 12),
        SurveyStartDate = new DateOnly(2026, 11, 23),
        SurveyEndDate = new DateOnly(2026, 12, 12),
        PreparationStartDate = new DateOnly(2026, 11, 9),
        PreparationEndDate = new DateOnly(2026, 11, 20),
        ResultsProcessingStartDate = new DateOnly(2026, 12, 14),
        TestingStageStartDate = new DateOnly(2026, 11, 23),
        TestingStageEndDate = new DateOnly(2026, 12, 12),
        OnlineSeminarDate = new DateOnly(2026, 11, 17)
    };
}
