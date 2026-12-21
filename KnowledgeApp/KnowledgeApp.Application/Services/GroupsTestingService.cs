using KnowledgeApp.Domain.Enums;
using System.Data;
using KnowledgeApp.Application.DTOs.GroupsTesting;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Domain.Planning;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.Application.Services;

public sealed partial class GroupsTestingService(
    KnowledgeTestDbContext context, IOptions<GroupsTestingOptions> settings, TimeProvider clock,
    ICurrentUserProvider? currentUser = null)
{
    private readonly GroupsTestingOptions options = settings.Value;

    public async Task<GroupsTestingResponse?> Get(int? facultyId, string? direction, CancellationToken ct)
    {
        if (facultyId is <= 0 || direction?.Length > 50)
            throw new ArgumentException("Некорректные фильтры факультета или направления");
        // Все чтения относятся к одному согласованному снимку, GET ничего не сохраняет.
        return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var state = await context.TestingPlanningStates.AsNoTracking().SingleOrDefaultAsync(s => s.Id == 1, ct);
            if (state is null) return null;
            var snapshot = await Load(ct);
            if (state.CurrentSemesterId != snapshot.Current.Id || state.InitializedAt is null) return null;
            var response = ToResponse(snapshot, state.Version, Evaluate(snapshot), facultyId, direction?.Trim());
            await tx.CommitAsync(ct);
            return response;
        });
    }

    public Task<GroupsTestingResponse> AutoFill(CancellationToken ct) => Write(null, ct);

    public Task<GroupsTestingResponse> Update(UpdateGroupsTestingRequest? request, CancellationToken ct)
    {
        if (request is null || request.CurrentSemesterId <= 0 || request.Version is null or < 0
            || request.Changes is null || (request.Changes.Count == 0 && request.StudentListFormationPeriod is null)
            || request.Changes.Count > 10000
            || request.Changes.Any(c => c is null || c.GroupId <= 0 || c.SemesterId <= 0)
            || request.Changes.GroupBy(c => (c.GroupId, c.SemesterId)).Any(g => g.Count() > 1))
            throw new ArgumentException("Укажите currentSemesterId, version и изменения назначений или период формирования списка студентов");
        if (request.StudentListFormationPeriod is { } period
            && (period.StartDate == default || period.EndDate == default || period.EndDate < period.StartDate))
            throw new ArgumentException("Укажите обе даты формирования списка студентов. Окончание должно быть не раньше начала.");
        return Write(request, ct);
    }

    private Task<GroupsTestingResponse> Write(UpdateGroupsTestingRequest? request, CancellationToken ct) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            // Повтор transient-транзакции начинается без оставшихся отслеживаемых объектов.
            context.ChangeTracker.Clear();
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            // Общая строка сериализует POST/PATCH, в том числе первый подбор и пустой план.
            var state = await context.LockTestingPlan(ct);
            var snapshot = await Load(ct);
            if (request is null && (state.InitializedAt is null || state.CurrentSemesterId != snapshot.Current.Id)
                && !await context.Orders.AnyAsync(o => o.SemesterId == snapshot.Current.Id
                    && (o.Status == OrderStatuses.Issued || o.Status == OrderStatuses.Project), ct))
                throw new PlanningRuleException("Сначала переведите приказ на текущий семестр в проект.");
            if (request is not null)
            {
                if (state.InitializedAt is null || state.CurrentSemesterId != snapshot.Current.Id
                    || request.CurrentSemesterId != snapshot.Current.Id || request.Version != state.Version)
                    throw new PlanningRuleException("Период или версия плана изменились. Обновите список перед сохранением.");
                ApplyChanges(snapshot, request.Changes!);
            }

            var periodChanged = false;
            if (request?.StudentListFormationPeriod is { } period)
            {
                var semester = snapshot.Semesters[snapshot.Current.Id];
                periodChanged = semester.StudentListFormationStartDate != period.StartDate
                    || semester.StudentListFormationEndDate != period.EndDate;
                if (periodChanged)
                {
                    semester.StudentListFormationStartDate = period.StartDate;
                    semester.StudentListFormationEndDate = period.EndDate;
                    context.Semesters.Attach(semester);
                    context.Entry(semester).Property(s => s.StudentListFormationStartDate).IsModified = true;
                    context.Entry(semester).Property(s => s.StudentListFormationEndDate).IsModified = true;
                }
            }
            var evaluation = await SavePlan(state, snapshot, periodChanged, ct);
            var response = ToResponse(snapshot, state.Version, evaluation, null, null);
            await tx.CommitAsync(ct);
            return response;
        });

    // Используем транзакцию перевода в проект, чтобы план и статус сохранились вместе.
    internal async Task StartForOrder(int semesterId, CancellationToken ct)
    {
        var state = await context.LockTestingPlan(ct);
        var snapshot = await Load(ct);
        if (semesterId != snapshot.Current.Id)
            throw new PlanningRuleException("Перевести в проект можно только приказ на текущий семестр.");
        await SavePlan(state, snapshot, false, ct);
    }

    private async Task<Dictionary<CohortKey, ProfilePlan>> SavePlan(TestingPlanningState state, Snapshot snapshot,
        bool periodChanged, CancellationToken ct)
    {
        var evaluation = Evaluate(snapshot);
        var newPeriod = state.CurrentSemesterId != snapshot.Current.Id || state.InitializedAt is null;
        var changed = await SynchronizeRecommendations(snapshot, evaluation, ct) || newPeriod || periodChanged;
        if (changed)
        {
            state.CurrentSemesterId = snapshot.Current.Id;
            if (newPeriod) state.InitializedAt = clock.GetUtcNow().UtcDateTime;
            state.Version++;
            await context.SaveChangesAsync(ct);
        }
        return evaluation;
    }

    private void ApplyChanges(Snapshot snapshot, IReadOnlyList<GroupsTestingChange> changes)
    {
        foreach (var change in changes)
        {
            if (!snapshot.Groups.TryGetValue(change.GroupId, out var group)
                || !snapshot.GroupCohorts.TryGetValue(group.Id, out var cohort)
                || !snapshot.PlanningIds.Contains(change.SemesterId))
                throw new ArgumentException("Группа или семестр не входят в текущий план");
            if (change.SemesterId == snapshot.Current.Id && snapshot.DecisionFor(cohort) is not null)
                throw new PlanningRuleException("Участие по этому профилю и курсу уже подтверждено кафедрой.");
            if (change.Planned && (!group.IsActive || !MatchesRules(group, snapshot.Semesters[change.SemesterId])))
                throw new PlanningRuleException("Группа не подходит для тестирования в этом семестре.");
            var existing = snapshot.Assignments.Find(a => a.GroupId == change.GroupId && a.SemesterId == change.SemesterId);
            if (existing?.Locked == true || existing?.Author == "automatic")
            {
                if (change.Planned == (existing is not null)) continue; // Идемпотентное подтверждение.
                throw new PlanningRuleException("Нельзя напрямую менять автоматические назначения или назначения с тестированиями");
            }
            if (existing is not null) snapshot.Assignments.Remove(existing);
            if (change.Planned) snapshot.Assignments.Add(new(change.GroupId, change.SemesterId, "manual"));
        }
        // Проверяется итог всего пакета, поэтому порядок снятия и назначения не важен.
    }

    private static bool MatchesRules(StudyGroup group, Semester semester) =>
        TestingStudyEligibility.Allows(group.EducationLevel,
            TestingStudyEligibility.CourseAt(group.GroupNumber, new(semester.Id, semester.SemesterYear, semester.SemesterPart)),
            semester.SemesterPart);

    private static IEnumerable<Participation> CohortHistory(Snapshot snapshot, CohortKey key) =>
        snapshot.History.Where(h => h.Completed && snapshot.GroupCohorts.GetValueOrDefault(h.GroupId) == key)
            .Select(h => new Participation(h.GroupId, snapshot.Semesters[h.SemesterId].SemesterYear * 2
                + snapshot.Semesters[h.SemesterId].SemesterPart - 1));

    private static Dictionary<int, HashSet<int>> EligibleBySemester(Snapshot snapshot, Cohort cohort) =>
        snapshot.PlanningIds.ToDictionary(id => id, id => cohort.Groups
            .Where(g => g.IsActive && MatchesRules(g, snapshot.Semesters[id])).Select(g => g.Id).ToHashSet());

    private Dictionary<CohortKey, ProfilePlan> Evaluate(Snapshot snapshot)
    {
        var window = snapshot.Window.Where(s => s.Period != "past")
            .Select(s => new PlanningSemester(s.Id, s.SemesterYear, s.SemesterPart)).ToArray();
        return snapshot.Cohorts.ToDictionary(c => c.Key, c =>
        {
            var allowed = EligibleBySemester(snapshot, c);
            var active = allowed.Values.SelectMany(ids => ids).Distinct().ToArray();
            var assignments = snapshot.Assignments.Where(a => snapshot.GroupCohorts.GetValueOrDefault(a.GroupId) == c.Key
                && (a.Locked || allowed[a.SemesterId].Contains(a.GroupId))).ToList();
            var decision = snapshot.DecisionFor(c.Key);
            var skipped = new HashSet<int>();
            if (decision is not null)
            {
                assignments.RemoveAll(a => a.SemesterId == snapshot.Current.Id);
                if (decision.SelectedGroupId is int selected)
                    assignments.Add(new(selected, snapshot.Current.Id, "manual", Locked: true));
                else skipped.Add(snapshot.Current.Id);
            }
            return GroupTestingPlanner.Calculate(active, CohortHistory(snapshot, c.Key), window, assignments, skipped, allowed);
        });
    }

    // Для расчёта будущего учитываем решение HOD, в recommendation_history сохраняем исходный выбор ЛПР.
    private static Dictionary<(int, int), PlanAssignment> RecommendationAssignments(Snapshot snapshot,
        Dictionary<CohortKey, ProfilePlan> evaluation)
    {
        var result = evaluation.Values.SelectMany(p => p.Assignments).ToDictionary(a => (a.GroupId, a.SemesterId));
        // Пока справочник дополняют, сохраняем прежние рекомендации для неклассифицированных групп.
        foreach (var original in snapshot.Assignments.Where(a => snapshot.Groups[a.GroupId].EducationLevel is null))
            result.TryAdd((original.GroupId, original.SemesterId), original);
        // Архивирование после выпуска рекомендаций не стирает исходную строку текущего семестра.
        // HOD сможет отказаться от неё и указать замену, сохранив объяснение.
        foreach (var original in snapshot.Assignments.Where(a => a.Locked && !snapshot.GroupCohorts.ContainsKey(a.GroupId)))
            result.TryAdd((original.GroupId, original.SemesterId), original);
        foreach (var original in snapshot.Assignments.Where(a => a.SemesterId == snapshot.Current.Id
            && !snapshot.Groups[a.GroupId].IsActive && MatchesRules(snapshot.Groups[a.GroupId], snapshot.Semesters[a.SemesterId])))
        {
            var cohort = snapshot.GroupCohorts[original.GroupId];
            foreach (var key in result.Keys.Where(k => k.SemesterId == snapshot.Current.Id && snapshot.GroupCohorts.GetValueOrDefault(k.GroupId) == cohort).ToArray())
                result.Remove(key);
            result[(original.GroupId, original.SemesterId)] = original;
        }
        foreach (var decision in snapshot.Decisions)
        {
            if (decision.Course is not int course) continue;
            var cohort = new CohortKey(decision.StudyProgramId, course);
            foreach (var key in result.Keys.Where(k => k.SemesterId == snapshot.Current.Id
                && snapshot.GroupCohorts.GetValueOrDefault(k.GroupId) == cohort).ToArray())
                result.Remove(key);
            foreach (var original in snapshot.Assignments.Where(a => a.SemesterId == snapshot.Current.Id
                && snapshot.GroupCohorts.GetValueOrDefault(a.GroupId) == cohort))
                result[(original.GroupId, original.SemesterId)] = original;
        }
        return result;
    }

    private async Task<bool> SynchronizeRecommendations(Snapshot snapshot, Dictionary<CohortKey, ProfilePlan> evaluation,
        CancellationToken ct)
    {
        var desired = RecommendationAssignments(snapshot, evaluation);
        var stored = await context.RecommendationHistory.Where(p => snapshot.PlanningIds.Contains(p.SemesterId)).ToListAsync(ct);
        var changed = false;
        foreach (var assignment in stored)
        {
            if (!desired.TryGetValue((assignment.StudyGroupId, assignment.SemesterId), out var next))
            {
                context.RecommendationHistory.Remove(assignment); changed = true;
            }
            else if (assignment.Author != next.Author)
            {
                assignment.Author = next.Author;
                if (next.Author == "manual") assignment.UserId = currentUser?.UserId ?? assignment.UserId;
                assignment.RecommendedAt = clock.GetUtcNow().UtcDateTime;
                changed = true;
            }
        }
        var existingKeys = stored.Select(p => (p.StudyGroupId, p.SemesterId)).ToHashSet();
        foreach (var item in desired.Values.Where(a => !existingKeys.Contains((a.GroupId, a.SemesterId))))
        {
            context.RecommendationHistory.Add(new RecommendationHistory {
                StudyGroupId = item.GroupId, SemesterId = item.SemesterId, Author = item.Author,
                RecommendedAt = clock.GetUtcNow().UtcDateTime, UserId = currentUser?.UserId });
            changed = true;
        }
        snapshot.Assignments = desired.Values.ToList();
        return changed;
    }

    private async Task<Snapshot> Load(CancellationToken ct)
    {
        var semesters = await context.Semesters.AsNoTracking().ToListAsync(ct);
        var window = GetWindow(semesters);
        var current = window.Single(s => s.Period == "current").Id;
        var planningIds = window.Where(s => s.Period != "past").Select(s => s.Id).ToArray();
        var programs = await context.StudyPrograms.AsNoTracking().Include(p => p.StudyGroups)
            .Include(p => p.Department).ThenInclude(d => d!.Faculty).OrderBy(p => p.Id).ToListAsync(ct);
        var groups = programs.SelectMany(p => p.StudyGroups).ToDictionary(g => g.Id);
        var currentSemester = semesters.Single(s => s.Id == current);
        var currentPeriod = new PlanningSemester(current, currentSemester.SemesterYear, currentSemester.SemesterPart);
        var cohorts = programs.SelectMany(program => program.StudyGroups
            .Select(g => (Group: g, Course: TestingStudyEligibility.CourseAt(g.GroupNumber, currentPeriod)))
            .Where(item => item.Course.HasValue)
            .GroupBy(item => item.Course!.Value)
            .Select(items => new Cohort(new(program.Id, items.Key), program, items.Select(item => item.Group).ToArray())))
            .ToArray();
        var groupCohorts = cohorts.SelectMany(c => c.Groups.Select(g => (g.Id, c.Key))).ToDictionary(g => g.Id, g => g.Key);
        var decisions = await context.GroupParticipationDecisions.AsNoTracking().Where(d => d.SemesterId == current).ToListAsync(ct);
        var tests = await context.Testings.AsNoTracking().Where(t => t.SemesterId != null)
            .Select(t => new {
                t.Id, t.GroupId, SemesterId = t.SemesterId!.Value, t.Status,
                Started = t.DisciplineId != null || t.ReportId != null || t.ScheduledDate != null
                    || t.ScheduledTime != null || t.SelectionPeriodStart != null || t.SelectionPeriodEnd != null
                    || t.IsInPerson != null || t.Room != null || t.LmsUrl != null || t.ResultOfTesting != null
                    || context.TestingTeacherApprovals.Any(a => a.TestingId == t.Id) })
            .ToListAsync(ct);
        var semesterIds = semesters.Select(s => s.Id).ToHashSet();
        var validTests = tests.Where(t => groups.ContainsKey(t.GroupId) && semesterIds.Contains(t.SemesterId)).ToList();
        var history = validTests.GroupBy(t => (t.GroupId, t.SemesterId))
            .Select(g => new HistoryRow(g.Key.GroupId, g.Key.SemesterId,
                GroupTestingPlanner.HasCompletedTesting(g.Select(t => t.Status)))).ToList();
        var historyKeys = history.Select(h => (h.GroupId, h.SemesterId)).ToHashSet();
        var rows = await context.RecommendationHistory.AsNoTracking().Where(p => planningIds.Contains(p.SemesterId)).ToListAsync(ct);
        var assignments = rows.Select(p => new PlanAssignment(p.StudyGroupId, p.SemesterId, p.Author,
            historyKeys.Contains((p.StudyGroupId, p.SemesterId)))).ToList();
        var assignmentKeys = assignments.Select(a => (a.GroupId, a.SemesterId)).ToHashSet();
        var decidedCohorts = decisions.Where(d => d.Course.HasValue)
            .Select(d => new CohortKey(d.StudyProgramId, d.Course!.Value)).ToHashSet();
        foreach (var row in history.Where(h => planningIds.Contains(h.SemesterId) && groupCohorts.ContainsKey(h.GroupId)
            && !(h.SemesterId == current && decidedCohorts.Contains(groupCohorts[h.GroupId]))))
            if (assignmentKeys.Add((row.GroupId, row.SemesterId)))
                assignments.Add(new(row.GroupId, row.SemesterId, "manual", Locked: true));
        return new(cohorts, semesters.ToDictionary(s => s.Id), window, groups, groupCohorts, history, assignments, decisions,
            validTests.Select(t => new TestingRow(t.Id, t.GroupId, t.SemesterId,
                t.Started || GroupTestingPlanner.HasCompletedTesting([t.Status]))).ToList());
    }

    private IReadOnlyList<TestingSemesterDto> GetWindow(List<Semester> semesters)
    {
        var now = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(options.TimeZoneId));
        return PlanningCalendar.GetWindow(semesters.Select(s => new PlanningSemester(s.Id, s.SemesterYear, s.SemesterPart)),
                DateOnly.FromDateTime(now.Date), options.SpringStartMonth, options.AutumnStartMonth)
            .Select((s, index) => new TestingSemesterDto(s.Id, s.Year, s.Part,
                index < 8 ? "past" : index == 8 ? "current" : "future")).ToArray();
    }

    private static GroupsTestingResponse ToResponse(Snapshot snapshot, long version,
        Dictionary<CohortKey, ProfilePlan> evaluation, int? facultyId, string? direction, int? departmentId = null)
    {
        var stored = snapshot.Assignments.ToDictionary(a => (a.GroupId, a.SemesterId));
        var expected = RecommendationAssignments(snapshot, evaluation);
        var requiresRecalculation = stored.Count != expected.Count || expected.Any(p =>
            !stored.TryGetValue(p.Key, out var existing) || existing.Author != p.Value.Author);
        var past = snapshot.Window.Where(s => s.Period == "past").ToList();
        var history = snapshot.History.ToDictionary(h => (h.GroupId, h.SemesterId));
        int[] visibleSemesters = departmentId.HasValue ? [snapshot.Current.Id] : snapshot.PlanningIds;
        var programs = snapshot.Cohorts
            .Where(c => (!facultyId.HasValue || c.Program.Department?.FacultyId == facultyId)
                && (!departmentId.HasValue || c.Program.DepartmentId == departmentId)
                && (string.IsNullOrEmpty(direction) || string.Equals(c.Program.CypherOfTheDirection, direction, StringComparison.OrdinalIgnoreCase)))
            .Select(c => (Cohort: c, Groups: c.Groups
                .Where(g => visibleSemesters.Any(id => MatchesRules(g, snapshot.Semesters[id])))
                .OrderBy(g => g.GroupNumber).ToArray()))
            .Where(item => item.Groups.Length > 0)
            .Select(item =>
            {
                var (cohort, groups) = item;
                var program = cohort.Program;
                var decision = snapshot.DecisionFor(cohort.Key);
                int? VisibleGroup(int? id) => groups.Any(g => g.Id == id) ? id : null;
                var courseGroups = groups.Select(g => new TestingGroupDto(g.Id, g.GroupNumber, cohort.Key.Course,
                    past.Select(s => new TestingHistoryCellDto(s.Id,
                        history.GetValueOrDefault((g.Id, s.Id))?.Completed)).ToArray(),
                    snapshot.Window.Where(s => s.Period != "past").Select(s =>
                    {
                        if (!MatchesRules(g, snapshot.Semesters[s.Id]))
                            return new PlannedTestingCellDto(s.Id, false, null, false, "Уровень образования или курс не подходят для этого семестра");
                        stored.TryGetValue((g.Id, s.Id), out var actual);
                        var cell = evaluation[cohort.Key].Cells.GetValueOrDefault((g.Id, s.Id))
                            ?? new PlanCell(false, null, false, "Группа в архиве");
                        var confirmed = s.Id == snapshot.Current.Id && decision is not null;
                        return new PlannedTestingCellDto(s.Id, actual is not null, actual?.Author,
                            !requiresRecalculation && cell.Editable && !confirmed && g.IsActive,
                            requiresRecalculation ? "Требуется пересчёт плана."
                                : confirmed ? "Участие подтверждено кафедрой" : cell.RestrictionReason);
                    }).ToArray(), g.IsActive)).ToArray();
                return new TestingStudyProgramDto(program.Id, program.Name, program.CypherOfTheDirection,
                    program.Department?.FacultyId, program.Department?.Faculty?.FacultyName, courseGroups,
                    decision is null ? null : new ParticipationDecisionDto(
                        VisibleGroup(decision.RecommendedGroupId), VisibleGroup(decision.SelectedGroupId), decision.Reason, decision.DecidedAt),
                    cohort.Key.Course);
            }).ToArray();
        var semester = snapshot.Semesters[snapshot.Current.Id];
        var period = semester.StudentListFormationStartDate is { } start && semester.StudentListFormationEndDate is { } end
            ? new StudentListFormationPeriodDto(start, end) : null;
        return new(snapshot.Current.Id, version, requiresRecalculation, snapshot.Window, programs, period);
    }

    private sealed record TestingRow(int Id, int GroupId, int SemesterId, bool Started);
    private sealed record HistoryRow(int GroupId, int SemesterId, bool Completed);
    private readonly record struct CohortKey(int StudyProgramId, int Course);
    private sealed record Cohort(CohortKey Key, StudyProgram Program, StudyGroup[] Groups);
    private sealed class Snapshot(Cohort[] cohorts, Dictionary<int, Semester> semesters,
        IReadOnlyList<TestingSemesterDto> window, Dictionary<int, StudyGroup> groups, Dictionary<int, CohortKey> groupCohorts,
        List<HistoryRow> history, List<PlanAssignment> assignments, List<GroupParticipationDecision> decisions,
        List<TestingRow> tests)
    {
        public List<GroupParticipationDecision> Decisions { get; } = decisions;
        public List<TestingRow> Tests { get; } = tests;
        public Cohort[] Cohorts { get; } = cohorts;
        public Dictionary<int, StudyGroup> Groups { get; } = groups;
        public Dictionary<int, Semester> Semesters { get; } = semesters;
        public IReadOnlyList<TestingSemesterDto> Window { get; } = window;
        public TestingSemesterDto Current => Window.Single(s => s.Period == "current");
        public int[] PlanningIds => Window.Where(s => s.Period != "past").Select(s => s.Id).ToArray();
        public Dictionary<int, CohortKey> GroupCohorts { get; } = groupCohorts;
        public List<HistoryRow> History { get; } = history;
        public List<PlanAssignment> Assignments { get; set; } = assignments;
        public GroupParticipationDecision? DecisionFor(CohortKey cohort) => Decisions.SingleOrDefault(d =>
            d.StudyProgramId == cohort.StudyProgramId && d.Course == cohort.Course);
    }
}
