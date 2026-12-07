using System.ComponentModel.DataAnnotations;

namespace KnowledgeApp.API.Contracts;

/// <summary>Параметры формирования сводного аналитического отчёта.</summary>
public sealed record CreateAnalyticalReportRequest
{
    /// <summary>Идентификатор семестра, за который формируется отчёт.</summary>
    [Range(1, int.MaxValue)]
    public int SemesterId { get; init; }

    /// <summary>Факультет отчёта; null означает все факультеты.</summary>
    [Range(1, int.MaxValue)]
    public int? FacultyId { get; init; }
}
