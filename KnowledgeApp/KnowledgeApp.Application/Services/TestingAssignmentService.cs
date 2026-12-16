using KnowledgeApp.Application.DTOs;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.Application.Services;

public sealed class TestingAssignmentService
{
    private readonly KnowledgeTestDbContext _context;
    private readonly ICurrentUserProvider _currentUser;

    public TestingAssignmentService(KnowledgeTestDbContext context, ICurrentUserProvider currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<TestingTeacherAssignmentDetailsDto> GetAssignments(
        int testingId,
        CancellationToken cancellationToken)
    {
        var testing = await GetTestingInDepartment(testingId, cancellationToken);
        var period = await TestingStagePeriod.ForSemester(_context, testing.SemesterId, cancellationToken);
        var approvals = await (
            from approval in _context.TestingTeacherApprovals.AsNoTracking()
            join teacher in _context.Users.AsNoTracking() on approval.TeacherId equals teacher.Id
            where approval.TestingId == testingId
            orderby teacher.Name
            select new
            {
                approval.TeacherId,
                teacher.Name,
                approval.Status,
                approval.Comment,
                approval.RespondedAt
            })
            .ToListAsync(cancellationToken);

        return new TestingTeacherAssignmentDetailsDto(
            testing.Id,
            testing.Group?.GroupNumber ?? string.Empty,
            testing.Discipline?.Name ?? string.Empty,
            period?.Start,
            period?.End,
            testing.RecommendedDate.HasValue ? DateOnly.FromDateTime(testing.RecommendedDate.Value) : null,
            testing.RecommendedPair,
            testing.ScheduledDate.HasValue ? DateOnly.FromDateTime(testing.ScheduledDate.Value) : null,
            testing.ScheduledTime.HasValue ? TimeOnly.FromTimeSpan(testing.ScheduledTime.Value) : null,
            testing.ScheduledPair,
            approvals.Select(a => new TestingTeacherAssignmentDto(
                    a.TeacherId,
                    a.Name,
                    a.Status ?? "pending",
                    a.Comment,
                    a.RespondedAt.HasValue
                        ? new DateTimeOffset(DateTime.SpecifyKind(a.RespondedAt.Value, DateTimeKind.Utc))
                        : null))
                .ToList());
    }

    public async Task<IReadOnlyList<AvailableTestingTeacherDto>> GetAvailableTeachers(
        int testingId,
        CancellationToken cancellationToken)
    {
        var testing = await GetTestingInDepartment(testingId, cancellationToken);
        if (!testing.DisciplineId.HasValue)
            throw new DocumentValidationException("Для тестирования не задана дисциплина.");

        return await (
            from relation in _context.DisciplineTeachers.AsNoTracking()
            join teacher in _context.Users.AsNoTracking()
                on relation.ResponsibleTeacherId equals (int?)teacher.Id
            where relation.DisciplineId == testing.DisciplineId
            orderby teacher.Name
            select new AvailableTestingTeacherDto(teacher.Id, teacher.Name))
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Назначает преподавателей и рекомендацию. Период выбора времени зав. кафедрой не задаёт:
    /// это 2-й этап выданного приказа ЛПР на семестр проверки (TestingStagePeriod).
    /// </summary>
    public async Task<TestingTeacherAssignmentDetailsDto> UpdateAssignments(
        int testingId,
        IReadOnlyList<int> teacherIds,
        DateOnly? recommendedDate,
        int? recommendedPair,
        CancellationToken cancellationToken)
    {
        if (teacherIds.Count == 0)
            throw new DocumentValidationException("Назначьте хотя бы одного преподавателя.");
        if (teacherIds.Any(id => id <= 0) || teacherIds.Distinct().Count() != teacherIds.Count)
            throw new DocumentValidationException("Список преподавателей содержит некорректные или повторяющиеся ID.");
        if (recommendedDate.HasValue != recommendedPair.HasValue)
            throw new DocumentValidationException("Рекомендуемые дата и пара задаются вместе.");
        var recommendedSlot = recommendedPair.HasValue
            ? TestingPairSchedule.All.SingleOrDefault(slot => slot.PairNumber == recommendedPair)
              ?? throw new DocumentValidationException("Указан несуществующий номер пары.")
            : null;

        var testing = await GetTestingInDepartment(testingId, cancellationToken);
        if (!testing.DisciplineId.HasValue)
            throw new DocumentValidationException("Для тестирования не задана дисциплина.");
        var period = await TestingStagePeriod.ForSemester(_context, testing.SemesterId, cancellationToken)
                     ?? throw new DocumentValidationException(TestingStagePeriod.MissingOrderMessage);
        if (recommendedDate.HasValue && !period.Contains(recommendedDate.Value))
            throw new DocumentValidationException(
                "Рекомендуемая дата должна входить в период тестирования " +
                $"({period.Start:dd.MM.yyyy}–{period.End:dd.MM.yyyy}).");
        var periodStart = period.Start;
        var periodEnd = period.End;

        var eligibleTeacherIds = await _context.DisciplineTeachers
            .Where(dt => dt.DisciplineId == testing.DisciplineId &&
                         dt.ResponsibleTeacherId.HasValue &&
                         teacherIds.Contains(dt.ResponsibleTeacherId.Value))
            .Select(dt => dt.ResponsibleTeacherId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        if (eligibleTeacherIds.Count != teacherIds.Count)
        {
            throw new DocumentValidationException(
                "Все назначаемые преподаватели должны быть привязаны к дисциплине этого тестирования.");
        }

        var startDate = periodStart.ToDateTime(TimeOnly.MinValue);
        var endDate = periodEnd.ToDateTime(TimeOnly.MinValue);
        var periodChanged = testing.SelectionPeriodStart != startDate ||
                            testing.SelectionPeriodEnd != endDate;
        // Период теперь задаёт приказ, поэтому выбранное время сбрасывается, только если в него не попадает
        var scheduleOutsidePeriod = testing.ScheduledDate.HasValue &&
                                    !period.Contains(DateOnly.FromDateTime(testing.ScheduledDate.Value));
        var newRecommendedDate = recommendedDate?.ToDateTime(TimeOnly.MinValue);
        var recommendationChanged = testing.RecommendedDate != newRecommendedDate ||
                                    testing.RecommendedPair != recommendedPair;
        var existing = await _context.TestingTeacherApprovals
            .Where(a => a.TestingId == testingId)
            .ToListAsync(cancellationToken);
        var existingTeacherIds = existing.Select(a => a.TeacherId).ToHashSet();
        var assignmentsChanged = !existingTeacherIds.SetEquals(teacherIds);

        if (periodChanged || assignmentsChanged || recommendationChanged)
        {
            await _context.InTransactionAsync(async () =>
            {
                var requestedTeacherIds = teacherIds.ToHashSet();
                var removed = existing.Where(a => !requestedTeacherIds.Contains(a.TeacherId)).ToList();
                _context.TestingTeacherApprovals.RemoveRange(removed);

                if (scheduleOutsidePeriod)
                {
                    testing.ScheduledDate = null;
                    testing.ScheduledTime = null;
                    testing.ScheduledPair = null;
                    foreach (var assignment in existing.Except(removed))
                    {
                        assignment.Status = "pending";
                        assignment.Comment = null;
                        assignment.RespondedAt = null;
                    }
                }

                foreach (var teacherId in teacherIds.Where(id => !existingTeacherIds.Contains(id)))
                {
                    _context.TestingTeacherApprovals.Add(new TestingTeacherApproval
                    {
                        TestingId = testingId,
                        TeacherId = teacherId,
                        Status = "pending"
                    });
                }

                testing.SelectionPeriodStart = startDate;
                testing.SelectionPeriodEnd = endDate;
                // Рекомендация ни к чему не обязывает: выбранное преподавателем время и ответы она не сбрасывает
                testing.RecommendedDate = newRecommendedDate;
                testing.RecommendedPair = recommendedPair;
                var recommendationText = recommendedSlot is null
                    ? null
                    : $"{recommendedDate:dd.MM.yyyy}, {recommendedSlot.PairNumber}-я пара " +
                      $"({recommendedSlot.StartsAt:HH:mm}–{recommendedSlot.EndsAt:HH:mm})";
                var recommendationSuffix = recommendationText is null
                    ? string.Empty
                    : $" Кафедра рекомендует: {recommendationText}.";
                foreach (var teacherId in teacherIds)
                {
                    string type, title, message;
                    if (!existingTeacherIds.Contains(teacherId))
                    {
                        type = "testing_assigned";
                        title = "Назначена проверка";
                        message = $"Вам назначена проверка. Выберите пару с {periodStart:dd.MM.yyyy} по {periodEnd:dd.MM.yyyy}.{recommendationSuffix}";
                    }
                    else if (scheduleOutsidePeriod || periodChanged)
                    {
                        type = "testing_period_updated";
                        title = "Изменился период проверки";
                        message = $"Период тестирования по приказу: {periodStart:dd.MM.yyyy}–{periodEnd:dd.MM.yyyy}." +
                                  (scheduleOutsidePeriod ? " Выбранное время в него не попадает — выберите его заново." : string.Empty) +
                                  recommendationSuffix;
                    }
                    else if (recommendationChanged)
                    {
                        type = "testing_recommendation_updated";
                        title = "Изменилась рекомендация по времени проверки";
                        message = recommendationText is null
                            ? "Кафедра сняла рекомендацию по дате и времени проверки."
                            : $"Кафедра рекомендует провести проверку: {recommendationText}.";
                    }
                    else
                    {
                        continue;
                    }

                    _context.WorkflowNotifications.Add(new WorkflowNotification
                    {
                        RecipientUserId = teacherId,
                        TestingId = testingId,
                        Type = type,
                        Title = title,
                        Message = message,
                        CreatedAt = DateTime.UtcNow
                    });
                }
                await _context.SaveChangesAsync(cancellationToken);
            }, cancellationToken);
        }

        return await GetAssignments(testingId, cancellationToken);
    }

    public IReadOnlyList<TestingPairSlotDto> GetPairSlots() => TestingPairSchedule.All;

    /// <summary>
    /// Проверки для страницы «Выбор преподавателей» в текущем семестре (календарь ЛПР):
    /// группы своей кафедры с выбранными дисциплинами (own — назначаем сами, outgoing — нужна заявка)
    /// и заявки от кафедр других факультетов по дисциплинам своей кафедры (incoming).
    /// </summary>
    public async Task<IReadOnlyList<DepartmentTestingDto>> GetDepartmentTestings(CancellationToken cancellationToken)
    {
        var departmentId = RequireDepartment();

        var semesterId = await TestingStagePeriod.CurrentSemesterId(_context, cancellationToken);
        if (semesterId is null)
            return Array.Empty<DepartmentTestingDto>();
        var period = await TestingStagePeriod.ForSemester(_context, semesterId, cancellationToken);

        var rows = await _context.Testings
            .AsNoTracking()
            .Where(t => t.SemesterId == semesterId && t.DisciplineId != null)
            .Where(t => t.Group!.StudyProgram!.DepartmentId == departmentId ||
                        (t.Discipline!.DepartmentId == departmentId && t.ExternalRequestSentAt != null))
            .Select(t => new
            {
                t.Id,
                t.GroupId,
                GroupName = t.Group!.GroupNumber,
                GroupDepartmentId = t.Group.StudyProgram!.DepartmentId,
                GroupDepartmentName = t.Group.StudyProgram.Department!.Name,
                GroupFacultyId = t.Group.StudyProgram.Department.FacultyId,
                GroupFacultyName = t.Group.StudyProgram.Department.Faculty!.FacultyName,
                DisciplineId = t.DisciplineId!.Value,
                DisciplineName = t.Discipline!.Name,
                DisciplineDepartmentId = t.Discipline.DepartmentId,
                DisciplineDepartmentName = t.Discipline.Department!.Name,
                DisciplineFacultyId = t.Discipline.Department.FacultyId,
                t.ExternalRequestSentAt,
                t.RecommendedDate,
                t.RecommendedPair,
                t.ScheduledDate,
                t.ScheduledTime,
                t.ScheduledPair
            })
            .ToListAsync(cancellationToken);

        var testingIds = rows.Select(r => r.Id).ToList();
        var teachers = await (
            from approval in _context.TestingTeacherApprovals.AsNoTracking()
            join teacher in _context.Users.AsNoTracking() on approval.TeacherId equals teacher.Id
            where testingIds.Contains(approval.TestingId)
            orderby teacher.Name
            select new { approval.TestingId, approval.TeacherId, teacher.Name, approval.Status, approval.Comment, approval.RespondedAt })
            .ToListAsync(cancellationToken);
        var teachersByTesting = teachers.ToLookup(a => a.TestingId);

        return rows
            .Select(r =>
            {
                var info = new TestingManagingDepartment.Info(
                    r.GroupDepartmentId, r.GroupFacultyId,
                    r.DisciplineDepartmentId, r.DisciplineFacultyId, r.ExternalRequestSentAt);
                var kind = r.GroupDepartmentId == departmentId
                    ? (info.IsExternal ? "outgoing" : "own")
                    : "incoming";
                return new DepartmentTestingDto(
                    r.Id,
                    r.GroupId,
                    r.GroupName,
                    r.GroupDepartmentName,
                    r.GroupFacultyName,
                    r.DisciplineId,
                    r.DisciplineName,
                    r.DisciplineDepartmentName,
                    kind,
                    info.ManagingDepartmentId == departmentId,
                    r.ExternalRequestSentAt.HasValue ? ToUtc(r.ExternalRequestSentAt.Value) : null,
                    period?.Start,
                    period?.End,
                    r.RecommendedDate.HasValue ? DateOnly.FromDateTime(r.RecommendedDate.Value) : null,
                    r.RecommendedPair,
                    r.ScheduledDate.HasValue ? DateOnly.FromDateTime(r.ScheduledDate.Value) : null,
                    r.ScheduledTime.HasValue ? TimeOnly.FromTimeSpan(r.ScheduledTime.Value) : null,
                    r.ScheduledPair,
                    teachersByTesting[r.Id]
                        .Select(a => new TestingTeacherAssignmentDto(
                            a.TeacherId,
                            a.Name,
                            a.Status ?? "pending",
                            a.Comment,
                            a.RespondedAt.HasValue ? ToUtc(a.RespondedAt.Value) : null))
                        .ToList());
            })
            .OrderBy(r => r.Kind == "incoming")
            .ThenBy(r => r.GroupName)
            .ThenBy(r => r.DisciplineName)
            .ToList();
    }

    /// <summary>
    /// Заявка кафедре другого факультета: дисциплина группы своей кафедры закреплена за ней,
    /// поэтому преподавателей и период назначает она. Повторная отправка ничего не меняет.
    /// </summary>
    public async Task<DateTimeOffset> SendExternalRequest(int testingId, CancellationToken cancellationToken)
    {
        var departmentId = RequireDepartment();
        var testing = await _context.Testings
            .Include(t => t.Group)
            .Include(t => t.Discipline)
            .SingleOrDefaultAsync(t => t.Id == testingId, cancellationToken)
            ?? throw new DocumentNotFoundException("Тестирование не найдено");
        var info = await TestingManagingDepartment.LoadAsync(_context, testingId, cancellationToken);
        if (info?.GroupDepartmentId != departmentId)
            throw new DocumentAccessException("Заявку отправляет кафедра, за которой закреплена группа.");
        if (!testing.DisciplineId.HasValue || !info.IsExternal || info.DisciplineDepartmentId is null)
            throw new DocumentValidationException("Заявка нужна только для дисциплин кафедр другого факультета.");

        if (testing.ExternalRequestSentAt is null)
        {
            var groupDepartmentName = await _context.Departments
                .Where(d => d.Id == departmentId)
                .Select(d => d.Name)
                .SingleOrDefaultAsync(cancellationToken);
            testing.ExternalRequestSentAt = DateTime.UtcNow;
            _context.WorkflowNotifications.Add(new WorkflowNotification
            {
                RecipientDepartmentId = info.DisciplineDepartmentId,
                TestingId = testingId,
                Type = "testing_external_request",
                Title = "Заявка на проверку остаточных знаний",
                Message = $"Кафедра {groupDepartmentName} просит назначить преподавателей и период проверки: " +
                          $"группа {testing.Group?.GroupNumber}, дисциплина «{testing.Discipline?.Name}».",
                CreatedAt = testing.ExternalRequestSentAt.Value
            });
            await _context.SaveChangesAsync(cancellationToken);
        }

        return ToUtc(testing.ExternalRequestSentAt.Value);
    }

    private static DateTimeOffset ToUtc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public async Task<IReadOnlyList<WorkflowNotificationDto>> GetDepartmentNotifications(
        bool unreadOnly,
        CancellationToken cancellationToken)
    {
        var departmentId = RequireDepartment();
        var notifications = _context.WorkflowNotifications
            .AsNoTracking()
            .Where(n => n.RecipientDepartmentId == departmentId);
        if (unreadOnly)
            notifications = notifications.Where(n => n.ReadAt == null);

        return await notifications
            .OrderByDescending(n => n.CreatedAt)
            .Take(100)
            .Select(n => new WorkflowNotificationDto(
                n.Id,
                n.TestingId,
                n.Type,
                n.Title,
                n.Message,
                new DateTimeOffset(DateTime.SpecifyKind(n.CreatedAt, DateTimeKind.Utc)),
                n.ReadAt.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(n.ReadAt.Value, DateTimeKind.Utc))
                    : null))
            .ToListAsync(cancellationToken);
    }

    public async Task MarkDepartmentNotificationRead(
        int notificationId,
        CancellationToken cancellationToken)
    {
        var departmentId = RequireDepartment();
        var notification = await _context.WorkflowNotifications
            .SingleOrDefaultAsync(n => n.Id == notificationId &&
                                      n.RecipientDepartmentId == departmentId,
                cancellationToken);
        if (notification is null)
            throw new DocumentNotFoundException("Уведомление не найдено.");
        notification.ReadAt ??= DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);
    }

    private async Task<Testing> GetTestingInDepartment(
        int testingId,
        CancellationToken cancellationToken)
    {
        var departmentId = RequireDepartment();
        // if (!_currentUser.UserId.HasValue)
        //     throw new DocumentAccessException($"Не определён текущий пользователь или его кафедра. _currentUser.UserId = {_currentUser.UserId}");

        var testing = await _context.Testings
            .Include(t => t.Group)
            .Include(t => t.Discipline)
            .SingleOrDefaultAsync(t => t.Id == testingId, cancellationToken);
        if (testing is null)
            throw new DocumentNotFoundException("Тестирование не найдено");

        var info = await TestingManagingDepartment.LoadAsync(_context, testingId, cancellationToken);
        if (info?.ManagingDepartmentId != departmentId)
            throw new DocumentAccessException(info is { IsExternal: true, ExternalRequestSentAt: null }
                ? "Дисциплина закреплена за кафедрой другого факультета: отправьте ей заявку."
                : "Нельзя управлять тестированием другой кафедры.");

        return testing;
    }

    private int RequireDepartment() =>
        _currentUser.DepartmentId ??
        throw new DocumentAccessException("Не определена кафедра текущего пользователя.");
}
