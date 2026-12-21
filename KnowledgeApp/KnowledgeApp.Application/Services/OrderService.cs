using KnowledgeApp.Application.DTOs.Documents;
using KnowledgeApp.Application.DTOs.Orders;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Domain.Entities;
using KnowledgeApp.Domain.Planning;
using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Infrastructure.Repositories;
using KnowledgeApp.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace KnowledgeApp.Application.Services;

public class OrderService
{
    private const int MaxPersonNameLength = 200;

    private readonly OrderRepository _repository;
    private readonly GroupsTestingService _planning;
    private readonly OrderDocxGenerator _docxGenerator;
    private readonly IFileStorage _storage;
    private readonly ICurrentUserProvider _currentUser;
    private readonly ILogger<OrderService> _logger;

    public OrderService(OrderRepository repository, OrderDocxGenerator docxGenerator, IFileStorage storage,
        ICurrentUserProvider currentUser, ILogger<OrderService> logger, GroupsTestingService planning)
    {
        _repository = repository;
        _planning = planning;
        _docxGenerator = docxGenerator;
        _storage = storage;
        _currentUser = currentUser;
        _logger = logger;
    }

    private async Task<OrderModel> ReadFields(CreateOrderDto? request)
    {
        if (request == null)
            throw new DocumentValidationException("Данные приказа не переданы");

        if (request.Status is not null && request.Status != OrderStatuses.Draft)
            throw new DocumentValidationException("Статус приказа определяется автоматически.");

        var order = new OrderModel
        {
            Number = null,
            Name = OrderPdfGenerator.OrderName,
            Status = OrderStatuses.Draft,
            EducationControlDepartmentHead = RequireText(request.EducationControlDepartmentHead,
                "ФИО начальника отдела контроля образовательного процесса", MaxPersonNameLength),
            EducationalMethodicalCenterHead = RequireText(request.EducationalMethodicalCenterHead,
                "ФИО начальника центра по учебно-методической работе", MaxPersonNameLength),
            InspectionSummaryDeadline = RequireDate(request.InspectionSummaryDeadline,
                "Срок сводного отчёта по проверке"),
            SurveySummaryDeadline = RequireDate(request.SurveySummaryDeadline,
                "Срок сводного отчёта по анкетированию"),
            RequiresPaperReports = request.RequiresPaperReports,
            PaperReportDeadline = request.RequiresPaperReports
                ? RequireDate(request.PaperReportDeadline, "Срок сдачи бумажных отчётов") : null,
            ElectronicReportDeadline = RequireDate(request.ElectronicReportDeadline, "Срок сдачи электронных отчётов"),
            TestingStartDate = RequireDate(request.TestingStartDate, "Начало тестирования"),
            TestingEndDate = RequireDate(request.TestingEndDate, "Конец тестирования"),
            SurveyStartDate = RequireDate(request.SurveyStartDate, "Начало анкетирования"),
            SurveyEndDate = RequireDate(request.SurveyEndDate, "Окончание анкетирования"),
            PreparationStartDate = RequireDate(request.PreparationStartDate, "Начало подготовительного этапа"),
            PreparationEndDate = RequireDate(request.PreparationEndDate, "Окончание подготовительного этапа"),
            ResultsProcessingStartDate = RequireDate(
                request.ResultsProcessingStartDate, "Начало этапа обработки результатов"),
            TestingStageStartDate = RequireDate(request.TestingStageStartDate, "Начало второго этапа"),
            TestingStageEndDate = RequireDate(request.TestingStageEndDate, "Окончание второго этапа"),
            OnlineSeminarDate = RequireDate(request.OnlineSeminarDate, "Обучающий онлайн-семинар")
        };

        OrderDates.Validate(order);

        if (request.SemesterId == null)
            throw new DocumentValidationException("Семестр не указан");
        var semester = await _repository.GetSemester(request.SemesterId.Value)
            ?? throw new DocumentValidationException("Указанный семестр не существует");

        order.SemesterId = semester.Id;
        order.SemesterYear = semester.SemesterYear;
        order.SemesterPart = semester.SemesterPart;

        return order;
    }

