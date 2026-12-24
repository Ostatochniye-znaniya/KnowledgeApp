using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Application.Services.UniversitySchedule;
using KnowledgeApp.Infrastructure.Entities;
using KnowledgeApp.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KnowledgeApp.IntegrationTests.Workflow;

/// <summary>
/// Сквозной сценарий выбора преподавателей: кафедра назначает преподавателя (период — 2-й этап
/// выданного приказа ЛПР на семестр), преподаватель выбирает пару, место проведения и согласует
/// или отклоняет время.
/// Текущего пользователя сервисы берут из ICurrentUserProvider (не из MOCK-авторизации),
/// поэтому в тестах он подменяется и переключается между заведующим и преподавателем.
/// </summary>
public class TeacherSelectionWorkflowTests : IntegrationTestBase
{
    private const int OwnDisciplineId = 1;
    private const int ExternalDisciplineId = 2;
    private const int OwnTestingId = 1;
    private const int ExternalTestingId = 2;
    private const int SecondOwnTestingId = 3;
    private const int ExternalTeacherId = 10;
    private const int OrderId = 70;

    private static readonly DateOnly PeriodStart = new(2026, 11, 23);
    private static readonly DateOnly PeriodEnd = new(2026, 12, 12);
    private static readonly DateOnly TestingDate = new(2026, 11, 24);

    private readonly SwitchableCurrentUser _currentUser = new();
    private readonly StubScheduleClient _schedule = new();
    private readonly HttpClient _client;

