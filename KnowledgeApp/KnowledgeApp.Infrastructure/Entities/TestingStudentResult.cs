namespace KnowledgeApp.Infrastructure.Entities;

public class TestingStudentResult
{
    public int TestingId { get; set; }
    public int StudentNumber { get; set; }
    public string StudentName { get; set; } = null!;
    public string ResultValue { get; set; } = null!;
    public string SourceSystem { get; set; } = null!;
    public DateTime RetrievedAt { get; set; }

    public virtual Testing Testing { get; set; } = null!;
}
