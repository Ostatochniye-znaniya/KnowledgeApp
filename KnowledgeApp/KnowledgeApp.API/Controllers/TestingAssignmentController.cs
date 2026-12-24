using KnowledgeApp.API.Contracts;
using KnowledgeApp.Application.Services;
using KnowledgeApp.Application.Services.UniversitySchedule;
using Microsoft.AspNetCore.Mvc;

namespace KnowledgeApp.API.Controllers;

[ApiController]
public sealed class TestingAssignmentController : DocumentControllerBase
{
    private readonly TestingAssignmentService _assignmentService;
    private readonly TestingAvailabilityService _availabilityService;

    public TestingAssignmentController(
        TestingAssignmentService assignmentService,
        TestingAvailabilityService availabilityService)
    {
        _assignmentService = assignmentService;
        _availabilityService = availabilityService;
    }

    /// <summary>
    /// Период тестирования по приказу и занятость выбранных преподавателей (расписание личного кабинета
    /// и проверки в системе) для календаря рекомендации: ?teacherIds=1&amp;teacherIds=2.
    /// </summary>
    [HttpGet("~/Testing/{testingId:int}/availability")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IResult> GetAvailability(
        int testingId,
        [FromQuery] int[]? teacherIds,
        CancellationToken cancellationToken) =>
        Execute(async () => Results.Json(await _availabilityService.ForDepartment(
            testingId, teacherIds ?? [], cancellationToken)));

    /// <summary>Возвращает период проверки и статусы назначенных преподавателей.</summary>
    [HttpGet("~/Testing/{testingId:int}/teacher-assignments")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IResult> GetAssignments(int testingId, CancellationToken cancellationToken) =>
        Execute(async () => Results.Json(
            await _assignmentService.GetAssignments(testingId, cancellationToken)));

    /// <summary>Возвращает преподавателей, привязанных к дисциплине тестирования.</summary>
    [HttpGet("~/Testing/{testingId:int}/available-teachers")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IResult> GetAvailableTeachers(int testingId, CancellationToken cancellationToken) =>
        Execute(async () => Results.Json(
            await _assignmentService.GetAvailableTeachers(testingId, cancellationToken)));

    /// <summary>
    /// Проверки для страницы «Выбор преподавателей» кафедры текущего пользователя:
    /// свои группы и заявки от кафедр других факультетов.
    /// </summary>
    [HttpGet("~/Testing/department-testings")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IResult> GetDepartmentTestings(CancellationToken cancellationToken) =>
        Execute(async () => Results.Json(
            await _assignmentService.GetDepartmentTestings(cancellationToken)));

    /// <summary>Отправляет заявку кафедре другого факультета, за которой закреплена дисциплина.</summary>
    [HttpPost("~/Testing/{testingId:int}/external-request")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IResult> SendExternalRequest(int testingId, CancellationToken cancellationToken) =>
        Execute(async () => Results.Json(new
        {
            externalRequestSentAt = await _assignmentService.SendExternalRequest(testingId, cancellationToken)
        }));

    /// <summary>Возвращает сетку пар и время начала и окончания каждой пары.</summary>
    [HttpGet("~/Testing/pair-slots")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IResult GetPairSlots() => Results.Json(_assignmentService.GetPairSlots());

    /// <summary>Задаёт рекомендуемые дату и пару и заменяет список назначенных преподавателей.</summary>
    [HttpPut("~/Testing/{testingId:int}/teacher-assignments")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IResult> UpdateAssignments(
        int testingId,
        [FromBody] UpdateTestingAssignmentsRequest request,
        CancellationToken cancellationToken) =>
        Execute(async () => Results.Json(await _assignmentService.UpdateAssignments(
            testingId,
            request.TeacherIds,
            request.RecommendedDate,
            request.RecommendedPair,
            cancellationToken)));

    /// <summary>Возвращает уведомления по проверкам кафедры.</summary>
    [HttpGet("~/Testing/department-notifications")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public Task<IResult> GetDepartmentNotifications(
        [FromQuery] bool unreadOnly,
        CancellationToken cancellationToken) =>
        Execute(async () => Results.Json(
            await _assignmentService.GetDepartmentNotifications(unreadOnly, cancellationToken)));

    /// <summary>Отмечает уведомление кафедры как прочитанное.</summary>
    [HttpPut("~/Testing/department-notifications/{notificationId:int}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IResult> MarkDepartmentNotificationRead(
        int notificationId,
        CancellationToken cancellationToken) =>
        Execute(async () =>
        {
            await _assignmentService.MarkDepartmentNotificationRead(notificationId, cancellationToken);
            return Results.NoContent();
        });
}
