using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Domain.Entities;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.Application.Services;

public sealed class TestingResultsImportService(
    KnowledgeTestDbContext context,
    IExternalTestingResultsClient resultsClient)
{
    public async Task<int> ImportAsync(int testingId, CancellationToken cancellationToken)
    {
        if (testingId <= 0)
            throw new DocumentValidationException("Укажите корректное тестирование.");

        if (string.IsNullOrWhiteSpace(resultsClient.SourceSystem) || resultsClient.SourceSystem.Length > 32)
            throw new InvalidOperationException("Не настроен допустимый идентификатор источника результатов.");

        if (!await context.Testings.AnyAsync(testing => testing.Id == testingId, cancellationToken))
            throw new DocumentNotFoundException("Тестирование не найдено.");

        var results = await resultsClient.GetResultsAsync(testingId, cancellationToken);
        ValidateResults(results);

        return await context.InTransactionAsync<int>(
            null,
            async () =>
            {
                context.ChangeTracker.Clear();
                if (!await context.Testings.AnyAsync(testing => testing.Id == testingId, cancellationToken))
                    throw new DocumentNotFoundException("Тестирование не найдено.");

                await context.TestingStudentResults
                    .Where(result => result.TestingId == testingId)
                    .ExecuteDeleteAsync(cancellationToken);

                context.TestingStudentResults.AddRange(results.Select(result => new TestingStudentResult
                {
                    TestingId = testingId,
                    StudentNumber = result.StudentNumber,
                    StudentName = result.StudentName.Trim(),
                    ResultValue = result.ResultValue.Trim(),
                    SourceSystem = resultsClient.SourceSystem,
                    RetrievedAt = DateTime.UtcNow
                }));
                await context.SaveChangesAsync(cancellationToken);
                return results.Count;
            },
            cancellationToken);
    }

    private static void ValidateResults(IReadOnlyList<ExternalTestingResultModel> results)
    {
        if (results.Any(result =>
                result.StudentNumber <= 0 ||
                string.IsNullOrWhiteSpace(result.StudentName) ||
                result.StudentName.Trim().Length > 255 ||
                string.IsNullOrWhiteSpace(result.ResultValue) ||
                result.ResultValue.Trim().Length > 100))
        {
            throw new DocumentValidationException("Источник вернул некорректные результаты тестирования.");
        }

        if (results.Select(result => result.StudentNumber).Distinct().Count() != results.Count)
            throw new DocumentValidationException("Источник вернул повторяющиеся номера студентов.");
    }
}
