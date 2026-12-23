namespace KnowledgeApp.Application.DTOs;

public sealed record TestingTeacherAssignmentDetailsDto(
    int TestingId,
    string GroupName,
    string DisciplineName,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    DateOnly? RecommendedDate,
    int? RecommendedPair,
    DateOnly? ScheduledDate,
    TimeOnly? ScheduledTime,
    int? ScheduledPair,
    IReadOnlyList<TestingTeacherAssignmentDto> Teachers);

public sealed record TestingTeacherAssignmentDto(
    int TeacherId,
    string? TeacherName,
    string Status,
    string? Comment,
    DateTimeOffset? RespondedAt);

public sealed record AvailableTestingTeacherDto(int TeacherId, string? TeacherName);

public sealed record TestingPairSlotDto(int PairNumber, TimeOnly StartsAt, TimeOnly EndsAt);

public sealed record WorkflowNotificationDto(
    int Id,
    int? TestingId,
    string Type,
    string Title,
    string Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

/// <summary>
/// Строка страницы «Выбор преподавателей». Kind: own — дисциплина своего факультета, назначаем сами;
/// outgoing — дисциплина другого факультета, нужна заявка; incoming — заявка от кафедры другого факультета.
/// </summary>
public sealed record DepartmentTestingDto(
    int TestingId,
    int GroupId,
    string GroupName,
    string? GroupDepartmentName,
    string? GroupFacultyName,
    int DisciplineId,
    string DisciplineName,
    string? DisciplineDepartmentName,
    string Kind,
    bool CanManage,
    DateTimeOffset? ExternalRequestSentAt,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    DateOnly? RecommendedDate,
    int? RecommendedPair,
    DateOnly? ScheduledDate,
    TimeOnly? ScheduledTime,
    int? ScheduledPair,
    IReadOnlyList<TestingTeacherAssignmentDto> Teachers);

/// <summary>Занятая пара: дата, номер пары сетки тестирований и чем она занята (занятия, другие проверки).</summary>
public sealed record BusySlotDto(DateOnly Date, int PairNumber, IReadOnlyList<string> Reasons);

/// <summary>
/// Занятость преподавателя в периоде тестирования. ScheduleLoaded = false — расписание из личного кабинета
/// получить не удалось (причина в ScheduleError), в Busy тогда только проверки из нашей системы.
/// </summary>
public sealed record TeacherBusyScheduleDto(
    int TeacherId,
    string? TeacherName,
    bool ScheduleLoaded,
    string? ScheduleError,
    IReadOnlyList<BusySlotDto> Busy);

/// <summary>
/// Данные календаря выбора даты и пары: период 2-го этапа приказа (null — приказа нет), занятость
/// каждого преподавателя и пары, в которые у группы уже стоят другие проверки.
/// </summary>
public sealed record TestingAvailabilityDto(
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    string? OrderNumber,
    IReadOnlyList<TeacherBusyScheduleDto> Teachers,
    IReadOnlyList<BusySlotDto> GroupBusy);
