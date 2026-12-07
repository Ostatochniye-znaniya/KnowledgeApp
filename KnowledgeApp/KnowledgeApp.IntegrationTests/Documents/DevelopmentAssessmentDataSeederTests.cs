using KnowledgeApp.API.Seeding;
using KnowledgeApp.Domain.Entities;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using KnowledgeApp.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.IntegrationTests.Documents;

public sealed class DevelopmentAssessmentDataSeederTests : IntegrationTestBase
{
    public DevelopmentAssessmentDataSeederTests(KnowledgeAppFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task SeedAsync_CreatesDemoGradesAndCanBeRerun()
    {
        await using var db = Factory.CreateDbContext();

        await DevelopmentAssessmentDataSeeder.SeedAsync(db, studentsPerGroup: 5);
        await DevelopmentAssessmentDataSeeder.SeedAsync(db, studentsPerGroup: 5);

        var testings = await db.Testings.AsNoTracking()
            .Where(testing => testing.Group != null &&
                              (testing.Group.GroupNumber == DevelopmentAssessmentDataSeeder.ExamGroupNumber ||
                               testing.Group.GroupNumber == DevelopmentAssessmentDataSeeder.CreditGroupNumber))
            .Select(testing => new
            {
                testing.Id,
                GroupNumber = testing.Group!.GroupNumber,
                ReportId = testing.ReportId!.Value,
                AssessmentType = testing.Report!.AssessmentType
            })
            .ToListAsync();

        Assert.Equal(2, testings.Count);
        Assert.Contains(testings, testing =>
            testing.GroupNumber == DevelopmentAssessmentDataSeeder.ExamGroupNumber &&
            testing.AssessmentType == "exam");
        Assert.Contains(testings, testing =>
            testing.GroupNumber == DevelopmentAssessmentDataSeeder.CreditGroupNumber &&
            testing.AssessmentType == "credit");

        Assert.Equal(10, await db.ReportAssessmentResults.CountAsync(result =>
            testings.Select(testing => testing.ReportId).Contains(result.ReportId)));
        Assert.Equal(10, await db.TestingStudentResults.CountAsync(result =>
            testings.Select(testing => testing.Id).Contains(result.TestingId) &&
            result.SourceSystem == "demo"));

        await DevelopmentAssessmentDataSeeder.SeedLargeDemoAsync(db);

        var largeDemoTestings = await db.Testings.AsNoTracking()
            .Where(testing => testing.Group!.StudyProgram!.CypherOfTheDirection!.StartsWith(
                DevelopmentAssessmentDataSeeder.DemoProgramCode))
            .Select(testing => new
            {
                testing.Id,
                testing.GroupId,
                ReportId = testing.ReportId!.Value
            })
            .ToListAsync();

        Assert.Equal(200, largeDemoTestings.Count);
        Assert.Equal(100, largeDemoTestings.Select(testing => testing.GroupId).Distinct().Count());
        Assert.Equal(2000, await db.ReportAssessmentResults.CountAsync(result =>
            largeDemoTestings.Select(testing => testing.ReportId).Contains(result.ReportId)));
        Assert.Equal(2000, await db.TestingStudentResults.CountAsync(result =>
            largeDemoTestings.Select(testing => testing.Id).Contains(result.TestingId) &&
            result.SourceSystem == "demo"));
    }
}
