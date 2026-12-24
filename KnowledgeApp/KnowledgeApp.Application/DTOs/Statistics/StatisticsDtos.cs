namespace KnowledgeApp.Application.DTOs.Statistics;

public sealed class StatisticsFilterOptionsDto
{
    public List<StatisticsSemesterOptionDto> Semesters { get; set; } = [];
}

public sealed class StatisticsSemesterOptionDto
{
    public int Id { get; set; }
    public string Label { get; set; } = string.Empty;
    public bool IsSpring { get; set; }
}

public sealed class StatisticsSummaryDto
{
    public int SemesterId { get; set; }
    public string SemesterLabel { get; set; } = string.Empty;
    public bool IsSpring { get; set; }
    public int? OrderId { get; set; }
    public bool RequiresPaperReports { get; set; }
    public List<FacultyStatisticsDto> Faculties { get; set; } = [];
}

public sealed class ReportSubmissionProgressDto
{
    public List<StatisticsSemesterOptionDto> Semesters { get; set; } = [];
    public int? CurrentSemesterId { get; set; }
    public string CurrentSemesterLabel { get; set; } = string.Empty;
    public int? SemesterId { get; set; }
    public string? SemesterLabel { get; set; }
    public int SelectedGroupCount { get; set; }
    public int ExpectedReports { get; set; }
    public int SubmittedReports { get; set; }
    public int SignedReports { get; set; }
}

public abstract class StatisticsCountsDto
{
    public int GroupCount { get; set; }
    public int ExpectedReports { get; set; }
    public int SubmittedReports { get; set; }
    public int EReportDone { get; set; }
    public int PReportDone { get; set; }
    public int EReportRemarks { get; set; }
    public int PReportRemarks { get; set; }
}

public sealed class FacultyStatisticsDto : StatisticsCountsDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<DepartmentStatisticsDto> Departments { get; set; } = [];
}

public sealed class DepartmentStatisticsDto : StatisticsCountsDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<StudyProgramStatisticsDto> StudyPrograms { get; set; } = [];
}

public sealed class StudyProgramStatisticsDto : StatisticsCountsDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public List<GroupStatisticsDto> Groups { get; set; } = [];
}

public sealed class GroupStatisticsDto : StatisticsCountsDto
{
    public int Id { get; set; }
    public string GroupNumber { get; set; } = string.Empty;
    public string EReportStatus { get; set; } = "pending";
    public string PReportStatus { get; set; } = "pending";
}

public sealed class DepartmentStatisticsDetailsDto
{
    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = string.Empty;
    public string FacultyCode { get; set; } = string.Empty;
    public int SemesterId { get; set; }
    public bool RequiresPaperReports { get; set; }
    public List<StudyProgramStatisticsDto> StudyPrograms { get; set; } = [];
}