    public async Task<int> Create(CreateOrderDto? request, CancellationToken cancellationToken)
    {
        var order = await ReadFields(request);
        var token = Guid.NewGuid().ToString("N");
        var uploaded = new HashSet<string>();
        try
        {
            var id = await _repository.Write(async () =>
            {
                // Проверка токена также покрывает повтор после неопределённого результата COMMIT.
                var existing = await _repository.FindCreation(token);
                if (existing.HasValue) return existing.Value;
                await GenerateFile(order, uploaded, cancellationToken);
                return await _repository.Create(order, DateTime.UtcNow, _currentUser.UserId, token);
            }, cancellationToken);
            await CleanupUnreferenced(uploaded);
            return id;
        }
        catch
        {
            await CleanupUnreferenced(uploaded);
            throw;
        }
    }

    public Task<OrderDetailsDto> StartProject(int id, string version, CancellationToken ct) =>
        Change(id, version, null, ct);

    public Task<OrderDetailsDto> Update(int id, UpdateOrderDto changes, CancellationToken ct) =>
        Change(id, changes.Version, changes, ct);

    // Ключ файла меняется при каждом сохранении. Клиенту отдаём только его отпечаток.
    private static string Version(string key) => Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)));

    private async Task<OrderDetailsDto> Change(int id, string version, UpdateOrderDto? changes, CancellationToken ct)
    {
        var uploaded = new HashSet<string>();
        string? oldKey = null;
        try
        {
            await _repository.Write(async () =>
            {
                var entity = await _repository.LockOrder(id, ct)
                    ?? throw new DocumentNotFoundException("Приказ не найден");
                // Обработка повтора после успешного COMMIT и потери ответа.
                if (uploaded.Contains(entity.FileKey)) return true;
                if (changes is null && entity.Status == OrderStatuses.Project) return true;
                if (entity.Status == OrderStatuses.Issued)
                    throw new DocumentConflictException("Утверждённый приказ нельзя изменить.");
                if (version != Version(entity.FileKey))
                    throw new DocumentConflictException("Приказ уже изменён. Откройте его заново.");

                OrderModel model;
                if (changes is null)
                {
                    model = await _repository.GetDetails(id, ct)
                        ?? throw new DocumentNotFoundException("Приказ не найден");
                    OrderDates.Validate(model);
                    model.Status = OrderStatuses.Project;
                    model.Number = null;
                    model.OrderDate = null;
                    try
                    {
                        await _planning.StartForOrder(model.SemesterId, ct);
                    }
                    catch (PlanningRuleException e)
                    {
                        throw new DocumentConflictException(e.Message);
                    }
                }
                else
                {
                    model = await ReadFields(changes);
                    if (entity.Status == OrderStatuses.Project)
                    {
                        if (entity.SemesterId != model.SemesterId)
                            throw new DocumentConflictException("После запуска подбора семестр изменить нельзя.");
                        model.Number = string.IsNullOrWhiteSpace(changes.Number) ? null
                            : RequireText(changes.Number, "Регистрационный номер", 50);
                        if (changes.OrderDate == DateOnly.MinValue)
                            throw new DocumentValidationException("Проверьте дату регистрации.");
                        model.OrderDate = changes.OrderDate;
                        model.Status = model.Number != null && model.OrderDate.HasValue
                            ? OrderStatuses.Issued : OrderStatuses.Project;
                    }
                    else if (!string.IsNullOrWhiteSpace(changes.Number) || changes.OrderDate.HasValue)
                        throw new DocumentValidationException("Регистрация доступна после перевода в проект.");
                }
                await GenerateFile(model, uploaded, ct);
                if (entity.FileKey.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
                    oldKey = entity.FileKey;
                OrderRepository.Apply(entity, model);
                try
                {
                    await _repository.Save(ct);
                }
                catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
                    when (ex.InnerException is MySqlConnector.MySqlException { Number: 1062 })
                {
                    throw new DocumentConflictException("Приказ с таким номером уже существует.");
                }
                return true;
            }, ct);
        }
        finally
        {
            if (oldKey is not null) uploaded.Add(oldKey);
            await CleanupUnreferenced(uploaded);
        }
        return await GetDetails(id, ct);
    }

    private async Task GenerateFile(OrderModel order, ISet<string> uploaded, CancellationToken ct)
    {
        order.FileKey = $"orders/{Guid.NewGuid():N}.docx";
        try
        {
            var docx = _docxGenerator.Generate(order);
            order.FileSize = docx.Length;
            uploaded.Add(order.FileKey);
            using var content = new MemoryStream(docx);
            await _storage.SaveAsync(order.FileKey, content, OrderDocxGenerator.ContentType, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new DocumentGenerationException("Не удалось сформировать файл приказа", e);
        }
    }

    private async Task CleanupUnreferenced(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            try
            {
                if (!await _repository.IsFileReferenced(key)) await DeleteQuietly(key);
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "Не удалось проверить ссылку на файл {Key}; файл сохранён", key);
            }
        }
    }

    public async Task<List<OrderEssentialsDto>> GetEssentials(string? status = null)
    {
        var orders = await _repository.GetAll(status is null ? null : RequireStatus(status));
        return orders.Select(o => new OrderEssentialsDto
        {
            Id = o.Id,
            Number = o.Number,
            Name = o.Name,
            Status = o.Status,
            OrderDate = o.OrderDate,
            TestingStartDate = o.TestingStartDate,
            TestingEndDate = o.TestingEndDate,
            Semester = new OrderSemesterDto
            {
                Id = o.SemesterId,
                SemesterYear = o.SemesterYear,
                SemesterPart = o.SemesterPart
            }
        }).ToList();
    }

    public async Task<OrderDetailsDto> GetDetails(int id, CancellationToken cancellationToken)
    {
        var order = await _repository.GetDetails(id, cancellationToken)
            ?? throw new DocumentNotFoundException("Приказ не найден");
        return new OrderDetailsDto
        {
            Id = order.Id, Number = order.Number, Name = order.Name, Status = order.Status,
            OrderDate = order.OrderDate,
            Semester = new OrderSemesterDto
            {
                Id = order.SemesterId, SemesterYear = order.SemesterYear, SemesterPart = order.SemesterPart
            },
            TestingStartDate = order.TestingStartDate, TestingEndDate = order.TestingEndDate,
            EducationControlDepartmentHead = order.EducationControlDepartmentHead,
            EducationalMethodicalCenterHead = order.EducationalMethodicalCenterHead,
            InspectionSummaryDeadline = order.InspectionSummaryDeadline,
            SurveySummaryDeadline = order.SurveySummaryDeadline,
            PaperReportDeadline = order.PaperReportDeadline, RequiresPaperReports = order.RequiresPaperReports,
            PreparationStartDate = order.PreparationStartDate, PreparationEndDate = order.PreparationEndDate,
            TestingStageStartDate = order.TestingStageStartDate, TestingStageEndDate = order.TestingStageEndDate,
            ResultsProcessingStartDate = order.ResultsProcessingStartDate,
            SurveyStartDate = order.SurveyStartDate, SurveyEndDate = order.SurveyEndDate,
            OnlineSeminarDate = order.OnlineSeminarDate,
            ElectronicReportDeadline = order.ElectronicReportDeadline,
            Version = Version(order.FileKey), FileSize = order.FileSize, CreatedAt = DateTime.SpecifyKind(order.CreatedAt, DateTimeKind.Utc),
            CreatedByUserId = order.CreatedByUserId, CreatedByName = order.CreatedByName
        };
    }

    public async Task<DocumentFileDto> OpenFile(int id, CancellationToken cancellationToken)
    {
        var order = await _repository.GetDetails(id, cancellationToken)
            ?? throw new DocumentNotFoundException("Приказ не найден");

        if (order.Status == OrderStatuses.Draft)
        {
            OrderDates.Validate(order);
            order.OrderDate = null;
        }
        // Старые файлы в хранилище имеют формат PDF. Восстанавливаем Word из реквизитов.
        var stream = order.FileKey.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)
            ? await _storage.OpenReadAsync(order.FileKey, cancellationToken)
                ?? throw new StoredFileMissingException("Файл приказа не найден в хранилище")
            : new MemoryStream(_docxGenerator.Generate(order));

        return new DocumentFileDto
        {
            Content = stream, FileName = $"order-{id}.docx", ContentType = OrderDocxGenerator.ContentType
        };
    }

    private static string RequireText(string? value, string field, int maxLength)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
            throw new DocumentValidationException($"Не заполнено поле «{field}»");
        if (text.Length > maxLength)
            throw new DocumentValidationException($"Поле «{field}» длиннее {maxLength} символов");
        return text;
    }

    private static string RequireStatus(string? value)
    {
        var status = value?.Trim().ToLowerInvariant() ?? OrderStatuses.Issued;
        if (!OrderStatuses.IsValid(status))
            throw new DocumentValidationException("Допустимые статусы приказа: draft, project, issued");
        return status;
    }

    private static DateOnly RequireDate(DateOnly? value, string field) =>
        value ?? throw new DocumentValidationException($"Не заполнено поле «{field}»");

    private async Task DeleteQuietly(string key)
    {
        try
        {
            await _storage.DeleteAsync(key);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Не удалось удалить объект {Key} из хранилища", key);
        }
    }
}
