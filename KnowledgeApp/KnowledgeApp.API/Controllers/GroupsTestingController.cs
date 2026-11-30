using KnowledgeApp.API.Auth;
using KnowledgeApp.Application.DTOs.GroupsTesting;
using KnowledgeApp.Application.Services;
using KnowledgeApp.Domain.Planning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.API.Controllers;

public sealed class GroupsTestingController(GroupsTestingService service, ILogger<GroupsTestingController> logger)
    : BaseController
{
    [HttpPost("/autoFillPlannedTestings")]
    public Task<IResult> AutoFillPlannedTestings(CancellationToken ct) =>
        Execute(async () => Results.Ok(await service.AutoFill(ct)));

    [HttpGet("/getGroupsTesting")]
    public Task<IResult> GetGroupsTesting([FromQuery] int? facultyId,
        [FromQuery] string? cypherOfTheDirection, CancellationToken ct) => Execute(async () =>
    {
        var result = await service.Get(facultyId, cypherOfTheDirection, ct);
        return result is null ? Results.NoContent() : Results.Ok(result);
    });

    [HttpPatch("/updateGroupsTesting")]
    public Task<IResult> UpdateGroupsTesting([FromBody] UpdateGroupsTestingRequest? request, CancellationToken ct) =>
        Execute(async () => Results.Ok(await service.Update(request, ct)));

    [HttpGet("/groupsTesting/history/template")]
    public IResult HistoryTemplate() => Results.File(TestingHistoryWorkbook.CreateTemplate(),
        TestingHistoryWorkbook.ContentType, "пример-истории-тестирований.xlsx");

    [HttpPost("/groupsTesting/history")]
    [RequestSizeLimit(TestingHistoryWorkbook.MaxFileBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = TestingHistoryWorkbook.MaxFileBytes)]
    public Task<IResult> ImportHistory([FromForm] IFormFile? file,
        [FromServices] TestingHistoryImportAccess access, CancellationToken ct) => Execute(async () =>
    {
        if (!await access.IsAllowed(HttpContext, ct))
            return Results.Json(new { error = "Историю тестирований может загрузить ЛПР. Проверьте вход и роль." },
                statusCode: StatusCodes.Status403Forbidden);
        if (file is null || file.Length == 0 || file.Length > TestingHistoryWorkbook.MaxFileBytes
            || !Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest(new { error = "Выберите файл .xlsx размером до 5 МБ." });

        using var input = new MemoryStream((int)file.Length);
        await file.CopyToAsync(input, ct);
        input.Position = 0;
        return Results.Ok(await service.ImportHistory(input, ct));
    });

    private async Task<IResult> Execute(Func<Task<IResult>> action)
    {
        Response.Headers.CacheControl = "no-store";
        try { return await action(); }
        catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
        catch (PlanningRuleException e) { return Results.Conflict(new { error = e.Message }); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "План изменён другим пользователем. Обновите список." }); }
        catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            logger.LogError(e, "Ошибка планирования тестирований {Path}", Request.Path);
            return Results.Problem("Не удалось обработать план тестирований. Проверьте миграции и журнал сервера.");
        }
    }
}
