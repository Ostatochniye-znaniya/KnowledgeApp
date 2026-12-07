namespace KnowledgeApp.Application.Services;

public static class AcademicPeriod
{
    public static DateOnly MoscowToday()
    {
        var moscowNow = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Europe/Moscow");
        return DateOnly.FromDateTime(moscowNow.DateTime);
    }

    public static (int SemesterPart, int AcademicYearStart) GetCurrentPeriod(DateOnly date)
    {
        var semesterPart = date.Month is >= 2 and <= 7 ? 1 : 2;
        var academicYearStart = date.Month >= 8 ? date.Year : date.Year - 1;
        return (semesterPart, academicYearStart);
    }

    public static bool IsCurrentSemester(
        int semesterYear,
        int semesterPart,
        int yearPart,
        DateOnly date)
    {
        var currentPeriod = GetCurrentPeriod(date);
        var currentAcademicYear = $"{currentPeriod.AcademicYearStart}/{currentPeriod.AcademicYearStart + 1}";
        return semesterPart == currentPeriod.SemesterPart &&
            FormatAcademicYear(semesterYear, semesterPart, yearPart) == currentAcademicYear;
    }

    public static string FormatCurrentSemesterLabel(DateOnly date)
    {
        var (semesterPart, academicYearStart) = GetCurrentPeriod(date);
        var season = semesterPart == 1 ? "весенний" : "осенний";
        return $"Текущий — {season} семестр {academicYearStart}/{academicYearStart + 1} учебного года";
    }

    public static string? FormatAcademicYear(int? semesterYear, int? semesterPart, int? yearPart)
    {
        if (semesterYear is not > 0) return null;

        var isSpring = yearPart == 2 || ((yearPart is null or 0) && semesterPart == 1);
        var startYear = isSpring ? semesterYear.Value - 1 : semesterYear.Value;
        return $"{startYear}/{startYear + 1}";
    }

    public static string FormatSemester(int semesterYear, int semesterPart) =>
        $"{semesterYear}, {(semesterPart == 1 ? "весенний" : "осенний")} семестр";
}
