namespace KnowledgeApp.Application.DTOs.Documents;

public sealed record AnalyticalReportDocumentDto(
    int Id,
    int SemesterId,
    int? FacultyId,
    string FacultyName,
    string Period,
    DateTimeOffset CreatedAt,
    string FileName,
    int GroupCount,
    int StudentCount,
    bool IsImportedSource);

public sealed class AnalyticalReportFilterOptionsDto
{
    public List<FilterOptionDto> Semesters { get; init; } = [];
    public int? CurrentSemesterId { get; init; }
    public string CurrentSemesterLabel { get; init; } = string.Empty;
}
