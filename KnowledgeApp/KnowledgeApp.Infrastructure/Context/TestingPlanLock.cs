using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.Infrastructure.Context;

public static class TestingPlanLock
{
    // Все записи плана и привязка реальных тестирований используют один порядок блокировок.
    public static async Task<TestingPlanningState> LockTestingPlan(this KnowledgeTestDbContext context,
        CancellationToken ct = default)
    {
        // Если базу очистили после миграций, первый запрос восстановит служебную строку.
        // Первичный ключ исключает дубликат при одновременном запуске.
        await context.Database.ExecuteSqlRawAsync("""
            INSERT INTO testing_planning_state (id, version) VALUES (1, 0)
            ON DUPLICATE KEY UPDATE id = 1
            """, ct);
        return (await context.TestingPlanningStates
            .FromSqlRaw("SELECT * FROM testing_planning_state WHERE id = 1 FOR UPDATE").ToListAsync(ct)).Single();
    }
}
