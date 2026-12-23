using KnowledgeApp.Application.DTOs;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KnowledgeApp.Application.Services.UniversitySchedule;

/// <summary>
/// Занятость для календаря выбора даты и пары тестирования: пары преподавателей по расписанию
/// личного кабинета (через Admin API) и уже назначенные в системе проверки преподавателей и группы.
/// Зав. кафедрой смотрит любых преподавателей дисциплины, преподаватель — назначенных на его проверку.
/// </summary>
public sealed class TestingAvailabilityService(
    KnowledgeTestDbContext context,
    ICurrentUserProvider currentUser,
    IUniversityScheduleClient scheduleClient,
    ILogger<TestingAvailabilityService> logger)
{
    private const int MaxTeachers = 20;

    public async Task<TestingAvailabilityDto> ForDepartment(
        int testingId,
        IReadOnlyList<int> teacherIds,
        CancellationToken cancellationToken)
    {
        var departmentId = currentUser.DepartmentId
                           ?? throw new DocumentAccessException("Не определена кафедра текущего пользователя.");
        var testing = await context.Testings.AsNoTracking().SingleOrDefaultAsync(t => t.Id == testingId, cancellationToken)
                      ?? throw new DocumentNotFoundException("Тестирование не найдено");
        var info = await TestingManagingDepartment.LoadAsync(context, testingId, cancellationToken);
        if (info?.ManagingDepartmentId != departmentId)
            throw new DocumentAccessException("Нельзя управлять тестированием другой кафедры.");

        var ids = teacherIds.Distinct().ToList();
        if (ids.Count > MaxTeachers || ids.Any(id => id <= 0))
            throw new DocumentValidationException("Некорректный список преподавателей.");
        var eligible = await context.DisciplineTeachers
            .Where(dt => dt.DisciplineId == testing.DisciplineId &&
                         dt.ResponsibleTeacherId.HasValue && ids.Contains(dt.ResponsibleTeacherId.Value))
            .Select(dt => dt.ResponsibleTeacherId!.Value)
            .Distinct()
            .CountAsync(cancellationToken);
        if (eligible != ids.Count)
            throw new DocumentValidationException("Преподаватели должны быть привязаны к дисциплине тестирования.");

        return await Build(testing, ids, cancellationToken);
    }

    public async Task<TestingAvailabilityDto> ForTeacher(int testingId, CancellationToken cancellationToken)
    {
        var teacherId = currentUser.UserId
                        ?? throw new DocumentAccessException("Не определён текущий преподаватель.");
        var testing = await context.Testings.AsNoTracking()
                          .SingleOrDefaultAsync(t => t.Id == testingId &&
                                                     context.TestingTeacherApprovals.Any(a =>
                                                         a.TestingId == t.Id && a.TeacherId == teacherId),
                              cancellationToken)
                      ?? throw new DocumentNotFoundException("Назначенное тестирование не найдено");
        var ids = await context.TestingTeacherApprovals
            .Where(a => a.TestingId == testingId)
            .Select(a => a.TeacherId)
            .ToListAsync(cancellationToken);
        return await Build(testing, ids, cancellationToken);
    }

    private async Task<TestingAvailabilityDto> Build(Testing testing, IReadOnlyList<int> teacherIds, CancellationToken ct)
    {
        var period = await TestingStagePeriod.ForSemester(context, testing.SemesterId, ct);
        if (period is null)
            return new TestingAvailabilityDto(null, null, null, [], []);

        var names = await context.Users.AsNoTracking()
            .Where(u => teacherIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        // Проверки в системе, уже стоящие в периоде: у тех же преподавателей или у той же группы
        var from = period.Start.ToDateTime(TimeOnly.MinValue);
        var to = period.End.ToDateTime(TimeOnly.MinValue);
        var scheduled = await context.Testings.AsNoTracking()
            .Where(t => t.Id != testing.Id && t.ScheduledDate >= from && t.ScheduledDate <= to && t.ScheduledTime.HasValue)
            .Where(t => t.GroupId == testing.GroupId ||
                        context.TestingTeacherApprovals.Any(a => a.TestingId == t.Id && teacherIds.Contains(a.TeacherId)))
            .Select(t => new
            {
                t.Id,
                t.GroupId,
                t.ScheduledDate,
                t.ScheduledTime,
                GroupName = t.Group!.GroupNumber,
                DisciplineName = t.Discipline!.Name,
                TeacherIds = context.TestingTeacherApprovals.Where(a => a.TestingId == t.Id).Select(a => a.TeacherId).ToList()
            })
            .ToListAsync(ct);
        var scheduledSlots = scheduled
            .Select(t => new
            {
                t.GroupId,
                t.TeacherIds,
                Date = DateOnly.FromDateTime(t.ScheduledDate!.Value),
                Pairs = PairsOverlapping(TimeOnly.FromTimeSpan(t.ScheduledTime!.Value)),
                Reason = $"Проверка: {t.GroupName} — {t.DisciplineName}"
            })
            .ToList();

        var teachers = new List<TeacherBusyScheduleDto>();
        foreach (var teacherId in teacherIds)
        {
            var name = names.GetValueOrDefault(teacherId);
            var busy = new List<BusySlotDto>();
            string? error = null;
            try
            {
                if (string.IsNullOrWhiteSpace(name))
                    throw new UniversityScheduleException("У преподавателя не указано ФИО.");
                var lessons = await scheduleClient.GetTeacherLessonsAsync(name, ct);
                busy.AddRange(TeacherBusySlots.FromLessons(lessons, period.Start, period.End));
            }
            catch (UniversityScheduleException exception)
            {
                // Без расписания календарь остаётся рабочим: показываем причину и проверки из системы
                logger.LogWarning(exception, "Не удалось получить расписание преподавателя {TeacherId}", teacherId);
                error = exception.Message;
            }

            busy.AddRange(scheduledSlots
                .Where(s => s.TeacherIds.Contains(teacherId))
                .SelectMany(s => s.Pairs.Select(pair => new BusySlotDto(s.Date, pair, [s.Reason]))));
            teachers.Add(new TeacherBusyScheduleDto(teacherId, name, error is null, error, Merge(busy)));
        }

        var groupBusy = Merge(scheduledSlots
            .Where(s => s.GroupId == testing.GroupId)
            .SelectMany(s => s.Pairs.Select(pair => new BusySlotDto(s.Date, pair, [s.Reason]))));

        return new TestingAvailabilityDto(period.Start, period.End, period.OrderNumber, teachers, groupBusy);
    }

    private static IReadOnlyList<int> PairsOverlapping(TimeOnly start) =>
        TestingPairSchedule.All
            .Where(slot => TestingPairSchedule.Overlaps(start, slot.StartsAt))
            .Select(slot => slot.PairNumber)
            .ToList();

    private static IReadOnlyList<BusySlotDto> Merge(IEnumerable<BusySlotDto> slots) =>
        slots
            .GroupBy(s => (s.Date, s.PairNumber))
            .OrderBy(g => g.Key.Date).ThenBy(g => g.Key.PairNumber)
            .Select(g => new BusySlotDto(g.Key.Date, g.Key.PairNumber, g.SelectMany(s => s.Reasons).Distinct().ToList()))
            .ToList();
}
