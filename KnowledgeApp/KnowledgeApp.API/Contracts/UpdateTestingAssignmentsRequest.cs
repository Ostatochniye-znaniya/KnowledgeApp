namespace KnowledgeApp.API.Contracts;

/// <summary>
/// Преподаватели и необязательная рекомендация (дата и пара задаются только вместе).
/// Запрос без рекомендации снимает ранее заданную. Период тестирования не передаётся:
/// его задаёт 2-й этап выданного приказа ЛПР на семестр.
/// </summary>
public sealed record UpdateTestingAssignmentsRequest(
    IReadOnlyList<int> TeacherIds,
    DateOnly? RecommendedDate = null,
    int? RecommendedPair = null);
