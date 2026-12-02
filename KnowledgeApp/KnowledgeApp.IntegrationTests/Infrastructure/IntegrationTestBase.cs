namespace KnowledgeApp.IntegrationTests.Infrastructure;

/// <summary>
/// Базовый класс интеграционного теста: перед каждым тестом очищает БД,
/// наполняет справочники и логинится через auth/me (cookie current_user).
/// </summary>
[Collection(IntegrationCollection.Name)]
public abstract class IntegrationTestBase : IAsyncLifetime
{
    protected IntegrationTestBase(KnowledgeAppFactory factory)
    {
        Factory = factory;
        Client = factory.CreateApiClient();
    }

    protected KnowledgeAppFactory Factory { get; }

    protected HttpClient Client { get; }

    public virtual async Task InitializeAsync()
    {
        await Factory.ResetDatabaseAsync();
        await using var db = Factory.CreateDbContext();
        await TestSeed.SeedReferenceDataAsync(db);
        // Сервисы (Schedule/Report/GroupDiscipline/…) берут FacultyId/DepartmentId из cookie.
        // Без auth/me новые тесты снова ловят 403 — логинимся так же, как фронт в MOCK.
        await KnowledgeAppFactory.AuthenticateAsAsync(Client);
    }

    /// <summary>Сменить MOCK-роль и обновить current_user cookie.</summary>
    protected Task AuthenticateAsAsync(string role) =>
        KnowledgeAppFactory.AuthenticateAsAsync(Client, role);

    public virtual Task DisposeAsync()
    {
        Client.Dispose();
        return Task.CompletedTask;
    }
}
