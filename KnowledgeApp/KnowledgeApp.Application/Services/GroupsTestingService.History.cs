using System.Data;
using KnowledgeApp.Domain.Planning;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.Application.Services;

public sealed partial class GroupsTestingService
{
    public Task<TestingHistoryImportResult> ImportHistory(Stream file, CancellationToken ct)
    {
        var rows = TestingHistoryWorkbook.Read(file, ct);
        return context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var state = await context.LockTestingPlan(ct);
            var semesters = await context.Semesters.AsNoTracking()
                .Select(s => new PlanningSemester(s.Id, s.SemesterYear, s.SemesterPart)).ToListAsync(ct);
            var now = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(options.TimeZoneId));
            var current = PlanningCalendar.GetCurrent(semesters, DateOnly.FromDateTime(now.Date),
                options.SpringStartMonth, options.AutumnStartMonth);
            var semestersByDate = semesters.ToLookup(s => (s.Year, s.Part));
            var groups = await context.StudyGroups.AsNoTracking().Select(g => new { g.Id, g.GroupNumber }).ToListAsync(ct);
            var groupsByNumber = groups.ToLookup(g => g.GroupNumber.Trim(), StringComparer.OrdinalIgnoreCase);

            var keys = new HashSet<(int GroupId, int SemesterId)>();
            foreach (var row in rows)
            {
                var group = groupsByNumber[row.GroupNumber];
                if (group.Count() != 1)
                    throw new ArgumentException($"Строка {row.Number}: номер группы «{row.GroupNumber}» отсутствует в справочнике или неоднозначен.");
                var semester = semestersByDate[(row.Year, row.Part)];
                if (semester.Count() != 1)
                    throw new ArgumentException($"Строка {row.Number}: указанного семестра нет в справочнике или он неоднозначен.");
                if (semester.Single().Position >= current.Position)
                    throw new ArgumentException($"Строка {row.Number}: укажите семестр раньше текущего.");
                keys.Add((group.Single().Id, semester.Single().Id));
            }

            var semesterIds = keys.Select(k => k.SemesterId).Distinct().ToArray();
            var history = await context.Testings.AsNoTracking()
                .Where(t => t.SemesterId != null && semesterIds.Contains(t.SemesterId.Value) && t.Status != null)
                .Select(t => new { t.GroupId, SemesterId = t.SemesterId!.Value, t.Status }).ToListAsync(ct);
            keys.ExceptWith(history.Where(t => GroupTestingPlanner.HasCompletedTesting([t.Status]))
                .Select(t => (t.GroupId, t.SemesterId)));
            if (keys.Count > 0)
            {
                context.Testings.AddRange(keys.Select(k => new Testing
                {
                    GroupId = k.GroupId, SemesterId = k.SemesterId, Status = "Completed"
                }));
                state.Version++;
                await context.SaveChangesAsync(ct);
                if (state.InitializedAt is not null && state.CurrentSemesterId == current.Id)
                {
                    // Не сохраняем историю, которая сделала бы сохранённый ручной план нечитаемым.
                    try { Evaluate(await Load(ct)); }
                    catch (PlanningRuleException e)
                    {
                        throw new PlanningRuleException($"Импорт конфликтует с текущим планом. {e.Message}");
                    }
                }
            }

            await tx.CommitAsync(ct);
            return new TestingHistoryImportResult(keys.Count, rows.Count - keys.Count);
        });
    }
}

public sealed record TestingHistoryImportResult(int Added, int Skipped);
