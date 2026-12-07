using KnowledgeApp.Domain.Entities;
using KnowledgeApp.Infrastructure.Entities;
using KnowledgeApp.Infrastructure.Repositories;
using KnowledgeApp.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.IntegrationTests.Documents;

public sealed class ReportAssessmentPersistenceTests : IntegrationTestBase
{
    public ReportAssessmentPersistenceTests(KnowledgeAppFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task AttachFile_ReplacesParsedResultsAndAssessmentType()
    {
        const int reportId = 9876543;
        await using var db = Factory.CreateDbContext();
        db.Reports.Add(new Report { Id = reportId });
        await db.SaveChangesAsync();
        var repository = new ReportDocumentRepository(db);

        var firstUpload = await repository.AttachFile(
            reportId,
            "reports/9876543/first.docx",
            "first.docx",
            DateTime.UtcNow,
            [new InterimAssessmentResultModel(1, "Студент Студентов", "5")],
            "exam",
            CancellationToken.None);

        Assert.True(firstUpload.Replaced);
        Assert.Null(firstUpload.PreviousKey);
        Assert.Equal("exam", await db.Reports.Where(report => report.Id == reportId)
            .Select(report => report.AssessmentType).SingleAsync());
        Assert.Equal("5", await db.ReportAssessmentResults
            .Where(result => result.ReportId == reportId)
            .Select(result => result.AssessmentValue).SingleAsync());

        var replacement = await repository.AttachFile(
            reportId,
            "reports/9876543/second.docx",
            "second.docx",
            DateTime.UtcNow,
            [new InterimAssessmentResultModel(1, "Студент Студентов", "зачёт")],
            "credit",
            CancellationToken.None);

        Assert.True(replacement.Replaced);
        Assert.Equal("reports/9876543/first.docx", replacement.PreviousKey);
        Assert.Equal("credit", await db.Reports.Where(report => report.Id == reportId)
            .Select(report => report.AssessmentType).SingleAsync());
        Assert.Equal("зачёт", await db.ReportAssessmentResults
            .Where(result => result.ReportId == reportId)
            .Select(result => result.AssessmentValue).SingleAsync());
    }
}
