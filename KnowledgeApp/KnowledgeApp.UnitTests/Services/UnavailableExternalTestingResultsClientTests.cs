using KnowledgeApp.Application.Services;

namespace KnowledgeApp.UnitTests.Services;

public sealed class UnavailableExternalTestingResultsClientTests
{
    [Fact]
    public async Task GetResultsAsync_ExplainsThatExternalSourceIsNotConfigured()
    {
        var client = new UnavailableExternalTestingResultsClient();

        var exception = await Assert.ThrowsAsync<NotSupportedException>(() =>
            client.GetResultsAsync(1, CancellationToken.None));

        Assert.Contains("не настроен", exception.Message);
        Assert.Equal("unconfigured", client.SourceSystem);
    }
}
