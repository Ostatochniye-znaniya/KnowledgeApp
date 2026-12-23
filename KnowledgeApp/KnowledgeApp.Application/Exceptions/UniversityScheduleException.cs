namespace KnowledgeApp.Application.Exceptions;

/// <summary>Расписание из личного кабинета получить не удалось (Admin API недоступен, нет токена, чужой формат).</summary>
public sealed class UniversityScheduleException : Exception
{
    public UniversityScheduleException(string message) : base(message) { }

    public UniversityScheduleException(string message, Exception innerException)
        : base(message, innerException) { }
}
