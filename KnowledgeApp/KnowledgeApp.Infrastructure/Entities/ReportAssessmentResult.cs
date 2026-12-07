namespace KnowledgeApp.Infrastructure.Entities;

public class ReportAssessmentResult
{
    public int ReportId { get; set; }
    public int StudentNumber { get; set; }
    public string StudentName { get; set; } = null!;
    public string AssessmentValue { get; set; } = null!;

    public virtual Report Report { get; set; } = null!;
}
