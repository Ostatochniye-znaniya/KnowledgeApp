using KnowledgeApp.Application.Services;
using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Infrastructure.Entities;

namespace KnowledgeApp.UnitTests.Services;

public class StatisticsCalculationsTests
{
    [Theory]
    [InlineData("Факультет информационных технологий", "ФИТ")]
    [InlineData("ИиИТ", "ИИИТ")]
    [InlineData("", "—")]
    [InlineData("   ", "—")]
    public void ShortCode_BuildsAbbreviation(string name, string expected)
    {
        Assert.Equal(expected, StatisticsCalculations.ShortCode(name));
    }

    [Fact]
    public void MapElectronicStatus_UsesReportFlags()
    {
        Assert.Equal("pending", StatisticsCalculations.MapElectronicStatus(null));
        Assert.Equal("done", StatisticsCalculations.MapElectronicStatus(new Report
        {
            DoneInElectronicForm = true,
            Status = DocumentStatus.Pending
        }));
        Assert.Equal("done", StatisticsCalculations.MapElectronicStatus(new Report
        {
            Status = DocumentStatus.Signed
        }));
        Assert.Equal("remarks", StatisticsCalculations.MapElectronicStatus(new Report
        {
            Status = DocumentStatus.Rejected
        }));
    }

    [Fact]
    public void MapPaperStatus_UsesPaperFlagAndRejection()
    {
        Assert.Equal("pending", StatisticsCalculations.MapPaperStatus(null));
        Assert.Equal("done", StatisticsCalculations.MapPaperStatus(new Report { DoneInPaperForm = true }));
        Assert.Equal("remarks", StatisticsCalculations.MapPaperStatus(new Report
        {
            DoneInPaperForm = false,
            Status = DocumentStatus.Rejected
        }));
        Assert.Equal("pending", StatisticsCalculations.MapPaperStatus(new Report
        {
            DoneInPaperForm = false,
            Status = DocumentStatus.Pending
        }));
    }

    [Fact]
    public void GroupStatuses_WithoutTestings_RemainsPending()
    {
        Assert.Equal(("pending", "pending"), StatisticsCalculations.GroupStatuses([]));
    }

    [Fact]
    public void GroupStatuses_RequiresEveryTestingForEachForm()
    {
        var complete = new Report { Status = DocumentStatus.Signed, DoneInPaperForm = true };
        Assert.Equal(("done", "done"), StatisticsCalculations.GroupStatuses([complete, complete]));
        Assert.Equal(("pending", "pending"), StatisticsCalculations.GroupStatuses([complete, null]));
        Assert.Equal(("done", "pending"), StatisticsCalculations.GroupStatuses(
            [complete, new Report { DoneInElectronicForm = true }]));
    }

    [Fact]
    public void GroupStatuses_RejectionWinsOverPendingWithoutRequiringReviewComment()
    {
        var rejected = new Report { Status = DocumentStatus.Rejected };
        Assert.Equal(("remarks", "remarks"), StatisticsCalculations.GroupStatuses([null, rejected]));
        rejected.DoneInElectronicForm = true;
        Assert.Equal(("remarks", "remarks"), StatisticsCalculations.GroupStatuses([rejected]));
        rejected.DoneInPaperForm = true;
        Assert.Equal(("remarks", "done"), StatisticsCalculations.GroupStatuses([rejected]));
    }
}
