using KnowledgeApp.Application.Interfaces;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.Application.Services;

public sealed class DevelopmentStudentDirectoryClient(
    IOptions<DevelopmentStudentDirectoryOptions> options) : IStudentDirectoryClient
{
    private readonly IReadOnlyList<string> _studentNames = GetStudentNames(options.Value);

    public Task<IReadOnlyList<string>> GetStudentNamesAsync(
        string groupName,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(groupName))
            throw new ArgumentException("Укажите название учебной группы.", nameof(groupName));

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_studentNames);
    }

    private static IReadOnlyList<string> GetStudentNames(DevelopmentStudentDirectoryOptions options)
    {
        var names = options.Students
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .ToArray();

        if (names.Length == 0)
            throw new InvalidOperationException(
                "Для DevelopmentStudentDirectory нужно указать хотя бы одного тестового студента.");

        return Array.AsReadOnly(names);
    }
}
