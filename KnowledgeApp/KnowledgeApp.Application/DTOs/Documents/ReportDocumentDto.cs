namespace KnowledgeApp.Application.DTOs.Documents;

public class ReportDocumentDto
{
    public int Id { get; set; }

    public string? AcademicYear { get; set; }

    public string? StudyProgramCode { get; set; }

    public string? GroupNumber { get; set; }
    public string? DisciplineName { get; set; }
    public string? TeacherName { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentName { get; set; }

    public string Status { get; set; } = string.Empty;

    public string StatusLabel { get; set; } = string.Empty;

    public string? FileName { get; set; }
    public string? AssessmentType { get; set; }
    // Меняется с каждой загрузкой, чтобы не принять заменённый во время проверки файл.
    public string FileVersion { get; set; } = string.Empty;
    public DateTime? UploadedAt { get; set; }
    public string? ReviewComment { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string PaperStatus { get; set; } = string.Empty;
    public string PaperStatusLabel { get; set; } = string.Empty;
    public bool? DoneInPaperForm { get; set; }
    public bool? DoneInElectronicForm { get; set; }
    public bool? AllDone { get; set; }
}
