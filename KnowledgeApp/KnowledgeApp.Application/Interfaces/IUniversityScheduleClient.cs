namespace KnowledgeApp.Application.Interfaces;

/// <summary>Расписание преподавателя из личного кабинета Московского Политеха (lk_api getScheduleTeacher).</summary>
public interface IUniversityScheduleClient
{
    /// <summary>Занятия преподавателя на семестр по ФИО. Пустой список — занятий нет.</summary>
    /// <exception cref="Exceptions.UniversityScheduleException">Расписание получить не удалось.</exception>
    Task<IReadOnlyList<UniversityLesson>> GetTeacherLessonsAsync(string fullName, CancellationToken cancellationToken);
}

/// <summary>
/// Занятие расписания: день недели, время и даты, в которые дисциплина идёт (модульная или семестровая).
/// DateInterval хранится как в ответе («09 Ноя - 03 Янв»): год в нём не указан и определяется по периоду.
/// </summary>
public sealed record UniversityLesson(
    DayOfWeek Day,
    TimeOnly Start,
    TimeOnly End,
    string Name,
    string? Groups,
    string? Rooms,
    string? DateInterval);
