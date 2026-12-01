namespace KnowledgeApp.Application.Exceptions;

public sealed class StudentDirectoryException : Exception
{
    public StudentDirectoryException(string message) : base(message) { }

    public StudentDirectoryException(string message, Exception innerException)
        : base(message, innerException) { }
}
