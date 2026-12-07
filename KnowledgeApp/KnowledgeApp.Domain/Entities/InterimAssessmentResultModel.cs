namespace KnowledgeApp.Domain.Entities;

public sealed record InterimAssessmentResultModel(
    int StudentNumber,
    string StudentName,
    string AssessmentValue);
