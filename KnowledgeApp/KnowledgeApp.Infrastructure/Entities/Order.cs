namespace KnowledgeApp.Infrastructure.Entities;

public class Order
{
    public int Id { get; set; }

    public string? Number { get; set; }
    // Идентификатор операции защищает создание от повторов транзакции после сбоя соединения.
    public string? CreationToken { get; set; }

    public string Name { get; set; } = null!;

    public string Status { get; set; } = "issued";

    public DateOnly? OrderDate { get; set; }

    public int SemesterId { get; set; }

    // Retained for historical orders; new orders are not associated with a group.
    public int? GroupId { get; set; }

    public string EducationControlDepartmentHead { get; set; } = null!;

    public string EducationalMethodicalCenterHead { get; set; } = null!;

    public DateOnly InspectionSummaryDeadline { get; set; }

    public DateOnly SurveySummaryDeadline { get; set; }

    public bool RequiresPaperReports { get; set; } = true;
    public DateOnly? PaperReportDeadline { get; set; }

    public DateOnly ElectronicReportDeadline { get; set; }

    public DateOnly TestingStartDate { get; set; }

    public DateOnly TestingEndDate { get; set; }

    public DateOnly? SurveyStartDate { get; set; }

    public DateOnly? SurveyEndDate { get; set; }

    public DateOnly? PreparationStartDate { get; set; }

    public DateOnly? PreparationEndDate { get; set; }

    public DateOnly? ResultsProcessingStartDate { get; set; }

    public DateOnly? TestingStageStartDate { get; set; }
    public DateOnly? TestingStageEndDate { get; set; }
    public DateOnly? OnlineSeminarDate { get; set; }

    public string FileKey { get; set; } = null!;

    public long FileSize { get; set; }

    public DateTime CreatedAt { get; set; }

    public int? CreatedByUserId { get; set; }

    public virtual Semester? Semester { get; set; }

    public virtual StudyGroup? Group { get; set; }
}
