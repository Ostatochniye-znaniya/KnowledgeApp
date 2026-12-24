using KnowledgeApp.Domain.Entities;

namespace KnowledgeApp.Application.Services;

// Один текст для файла Word и печатного приложения к аналитическому отчёту.
internal sealed class OrderText(OrderModel order)
{
    public const string Signer = "Г.Х. Шарипзянова";
    public const string RecommendationsTitle = "Рекомендации по организации и проведению проверки\n" +
        "остаточных знаний обучающихся Университета";

    private readonly string previousSemester = order.SemesterPart == 1 ? "осеннем" : "весеннем";
    private readonly string previousAcademicYear = $"{order.SemesterYear - 1}/{order.SemesterYear}";
    public string? AcademicYear => AcademicPeriod.FormatAcademicYear(order.SemesterYear, order.SemesterPart, null);
    public string RegistrationDate => order.OrderDate?.ToString("dd.MM.yyyy") ?? "________";

    public string AppendixHeader(int number) =>
        $"Приложение № {number}\nк приказу Московского Политеха\nот {RegistrationDate} г. № {order.Number ?? "________"}";

    public IEnumerable<string> Paragraphs()
    {
        var controlHead = PersonName.Dative(order.EducationControlDepartmentHead);
        var methodicalHead = PersonName.Accusative(order.EducationalMethodicalCenterHead);
        yield return "В целях оценки качества подготовки обучающихся в соответствии с Положением " +
            "о внутренней системе оценки качества образовательной деятельности " +
            "и подготовке обучающихся по основным образовательным программам высшего образования – программ " +
            "бакалавриата, программ специалитета, программ магистратуры в Московском политехническом " +
            "университете и его филиалах, утвержденного приказом от 15.10.2022 № 1058-ОД";
        yield return "ПРИКАЗЫВАЮ:";

        yield return "1. Провести проверку остаточных знаний обучающихся в форме тестирования " +
            $"по дисциплинам, освоенным в {previousSemester} семестре {previousAcademicYear} учебного года, " +
            $"в период с {ShortDate(order.TestingStartDate)} по {ShortDate(order.TestingEndDate)}.";
        yield return "2. Утвердить рекомендации по организации и проведению проверки остаточных знаний " +
            "обучающихся Университета (Приложение № 1).";
        yield return "3. Деканам факультетов / директорам институтов организовать и провести проверку " +
            "остаточных знаний в соответствии с рекомендациями и представить отчеты о проверке остаточных знаний " +
            $"{ReportDeadlines(order)} в отдел контроля образовательного процесса (Приложение № 2).";
        yield return $"4. Начальнику отдела контроля образовательного процесса {controlHead} " +
            "организовать методическое сопровождение сотрудников факультетов и институтов, ответственных " +
            $"за организацию и проведение проверки остаточных знаний; провести обучающий онлайн-семинар {ShortDate(order.OnlineSeminarDate)}.";
        yield return "5. Контроль за исполнением настоящего приказа возложить на начальника центра " +
            $"по учебно-методической работе {methodicalHead}.";
    }

    public IEnumerable<string> Recommendations()
    {
        var firstCourse = order.SemesterPart == 1 ? 1 : 2;
        yield return "1. Проверка остаточных знаний проводится в три этапа:";
        yield return "– 1 этап – подготовительный (подготовка тестовых материалов; формирование списков " +
            $"студентов; формирование графиков тестирования) с {LongDate(order.PreparationStartDate)} " +
            $"по {LongDate(order.PreparationEndDate)};";
        yield return $"– 2 этап – этап проведения тестирования с {LongDate(order.TestingStageStartDate)} " +
            $"по {LongDate(order.TestingStageEndDate)};";
        yield return "– 3 этап – этап обработки и анализа результатов, формирования отчета " +
            $"с {LongDate(order.ResultsProcessingStartDate)} по {LongDate(order.InspectionSummaryDeadline)}";
        yield return "2. Проверка остаточных знаний осуществляется в отношении обучающихся учебных групп " +
            $"{firstCourse}–3 курсов очной формы обучения уровня бакалавриата и {firstCourse}–4 курсов очной формы " +
            "обучения уровня специалитета, 1 курса магистратуры.";
        yield return "3. Учебные группы для тестирования отбираются по принципу представительства одной " +
            "группы от одного профиля/специализации.";
        yield return "4. Для каждой группы определяются две дисциплины, изученные " +
            $"в {previousSemester} семестре {previousAcademicYear} учебного года.";
        yield return "5. При отборе дисциплин необходимо учитывать следующие условия:";
        yield return "– тестирование проводится по двум дисциплинам, формирующим универсальные " +
            "(для 1 курса), общепрофессиональные и профессиональные компетенции;";
        yield return "– в перечень дисциплин для тестирования должны быть включены дисциплины, изучение " +
            "которых проходило под руководством штатных преподавателей, у которых заканчивается срок " +
            "трудового договора в августе;";
        yield return "– в перечень дисциплин для тестирования должны быть включены дисциплины (не менее " +
            "одной) выпускающих кафедр, ответственных за группу и профиль/специализацию.";
        yield return "6. Расписание тестирования по группам и аудиториям, согласованное с расписанием " +
            "учебных занятий, готовят и утверждают факультеты/институты.";
        yield return "7. В тестировании должны принять участие не менее 50% студентов.";
        yield return "8. Тестирование, обработка и анализ результатов, а также формирование отчетов " +
            "проводятся ответственными лицами, назначенными деканами факультетов/директорами институтов.";
        yield return "9. Отчет о проверке остаточных знаний представляется в отдел контроля " +
            "образовательного процесса " + (order.RequiresPaperReports ? "в бумажном и электронном виде" : "в электронном виде") + " (на электронную почту: " +
            "e.v.davydova@mospolytech.ru).";
    }

    private static string ReportDeadlines(OrderModel order) =>
        !order.RequiresPaperReports
            ? $"в электронном виде в срок до {ShortDate(order.ElectronicReportDeadline)}"
            : order.ElectronicReportDeadline == order.PaperReportDeadline
            ? $"в срок до {ShortDate(order.PaperReportDeadline)}"
            : $"в электронном виде в срок до {ShortDate(order.ElectronicReportDeadline)}, " +
              $"в бумажном виде в срок до {ShortDate(order.PaperReportDeadline)}";

    private static string ShortDate(DateOnly? date) => date?.ToString("dd.MM.yyyy") ?? "не указано";

    private static string LongDate(DateOnly? date) => ShortDate(date);
}
