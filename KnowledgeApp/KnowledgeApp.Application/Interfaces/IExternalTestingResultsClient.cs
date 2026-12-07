using KnowledgeApp.Domain.Entities;

namespace KnowledgeApp.Application.Interfaces;

public interface IExternalTestingResultsClient
{
    string SourceSystem { get; }

    Task<IReadOnlyList<ExternalTestingResultModel>> GetResultsAsync(
        int testingId,
        CancellationToken cancellationToken);
}