    public TeacherSelectionWorkflowTests(KnowledgeAppFactory factory) : base(factory)
    {
        _client = factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICurrentUserProvider>();
                services.AddSingleton<ICurrentUserProvider>(_currentUser);
                services.RemoveAll<IUniversityScheduleClient>();
                services.AddSingleton<IUniversityScheduleClient>(_schedule);
            }))
            .CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri($"http://localhost{KnowledgeAppFactory.PathBase}/")
            });
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await using var db = Factory.CreateDbContext();

        // Обход дефекта схемы: в модели Testing.SemesterId объявлен внешним ключом на reports
        // (testing_ibfk_4 в KnowledgeTestDbContext и InitialCreate), а не на semesters,
        // поэтому без отчёта с Id семестра тестирование не сохранить.
        db.Reports.Add(new Report { Id = TestSeed.CurrentSemesterId });

        db.Users.Add(new User
        {
            Id = ExternalTeacherId, Name = "Внешний Преподаватель Иванович", Email = "ext@mospolytech.ru",
            Password = string.Empty, StatusId = 1, FacultyId = TestSeed.BasicFacultyId,
            DepartmentId = TestSeed.FbkDepartmentId
        });
        db.Disciplines.AddRange(
            // дисциплина кафедры группы — назначает сама кафедра группы
            new Discipline { Id = OwnDisciplineId, Name = "Базы данных", DepartmentId = TestSeed.IiitDepartmentId },
            // дисциплина кафедры другого факультета — нужна заявка
            new Discipline { Id = ExternalDisciplineId, Name = "Философия", DepartmentId = TestSeed.FbkDepartmentId });
        db.DisciplineTeachers.AddRange(
            new DisciplineTeacher { DisciplineId = OwnDisciplineId, ResponsibleTeacherId = TestSeed.TeacherUserId },
            new DisciplineTeacher { DisciplineId = ExternalDisciplineId, ResponsibleTeacherId = ExternalTeacherId });
        db.Testings.AddRange(
            new Testing { Id = OwnTestingId, GroupId = TestSeed.WebGroupId, DisciplineId = OwnDisciplineId, SemesterId = TestSeed.CurrentSemesterId },
            new Testing { Id = ExternalTestingId, GroupId = TestSeed.WebGroupId, DisciplineId = ExternalDisciplineId, SemesterId = TestSeed.CurrentSemesterId },
            new Testing { Id = SecondOwnTestingId, GroupId = TestSeed.WebGroupId, DisciplineId = OwnDisciplineId, SemesterId = TestSeed.CurrentSemesterId });
        // Выданный приказ на семестр: 2-й этап — период выбора времени. Общий период шире,
        // чтобы проверить, что берётся именно этап тестирования.
        db.Orders.Add(new Order
        {
            Id = OrderId, Number = "12-ОД", Name = "Приказ ПОЗ", Status = "issued",
            SemesterId = TestSeed.CurrentSemesterId, OrderDate = PeriodStart.AddDays(-30),
            EducationControlDepartmentHead = "Иванов И. И.", EducationalMethodicalCenterHead = "Петров П. П.",
            InspectionSummaryDeadline = PeriodEnd.AddDays(20), SurveySummaryDeadline = PeriodEnd.AddDays(20),
            ElectronicReportDeadline = PeriodEnd.AddDays(10),
            TestingStartDate = PeriodStart.AddDays(-20), TestingEndDate = PeriodEnd.AddDays(25),
            TestingStageStartDate = PeriodStart, TestingStageEndDate = PeriodEnd,
            FileKey = "orders/test.pdf", FileSize = 1, CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    public override Task DisposeAsync()
    {
        _client.Dispose();
        return base.DisposeAsync();
    }

    [Fact]
    public async Task OwnDiscipline_AssignChooseTimeAndApprove()
    {
        // 1. Заведующий кафедрой группы назначает преподавателя; период — из приказа
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        var assignments = await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));
        Assert.Equal("2026-11-23", assignments.GetProperty("periodStart").GetString());
        Assert.Equal("2026-12-12", assignments.GetProperty("periodEnd").GetString());
        var teacher = Assert.Single(assignments.GetProperty("teachers").EnumerateArray());
        Assert.Equal(TestSeed.TeacherUserId, teacher.GetProperty("teacherId").GetInt32());
        Assert.Equal("pending", teacher.GetProperty("status").GetString());
        Assert.Equal(1, await CountNotifications(n => n.RecipientUserId == TestSeed.TeacherUserId &&
                                                      n.TestingId == OwnTestingId &&
                                                      n.Type == "testing_assigned"));

        // 2. Преподаватель видит назначение и период из приказа
        ActAsTeacher(TestSeed.TeacherUserId);
        var testings = await Ok(await _client.GetAsync("TeacherWorkflow/GetTestings"));
        var own = testings.EnumerateArray().Single(t => t.GetProperty("testingId").GetInt32() == OwnTestingId);
        Assert.Equal("2026-11-23", own.GetProperty("selectionPeriodStart").GetString());
        Assert.Equal("2026-12-12", own.GetProperty("selectionPeriodEnd").GetString());

        // 3. Согласовать без выбранного времени нельзя
        Assert.Equal(HttpStatusCode.BadRequest, (await Approve(OwnTestingId)).StatusCode);

        // 4. Выбор пары и места проведения
        var chosen = await Ok(await ChooseTime(OwnTestingId, TestingDate, pairNumber: 2));
        Assert.Equal("10:40:00", chosen.GetProperty("scheduledTime").GetString());
        Assert.Equal(2, chosen.GetProperty("scheduledPair").GetInt32());
        await Ok(await _client.PutAsJsonAsync($"TeacherWorkflow/UpdateTestingDelivery/{OwnTestingId}/delivery",
            new { isInPerson = true, room = "Пр2301" }));

        // 5. Согласование: статус approved и уведомление кафедре
        var approved = await Ok(await Approve(OwnTestingId));
        Assert.Equal("approved", approved.GetProperty("approvalStatus").GetString());
        Assert.Equal(1, await CountNotifications(n =>
            n.RecipientDepartmentId == TestSeed.IiitDepartmentId && n.Type == "testing_approved"));

        await using var db = Factory.CreateDbContext();
        var testing = await db.Testings.AsNoTracking().SingleAsync(t => t.Id == OwnTestingId);
        Assert.Equal(TestingDate.ToDateTime(TimeOnly.MinValue), testing.ScheduledDate);
        Assert.Equal("Пр2301", testing.Room);

        // 6. Повторный ответ — конфликт
        Assert.Equal(HttpStatusCode.Conflict, (await Approve(OwnTestingId)).StatusCode);
    }

    [Fact]
    public async Task Teacher_RejectsTimeWithReason()
    {
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));
        ActAsTeacher(TestSeed.TeacherUserId);
        await Ok(await ChooseTime(OwnTestingId, TestingDate, pairNumber: 3));

        using var withoutReason = await Reject(OwnTestingId, comment: "  ");
        Assert.Equal(HttpStatusCode.BadRequest, withoutReason.StatusCode);

        var rejected = await Ok(await Reject(OwnTestingId, "В это время у меня пары"));
        Assert.Equal("rejected", rejected.GetProperty("approvalStatus").GetString());
        Assert.Equal("В это время у меня пары", rejected.GetProperty("comment").GetString());
        Assert.Equal(1, await CountNotifications(n =>
            n.RecipientDepartmentId == TestSeed.IiitDepartmentId && n.Type == "testing_rejected"));
    }

    [Fact]
    public async Task ChooseTime_OutsidePeriodOrUnknownPair_IsRejected()
    {
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));
        ActAsTeacher(TestSeed.TeacherUserId);

        Assert.Equal(HttpStatusCode.BadRequest, (await ChooseTime(OwnTestingId, PeriodEnd.AddDays(1), 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ChooseTime(OwnTestingId, TestingDate, 8)).StatusCode);
    }

    [Fact]
    public async Task AssignTeacher_NotLinkedToDiscipline_IsRejected()
    {
        ActAsHeadOf(TestSeed.IiitDepartmentId);

        using var response = await AssignTeachers(OwnTestingId, ExternalTeacherId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = Factory.CreateDbContext();
        Assert.False(await db.TestingTeacherApprovals.AnyAsync());
    }

    [Fact]
    public async Task ExternalDiscipline_RequiresRequestThenDisciplineDepartmentAssigns()
    {
        // До заявки кафедра группы назначать не может, кафедра дисциплины тоже
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        Assert.Equal(HttpStatusCode.Forbidden, (await AssignTeachers(ExternalTestingId, ExternalTeacherId)).StatusCode);
        ActAsHeadOf(TestSeed.FbkDepartmentId);
        Assert.Equal(HttpStatusCode.Forbidden, (await AssignTeachers(ExternalTestingId, ExternalTeacherId)).StatusCode);

        // Заявку отправляет кафедра группы, кафедра дисциплины получает уведомление
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        await Ok(await _client.PostAsync($"Testing/{ExternalTestingId}/external-request", null));
        Assert.Equal(1, await CountNotifications(n =>
            n.RecipientDepartmentId == TestSeed.FbkDepartmentId && n.Type == "testing_external_request"));

        // Повторная заявка ничего не дублирует
        await Ok(await _client.PostAsync($"Testing/{ExternalTestingId}/external-request", null));
        Assert.Equal(1, await CountNotifications(n => n.Type == "testing_external_request"));

        // Теперь назначает кафедра дисциплины, а кафедра группы — уже нет
        Assert.Equal(HttpStatusCode.Forbidden, (await AssignTeachers(ExternalTestingId, ExternalTeacherId)).StatusCode);
        ActAsHeadOf(TestSeed.FbkDepartmentId);
        var assignments = await Ok(await AssignTeachers(ExternalTestingId, ExternalTeacherId));
        Assert.Equal(ExternalTeacherId,
            Assert.Single(assignments.GetProperty("teachers").EnumerateArray()).GetProperty("teacherId").GetInt32());
    }

    [Fact]
    public async Task ExternalRequest_ForOwnDiscipline_IsRejected()
    {
        ActAsHeadOf(TestSeed.IiitDepartmentId);

        using var response = await _client.PostAsync($"Testing/{OwnTestingId}/external-request", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ChooseTime_GroupAlreadyBusy_RollsBackWholeTransaction()
    {
        // Две проверки одной группы, первая уже стоит на 2-й паре
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));
        await Ok(await AssignTeachers(SecondOwnTestingId, TestSeed.TeacherUserId));
        ActAsTeacher(TestSeed.TeacherUserId);
        await Ok(await ChooseTime(OwnTestingId, TestingDate, pairNumber: 2));
        var notificationsBefore = await CountNotifications(_ => true);

        using var conflict = await ChooseTime(SecondOwnTestingId, TestingDate, pairNumber: 2);

        // Проверка слота падает внутри транзакции: ни время, ни уведомления не сохраняются
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Contains("У группы уже есть проверка", await conflict.Content.ReadAsStringAsync());
        await using var db = Factory.CreateDbContext();
        var second = await db.Testings.AsNoTracking().SingleAsync(t => t.Id == SecondOwnTestingId);
        Assert.Null(second.ScheduledDate);
        Assert.Null(second.ScheduledTime);
        Assert.Null(second.ScheduledPair);
        Assert.Equal(notificationsBefore, await CountNotifications(_ => true));

        // Соседняя пара свободна
        await Ok(await ChooseTime(SecondOwnTestingId, TestingDate, pairNumber: 3));
    }

    [Fact]
    public async Task Recommendation_IsShownToTeacherAndDoesNotResetChosenTime()
    {
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        var assigned = await Ok(await AssignWithRecommendation(TestingDate, 2));
        Assert.Equal("2026-11-24", assigned.GetProperty("recommendedDate").GetString());
        Assert.Equal(2, assigned.GetProperty("recommendedPair").GetInt32());
        Assert.Equal(1, await CountNotifications(n =>
            n.RecipientUserId == TestSeed.TeacherUserId &&
            n.Message.Contains("24.11.2026, 2-я пара (10:40–12:10)")));

        // Преподаватель видит рекомендацию, но вправе выбрать другое время
        ActAsTeacher(TestSeed.TeacherUserId);
        var testings = await Ok(await _client.GetAsync("TeacherWorkflow/GetTestings"));
        var testing = testings.EnumerateArray().Single(t => t.GetProperty("testingId").GetInt32() == OwnTestingId);
        Assert.Equal("2026-11-24", testing.GetProperty("recommendedDate").GetString());
        Assert.Equal(2, testing.GetProperty("recommendedPair").GetInt32());
        Assert.Equal(JsonValueKind.Null, testing.GetProperty("scheduledDate").ValueKind);
        await Ok(await ChooseTime(OwnTestingId, TestingDate.AddDays(1), pairNumber: 3));

        // Новая рекомендация уведомляет преподавателя, но не сбрасывает выбранное им время
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        var updated = await Ok(await AssignWithRecommendation(TestingDate, 5));
        Assert.Equal(5, updated.GetProperty("recommendedPair").GetInt32());
        Assert.Equal("2026-11-25", updated.GetProperty("scheduledDate").GetString());
        Assert.Equal(3, updated.GetProperty("scheduledPair").GetInt32());
        Assert.Equal(1, await CountNotifications(n => n.Type == "testing_recommendation_updated"));

        // Повторное сохранение без изменений не шлёт новых уведомлений, запрос без рекомендации её снимает
        await Ok(await AssignWithRecommendation(TestingDate, 5));
        Assert.Equal(1, await CountNotifications(n => n.Type == "testing_recommendation_updated"));
        var cleared = await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("recommendedDate").ValueKind);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("recommendedPair").ValueKind);
        Assert.Equal(2, await CountNotifications(n => n.Type == "testing_recommendation_updated"));
    }

    [Fact]
    public async Task Recommendation_IncompleteOrOutsidePeriod_IsRejected()
    {
        ActAsHeadOf(TestSeed.IiitDepartmentId);

        Assert.Equal(HttpStatusCode.BadRequest, (await AssignWithRecommendation(TestingDate, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AssignWithRecommendation(null, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AssignWithRecommendation(PeriodStart.AddDays(-1), 2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AssignWithRecommendation(PeriodEnd.AddDays(1), 2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AssignWithRecommendation(TestingDate, 8)).StatusCode);

        await using var db = Factory.CreateDbContext();
        Assert.False(await db.TestingTeacherApprovals.AnyAsync());
    }

    [Fact]
    public async Task Period_ComesFromIssuedOrderOnly()
    {
        // Черновик приказа период не задаёт: назначать нельзя, страница кафедры показывает пустой период
        await using (var db = Factory.CreateDbContext())
        {
            var order = await db.Orders.SingleAsync(o => o.Id == OrderId);
            order.Status = "draft";
            await db.SaveChangesAsync();
        }
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        using var withoutOrder = await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId);
        Assert.Equal(HttpStatusCode.BadRequest, withoutOrder.StatusCode);
        Assert.Contains("приказа", await withoutOrder.Content.ReadAsStringAsync());
        var rows = await Ok(await _client.GetAsync("Testing/department-testings"));
        Assert.All(rows.EnumerateArray(), r => Assert.Equal(JsonValueKind.Null, r.GetProperty("periodStart").ValueKind));

        // Приказ выдан — период на странице кафедры и в назначении равен 2-му этапу
        await using (var db = Factory.CreateDbContext())
        {
            var order = await db.Orders.SingleAsync(o => o.Id == OrderId);
            order.Status = "issued";
            await db.SaveChangesAsync();
        }
        rows = await Ok(await _client.GetAsync("Testing/department-testings"));
        var row = rows.EnumerateArray().Single(r => r.GetProperty("testingId").GetInt32() == OwnTestingId);
        Assert.Equal("2026-11-23", row.GetProperty("periodStart").GetString());
        Assert.Equal("2026-12-12", row.GetProperty("periodEnd").GetString());
        await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));

        // Сроки этапов у преподавателя — из того же приказа
        ActAsTeacher(TestSeed.TeacherUserId);
        var deadlines = await Ok(await _client.GetAsync("TeacherWorkflow/GetStageDeadlines"));
        Assert.Equal(OrderId, deadlines.GetProperty("orderId").GetInt32());
        Assert.Equal("2026-11-23", deadlines.GetProperty("testingStartDate").GetString());
    }

    [Fact]
    public async Task StageDeadlines_UsesProjectFromCurrentSemester()
    {
        await using (var db = Factory.CreateDbContext())
        {
            var current = await db.Orders.SingleAsync(o => o.Id == OrderId);
            var archived = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == OrderId);
            archived.Id = OrderId + 1;
            archived.SemesterId = 3;
            archived.CreatedAt = current.CreatedAt.AddDays(1);
            current.Status = "project";
            current.Number = null;
            current.OrderDate = null;
            db.Orders.Add(archived);
            await db.SaveChangesAsync();
        }

        ActAsTeacher(TestSeed.TeacherUserId);
        var deadlines = await Ok(await _client.GetAsync("TeacherWorkflow/GetStageDeadlines"));
        Assert.Equal(OrderId, deadlines.GetProperty("orderId").GetInt32());
        Assert.Equal(JsonValueKind.Null, deadlines.GetProperty("orderDate").ValueKind);
    }

    [Fact]
    public async Task NewOrder_MovesPeriod_AndResetsTimeOutsideIt()
    {
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));
        await Ok(await AssignTeachers(SecondOwnTestingId, TestSeed.TeacherUserId));
        ActAsTeacher(TestSeed.TeacherUserId);
        await Ok(await ChooseTime(OwnTestingId, TestingDate, pairNumber: 2));

        // ЛПР выдаёт новый приказ со сдвинутым 2-м этапом: преподаватель выбирает уже в новом периоде
        await using (var db = Factory.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == OrderId);
            order.Id = OrderId + 1;
            order.Number = "13-ОД";
            order.OrderDate = order.OrderDate!.Value.AddDays(1);
            order.TestingStageStartDate = new DateOnly(2026, 12, 1);
            db.Orders.Add(order);
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await ChooseTime(SecondOwnTestingId, TestingDate, 3)).StatusCode);
        await Ok(await ChooseTime(SecondOwnTestingId, new DateOnly(2026, 12, 1), 3));

        // Сохранение кафедрой сбрасывает время, не попадающее в новый период, и уведомляет преподавателя
        ActAsHeadOf(TestSeed.IiitDepartmentId);
        var saved = await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));
        Assert.Equal("2026-12-01", saved.GetProperty("periodStart").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("scheduledDate").ValueKind);
        Assert.Equal(1, await CountNotifications(n => n.Type == "testing_period_updated"));
    }

    [Fact]
    public async Task Availability_CombinesUniversityScheduleAndSystemTestings()
    {
        // Вторник 24.11 3-я пара по расписанию ЛК (12:20–13:50) — пересекается с 3-й парой сетки (12:40–14:10);
        // модульная дисциплина по средам только с 02.12
        _schedule.Lessons["Тестовый Преподаватель Петрович"] =
        [
            new(DayOfWeek.Tuesday, new TimeOnly(12, 20), new TimeOnly(13, 50), "Основы программирования (Лаб. работа)",
                "261-362", "Пр ВЦ 4 (1420)", "09 Ноя - 03 Янв"),
            new(DayOfWeek.Wednesday, new TimeOnly(9, 0), new TimeOnly(10, 30), "Модуль (Лекция)", null, null, "02 Дек - 16 Дек")
        ];
        await using (var db = Factory.CreateDbContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == TestSeed.TeacherUserId);
            user.Name = "Тестовый Преподаватель Петрович";
            await db.SaveChangesAsync();
        }

        ActAsHeadOf(TestSeed.IiitDepartmentId);
        await Ok(await AssignTeachers(OwnTestingId, TestSeed.TeacherUserId));
        await Ok(await AssignTeachers(SecondOwnTestingId, TestSeed.TeacherUserId));
        ActAsTeacher(TestSeed.TeacherUserId);
        await Ok(await ChooseTime(OwnTestingId, new DateOnly(2026, 11, 26), pairNumber: 5));

        ActAsHeadOf(TestSeed.IiitDepartmentId);
        var availability = await Ok(await _client.GetAsync(
            $"Testing/{SecondOwnTestingId}/availability?teacherIds={TestSeed.TeacherUserId}"));
        Assert.Equal("2026-11-23", availability.GetProperty("periodStart").GetString());
        Assert.Equal("12-ОД", availability.GetProperty("orderNumber").GetString());
        var teacher = Assert.Single(availability.GetProperty("teachers").EnumerateArray());
        Assert.True(teacher.GetProperty("scheduleLoaded").GetBoolean());
        var busy = teacher.GetProperty("busy").EnumerateArray()
            .Select(b => (b.GetProperty("date").GetString(), b.GetProperty("pairNumber").GetInt32()))
            .ToHashSet();
        Assert.Contains(("2026-11-24", 3), busy);
        Assert.Contains(("2026-12-08", 3), busy);
        Assert.DoesNotContain(("2026-11-24", 2), busy);
        Assert.Contains(("2026-12-02", 1), busy);
        Assert.DoesNotContain(("2026-11-25", 1), busy);
        // Проверка, уже стоящая у преподавателя и группы
        Assert.Contains(("2026-11-26", 5), busy);
        Assert.Contains(availability.GetProperty("groupBusy").EnumerateArray(),
            b => b.GetProperty("date").GetString() == "2026-11-26" && b.GetProperty("pairNumber").GetInt32() == 5);

        // Преподаватель не дисциплины — 400; расписание недоступно — календарь работает с причиной
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.GetAsync($"Testing/{SecondOwnTestingId}/availability?teacherIds={ExternalTeacherId}")).StatusCode);
        _schedule.Fail = true;
        ActAsTeacher(TestSeed.TeacherUserId);
        var failed = await Ok(await _client.GetAsync($"TeacherWorkflow/GetTestingAvailability/{SecondOwnTestingId}/availability"));
        var failedTeacher = Assert.Single(failed.GetProperty("teachers").EnumerateArray());
        Assert.False(failedTeacher.GetProperty("scheduleLoaded").GetBoolean());
        Assert.Equal("ЛК недоступен", failedTeacher.GetProperty("scheduleError").GetString());
    }

    private void ActAsHeadOf(int departmentId)
    {
        _currentUser.UserId = TestSeed.HodUserId;
        _currentUser.DepartmentId = departmentId;
    }

    private void ActAsTeacher(int teacherId)
    {
        _currentUser.UserId = teacherId;
        _currentUser.DepartmentId = null;
    }

    private Task<HttpResponseMessage> AssignTeachers(int testingId, params int[] teacherIds) =>
        _client.PutAsJsonAsync($"Testing/{testingId}/teacher-assignments", new { teacherIds });

    private Task<HttpResponseMessage> AssignWithRecommendation(DateOnly? recommendedDate, int? recommendedPair) =>
        _client.PutAsJsonAsync($"Testing/{OwnTestingId}/teacher-assignments",
            new { teacherIds = new[] { TestSeed.TeacherUserId }, recommendedDate, recommendedPair });

    private Task<HttpResponseMessage> ChooseTime(int testingId, DateOnly date, int pairNumber) =>
        _client.PutAsJsonAsync($"TeacherWorkflow/ChooseTestingTime/{testingId}/choose-time",
            new { date, pairNumber });

    private Task<HttpResponseMessage> Approve(int testingId) =>
        _client.PostAsync($"TeacherWorkflow/ApproveTesting/{testingId}/approve", null);

    private Task<HttpResponseMessage> Reject(int testingId, string comment) =>
        _client.PostAsJsonAsync($"TeacherWorkflow/RejectTesting/{testingId}/reject", new { comment });

    private async Task<int> CountNotifications(System.Linq.Expressions.Expression<Func<WorkflowNotification, bool>> filter)
    {
        await using var db = Factory.CreateDbContext();
        return await db.WorkflowNotifications.CountAsync(filter);
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage response)
    {
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {body}");
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private sealed class StubScheduleClient : IUniversityScheduleClient
    {
        public Dictionary<string, IReadOnlyList<UniversityLesson>> Lessons { get; } = new();

        public bool Fail { get; set; }

        public Task<IReadOnlyList<UniversityLesson>> GetTeacherLessonsAsync(string fullName, CancellationToken cancellationToken) =>
            Fail
                ? throw new KnowledgeApp.Application.Exceptions.UniversityScheduleException("ЛК недоступен")
                : Task.FromResult(Lessons.GetValueOrDefault(fullName) ?? (IReadOnlyList<UniversityLesson>)[]);
    }

    private sealed class SwitchableCurrentUser : ICurrentUserProvider
    {
        public int? UserId { get; set; }

        public int? FacultyId { get; set; } = TestSeed.ItFacultyId;

        public int? DepartmentId { get; set; }
    }
}
