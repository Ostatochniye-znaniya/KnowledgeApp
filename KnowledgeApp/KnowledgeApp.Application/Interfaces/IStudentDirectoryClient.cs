namespace KnowledgeApp.Application.Interfaces;

public interface IStudentDirectoryClient
{
    Task<IReadOnlyList<string>> GetStudentNamesAsync(string groupName, CancellationToken cancellationToken);
}
