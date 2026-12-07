using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Application.Services;
using KnowledgeApp.API.Seeding;
using KnowledgeApp.Domain.Entities;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.IntegrationTests.Documents;

public sealed class TestingResultsImportServiceTests : IntegrationTestBase
{
    public TestingResultsImportServiceTests(KnowledgeAppFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task ImportAsync_ReplacesDemoRowsWithExternalResults()
    {
        await using var db = Factory.CreateDbContext();
        await DevelopmentAssessmentDataSeeder.SeedAsync(db);
        var testingId = await db.Testings
            .Where(testing => testing.Group!.GroupNumber == DevelopmentAssessmentDataSeeder.ExamGroupNumber)
            .Select(testing => testing.Id)
            .SingleAsync();
        var source = new FakeTestingResultsClient(
            "1c",
            [
                new ExternalTestingResultModel(1, "Студент 1С-01", "89"),
                new ExternalTestingResultModel(2, "Студент 1С-02", "74")
            ]);
        var service = new TestingResultsImportService(db, source);

        Assert.Equal(2, await service.ImportAsync(testingId, CancellationToken.None));

        source.Results = [new ExternalTestingResultModel(1, "Студент 1С-01", "95")];
        Assert.Equal(1, await service.ImportAsync(testingId, CancellationToken.None));

        var imported = await db.TestingStudentResults.AsNoTracking()
            .Where(result => result.TestingId == testingId && result.SourceSystem == "1c")
            .ToListAsync();
        Assert.Single(imported);
        Assert.Equal("95", imported[0].ResultValue);
        Assert.Equal(1, await db.TestingStudentResults.CountAsync(result =>
            result.TestingId == testingId && result.SourceSystem == "1c"));
    }

    private sealed class FakeTestingResultsClient(
        string sourceSystem,
        IReadOnlyList<ExternalTestingResultModel> results) : IExternalTestingResultsClient
    {
        public string SourceSystem { get; } = sourceSystem;
        public IReadOnlyList<ExternalTestingResultModel> Results { get; set; } = results;

        public Task<IReadOnlyList<ExternalTestingResultModel>> GetResultsAsync(
            int testingId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Results);
    }
}
