using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Domain.Entities;

namespace KnowledgeApp.Application.Services;

public sealed class UnavailableExternalTestingResultsClient : IExternalTestingResultsClient
{
    public string SourceSystem => "unconfigured";

    public Task<IReadOnlyList<ExternalTestingResultModel>> GetResultsAsync(
        int testingId,
        CancellationToken cancellationToken) =>
        Task.FromException<IReadOnlyList<ExternalTestingResultModel>>(
            new NotSupportedException(
                "Источник результатов тестирования не настроен. Подключите API системы-источника, например 1С."));
}
