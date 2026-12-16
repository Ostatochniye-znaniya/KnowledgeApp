using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.Application.Services;

/// <summary>
/// Период проведения тестирования — 2-й этап выданного (подписанного) приказа ЛПР на семестр проверки.
/// В его рамках зав. кафедрой рекомендует дату и время, а преподаватели выбирают и переназначают их;
/// задать или сдвинуть этот период может только ЛПР новым приказом.
/// </summary>
public static class TestingStagePeriod
{
    public sealed record Period(int OrderId, string? OrderNumber, DateOnly Start, DateOnly End)
    {
        public bool Contains(DateOnly date) => date >= Start && date <= End;
    }

    /// <summary>
    /// Текущий семестр по календарю планирования ЛПР (как в GroupsTestingOptions и миграции семестров):
    /// весенний — с февраля по июль, осенний — с августа по январь следующего года включительно.
    /// </summary>
    public static async Task<int?> CurrentSemesterId(
        KnowledgeTestDbContext context,
        CancellationToken cancellationToken,
        DateOnly? today = null)
    {
        var date = today ?? AcademicPeriod.MoscowToday();
        var year = date.Month < 2 ? date.Year - 1 : date.Year;
        var part = date.Month is >= 2 and < 8 ? 1 : 2;
        return await context.Semesters
            .AsNoTracking()
            .Where(s => s.SemesterYear == year && s.SemesterPart == part)
            .OrderBy(s => s.Id)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public static async Task<Period?> ForSemester(
        KnowledgeTestDbContext context,
        int? semesterId,
        CancellationToken cancellationToken)
    {
        if (semesterId is null)
            return null;
        var periods = await ForSemesters(context, [semesterId.Value], cancellationToken);
        return periods.GetValueOrDefault(semesterId.Value);
    }

    /// <summary>Период по каждому семестру, на который есть выданный приказ; последний приказ — главный.</summary>
    public static async Task<IReadOnlyDictionary<int, Period>> ForSemesters(
        KnowledgeTestDbContext context,
        IEnumerable<int> semesterIds,
        CancellationToken cancellationToken)
    {
        var ids = semesterIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<int, Period>();

        var orders = await context.Orders
            .AsNoTracking()
            .Where(o => o.Status == OrderStatuses.Issued && ids.Contains(o.SemesterId))
            .Select(o => new
            {
                o.Id,
                o.Number,
                o.SemesterId,
                o.OrderDate,
                Start = o.TestingStageStartDate ?? o.TestingStartDate,
                End = o.TestingStageEndDate ?? o.TestingEndDate
            })
            .ToListAsync(cancellationToken);

        return orders
            .GroupBy(o => o.SemesterId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var latest = group.OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id).First();
                    return new Period(latest.Id, latest.Number, latest.Start, latest.End);
                });
    }

    public const string MissingOrderMessage =
        "Период тестирования не определён: на семестр проверки ещё нет выданного приказа ЛПР.";
}
