using KnowledgeApp.Application.Services;
using KnowledgeApp.Domain.Planning;

namespace KnowledgeApp.UnitTests.Services;

public class ReportProgressCalculationsTests
{
    [Fact]
    public void CalculateExpectedReports_UsesFiveCoursesPerProfileInSpringAndDeduplicatesProfiles()
    {
        var profiles = new[]
        {
            new ReportProgressProfile(1, 10),
            new ReportProgressProfile(2, 10),
            new ReportProgressProfile(3, 20),
            new ReportProgressProfile(1, 10)
        };

        var expected = ReportProgressCalculations.CalculateExpectedReports(
            profiles, new PlanningSemester(1, 2026, 1));

        Assert.Equal(30, expected);
    }

    [Fact]
    public void CalculateExpectedReports_DoesNotAddCourseBonusesInAutumn()
    {
        var profiles = new[]
        {
            new ReportProgressProfile(1, 10),
            new ReportProgressProfile(2, 10)
        };

        var expected = ReportProgressCalculations.CalculateExpectedReports(
            profiles, new PlanningSemester(2, 2026, 2));

        Assert.Equal(16, expected);
    }
}
