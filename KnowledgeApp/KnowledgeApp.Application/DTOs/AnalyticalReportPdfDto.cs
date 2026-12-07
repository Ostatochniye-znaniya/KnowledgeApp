namespace KnowledgeApp.Application.DTOs;

public sealed class AnalyticalReportPdfDto
{
    public string Period { get; init; } = string.Empty;
    public string FacultyName { get; init; } = string.Empty;
    public DateTime GeneratedAt { get; init; }
    public IReadOnlyList<AnalyticalReportSectionDto> Sections { get; init; } = Array.Empty<AnalyticalReportSectionDto>();
    public string? OrderNumber { get; init; }
    public DateOnly? OrderDate { get; init; }
    public DateOnly? TestingStartDate { get; init; }
    public DateOnly? TestingEndDate { get; init; }
    public IReadOnlyList<AnalyticalReportFacultyNarrativeDto> FacultyNarratives { get; init; } =
        Array.Empty<AnalyticalReportFacultyNarrativeDto>();
    public IReadOnlyList<AnalyticalReportAppendixDocumentDto> AppendixDocuments { get; init; } =
        Array.Empty<AnalyticalReportAppendixDocumentDto>();
}

public sealed class AnalyticalReportFacultyNarrativeDto
{
    public string FacultyName { get; init; } = string.Empty;
    public IReadOnlyList<string> Paragraphs { get; init; } = Array.Empty<string>();
}

public sealed class AnalyticalReportAppendixDocumentDto
{
    public string Title { get; init; } = string.Empty;
    public byte[] Content { get; init; } = [];
}

public sealed class AnalyticalReportSectionDto
{
    public string FacultyName { get; init; } = string.Empty;
    public string StudyProgramCode { get; init; } = string.Empty;
    public string StudyProgramName { get; init; } = string.Empty;
    public string DepartmentName { get; init; } = string.Empty;
    public string TeacherName { get; init; } = string.Empty;
    public string GroupName { get; init; } = string.Empty;
    public string DisciplineName { get; init; } = string.Empty;
    public string AssessmentType { get; init; } = string.Empty;
    public IReadOnlyList<AnalyticalStudentResultDto> Students { get; init; } = Array.Empty<AnalyticalStudentResultDto>();
}

public sealed class AnalyticalStudentResultDto
{
    public int StudentNumber { get; init; }
    public string StudentName { get; init; } = string.Empty;
    public string? InterimAssessment { get; init; }
    public string? TestingResult { get; init; }
}
