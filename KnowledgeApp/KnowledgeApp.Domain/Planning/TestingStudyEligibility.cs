using System.Text.RegularExpressions;

namespace KnowledgeApp.Domain.Planning;

public static partial class TestingStudyEligibility
{
    public const string Bachelor = "bachelor";
    public const string Specialist = "specialist";
    public const string Master = "master";

    public static int? CourseAt(string groupNumber, PlanningSemester semester)
    {
        var match = GroupNumberPattern().Match(groupNumber.Trim());
        if (!match.Success) return null;
        var admissionYear = 2000 + int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var academicYear = semester.Year - (semester.Part == 1 ? 1 : 0);
        var course = academicYear - admissionYear + 1;
        return course > 0 ? course : null;
    }

    public static bool Allows(string? educationLevel, int? course, int semesterPart)
    {
        return educationLevel switch
        {
            Bachelor => course is >= 2 and <= 3 || course == 1 && semesterPart == 1,
            Specialist => course is >= 2 and <= 4 || course == 1 && semesterPart == 1,
            Master => course == 1,
            _ => false
        };
    }

    [GeneratedRegex(@"^([0-9]{2})[0-9]-[0-9]{3,4}$", RegexOptions.CultureInvariant)]
    private static partial Regex GroupNumberPattern();
}
