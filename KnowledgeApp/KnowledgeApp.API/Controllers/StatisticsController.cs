using KnowledgeApp.Application.DTOs.Statistics;
using KnowledgeApp.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace KnowledgeApp.API.Controllers;

// No [Authorize]: identity/scope come from ICurrentUserProvider like other controllers.
public sealed class StatisticsController : DocumentControllerBase
{
    private readonly StatisticsService _statisticsService;

    public StatisticsController(StatisticsService statisticsService)
    {
        _statisticsService = statisticsService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(StatisticsFilterOptionsDto), StatusCodes.Status200OK)]
    public Task<IResult> GetFilters(CancellationToken cancellationToken) => Execute(async () =>
        Results.Json(await _statisticsService.GetFilters(cancellationToken)));

    [HttpGet]
    [ProducesResponseType(typeof(ReportSubmissionProgressDto), StatusCodes.Status200OK)]
    public Task<IResult> GetReportProgress(
        [FromQuery] int? semesterId,
        CancellationToken cancellationToken) => Execute(async () =>
        Results.Json(await _statisticsService.GetReportProgress(semesterId, cancellationToken)));

    [HttpGet]
    [ProducesResponseType(typeof(StatisticsSummaryDto), StatusCodes.Status200OK)]
    public Task<IResult> GetSummary(
        [FromQuery] int? semesterId,
        [FromQuery] int? facultyId,
        [FromQuery] int? departmentId,
        CancellationToken cancellationToken) => Execute(async () =>
        Results.Json(await _statisticsService.GetSummary(semesterId, facultyId, departmentId, cancellationToken)));

    [HttpGet]
    [ProducesResponseType(typeof(DepartmentStatisticsDetailsDto), StatusCodes.Status200OK)]
    public Task<IResult> GetDepartmentDetails(
        [FromQuery] int? semesterId,
        [FromQuery] int? departmentId,
        CancellationToken cancellationToken) => Execute(async () =>
        Results.Json(await _statisticsService.GetDepartmentDetails(semesterId, departmentId, cancellationToken)));
}