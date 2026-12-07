using KnowledgeApp.Domain.Planning;

namespace KnowledgeApp.Application.Services;

public sealed record ReportProgressProfile(int Id, int? FacultyId);

public static class ReportProgressCalculations
{
    public static int CalculateExpectedReports(
        IEnumerable<ReportProgressProfile> profiles,
        PlanningSemester semester)
    {
        var profileList = profiles
            .GroupBy(profile => profile.Id)
            .Select(group => group.First())
            .ToList();

        return profileList
            .GroupBy(profile => profile.FacultyId)
            .Sum(facultyProfiles =>
            {
                var facultyProfileIds = facultyProfiles.Select(profile => profile.Id).ToHashSet();
                var coursesPerProfile = semester.Part == 1 ? 5 : 4;
                return facultyProfileIds.Count * 2 * coursesPerProfile;
            });
    }
}
