namespace KnowledgeApp.Domain.Entities;

public sealed record ExternalTestingResultModel(
    int StudentNumber,
    string StudentName,
    string ResultValue);
