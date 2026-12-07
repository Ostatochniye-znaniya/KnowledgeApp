namespace KnowledgeApp.Infrastructure.Entities;

public sealed class AnalyticalReportDocument
{
    public int Id { get; set; }
    public int SemesterId { get; set; }
    public int? FacultyId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string FileKey { get; set; } = null!;
    public string FileName { get; set; } = null!;
    public int GroupCount { get; set; }
    public int StudentCount { get; set; }
    public string? AggregateDataJson { get; set; }
}
