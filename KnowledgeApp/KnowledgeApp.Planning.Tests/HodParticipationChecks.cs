using KnowledgeApp.Application.DTOs.GroupsTesting;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Application.Services;
using KnowledgeApp.Domain.Planning;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using KnowledgeApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using MySqlConnector;

internal static class HodParticipationChecks
{
    public static async Task Integration(string serverConnection)
    {
        var database = "hod_groups_check_" + Guid.NewGuid().ToString("N");
        var connection = new MySqlConnectionStringBuilder(serverConnection) { Database = database };
        const string variable = "ConnectionStrings__DefaultConnection";
        var previous = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, connection.ConnectionString);
        try
        {
            await using var db = new KnowledgeTestDbContext();
            Check(db.Database.GetDbConnection().Database == database, "Проверка должна использовать отдельную БД");
            try
            {
                await db.GetService<IMigrator>().MigrateAsync("20261125132255_AddTestingRecommendedTime");
                await db.Database.ExecuteSqlRawAsync("""
                    INSERT INTO study_programs (name) VALUES ('Профиль до миграции');
                    INSERT INTO study_groups (group_number, study_program_id)
                    SELECT '251-987', id FROM study_programs WHERE name = 'Профиль до миграции';
                    INSERT INTO group_participation_decisions (study_program_id, semester_id, selected_group_id, decided_at)
                    SELECT g.study_program_id, s.id, g.id, UTC_TIMESTAMP()
                    FROM study_groups g JOIN semesters s ON s.semester_year = 2026 AND s.semester_part = 2
                    WHERE g.group_number = '251-987';
                    """);
                await db.GetService<IMigrator>().MigrateAsync("20261202125303_AddGroupTestingEligibilityAndCourses");
                await db.Database.ExecuteSqlRawAsync("""
                    UPDATE study_groups SET education_level = 'bachelor', study_form = 'full_time'
                    WHERE group_number = '251-987';
                    """);
                await db.Database.MigrateAsync();
                Check(await db.StudyGroups.AnyAsync(g => g.GroupNumber == "251-987"
                    && g.EducationLevel == TestingStudyEligibility.Bachelor),
                    "Удаление формы обучения сохраняет уровень существующей группы");
                Check(await db.GroupParticipationDecisions.AnyAsync(d => d.Course == 2),
                    "Миграция переносит прежнее решение на курс выбранной группы");
                await db.GroupParticipationDecisions.ExecuteDeleteAsync();
                var faculty = new Faculty { FacultyName = "Факультет проверки HOD" };
                var department = new Department { Name = "Кафедра проверки HOD", Faculty = faculty };
                var otherDepartment = new Department { Name = "Чужая кафедра", Faculty = faculty };
                var user = new User { Name = "Проверяющий HOD", Email = "hod-test@example.invalid", Password = "", Department = department };
                StudyProgram Profile(string name, Department owner, int count) => new() {
                    Name = name, Department = owner, CypherOfTheDirection = "09.03.03",
                    StudyGroups = Enumerable.Range(1, count).Select(i => new StudyGroup
                    {
                        GroupNumber = "241-" + i.ToString("000"),
                        EducationLevel = TestingStudyEligibility.Specialist
                    }).ToList() };
                var profile = Profile("Три активные и архивная", department, 4);
                var pair = Profile("Две группы", department, 2);
                var single = Profile("Одна активная", department, 2);
                var foreign = Profile("Чужой профиль", otherDepartment, 1);
                var archive = Profile("Архивирование после рекомендации", department, 2);
                profile.StudyGroups.Last().IsActive = false;
                single.StudyGroups.Last().IsActive = false;
                db.AddRange(profile, pair, single, foreign, archive, user);
                await db.SaveChangesAsync();
                var groups = profile.StudyGroups.OrderBy(g => g.Id).ToArray();
                var pairs = pair.StudyGroups.OrderBy(g => g.Id).ToArray();
                var singles = single.StudyGroups.OrderBy(g => g.Id).ToArray();
                var archivedGroups = archive.StudyGroups.OrderBy(g => g.Id).ToArray();
                var current = await db.Semesters.SingleAsync(s => s.SemesterYear == 2026 && s.SemesterPart == 2);
                var past = await db.Semesters.SingleAsync(s => s.SemesterYear == 2026 && s.SemesterPart == 1);
                var actor = new Actor(user.Id, department.Id);
                var clock = new FixedClock();
                var settings = Options.Create(new GroupsTestingOptions());
                var planning = new GroupsTestingService(db, settings, clock, actor);
                await db.TestingPlanningStates.ExecuteDeleteAsync();
                Check(await planning.Get(null, null, default) is null
                    && (await planning.GetForHod(default)).Plan is null
                    && !await db.TestingPlanningStates.AnyAsync(), "Чтение пустой БД не создаёт план");
                await Reject<PlanningRuleException>(() => planning.AutoFill(default));
                var storage = new ApprovalTestStorage();
                var orders = new OrderService(new OrderRepository(db), new OrderDocxGenerator(new DocxGeneratorService()), storage, actor,
                    Microsoft.Extensions.Logging.Abstractions.NullLogger<OrderService>.Instance, planning);
                var fields = new KnowledgeApp.Application.DTOs.Orders.UpdateOrderDto
                {
                    SemesterId = current.Id,
                    EducationControlDepartmentHead = "Иванов И.И.", EducationalMethodicalCenterHead = "Петров П.П.",
                    TestingStartDate = new(2026, 9, 1), TestingEndDate = new(2026, 12, 31),
                    PreparationStartDate = new(2026, 9, 1), PreparationEndDate = new(2026, 9, 30),
                    TestingStageStartDate = new(2026, 10, 1), TestingStageEndDate = new(2026, 11, 30),
                    ResultsProcessingStartDate = new(2026, 12, 1), InspectionSummaryDeadline = new(2026, 12, 31),
                    SurveyStartDate = new(2026, 10, 1), SurveyEndDate = new(2026, 11, 30),
                    SurveySummaryDeadline = new(2026, 12, 30), ElectronicReportDeadline = new(2026, 12, 20),
                    OnlineSeminarDate = new(2026, 9, 10), RequiresPaperReports = false
                };
                var orderId = await orders.Create(fields, default);
                var draft = await orders.GetDetails(orderId, default);
                var preview = await orders.OpenFile(orderId, default);
                using (var docx = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(preview.Content, false))
                {
                    var error = new DocumentFormat.OpenXml.Validation.OpenXmlValidator(
                        DocumentFormat.OpenXml.FileFormatVersions.Office2019).Validate(docx).FirstOrDefault();
                    Check(error == null, $"Некорректный DOCX: {error?.Description} {error?.Path?.XPath}");
                    var body = docx.MainDocumentPart!.Document.Body!;
                    Check(preview.ContentType == OrderDocxGenerator.ContentType && body.InnerText.Contains("ЧЕРНОВИК")
                        && body.InnerText.Contains("Приложение № 2") && body.InnerText.Contains("2026/2027"),
                        "Предпросмотр содержит редактируемый приказ с приложениями");
                }
                Check(draft.Status == "draft" && await planning.Get(null, null, default) is null,
                    "Скачивание черновика не запускает подбор");
                var project = await orders.StartProject(orderId, draft.Version, default);
                var repeated = await orders.StartProject(orderId, draft.Version, default);
                Check(project.Status == "project" && repeated.Version == project.Version && storage.Files.Count == 1
                    && (await planning.Get(null, null, default))?.CurrentSemesterId == current.Id,
                    "Перевод в проект запускает подбор один раз");
                fields.Version = project.Version;
                fields.Number = "1218-ОД";
                fields.OnlineSeminarDate = new(2026, 9, 12);
                var partial = await orders.Update(orderId, fields, default);
                Check(partial.Status == "project" && partial.OnlineSeminarDate == fields.OnlineSeminarDate,
                    "Проект доступен для редактирования до окончания регистрации");
                await Reject<DocumentConflictException>(() => orders.Update(orderId, fields, default));
                fields.Version = partial.Version;
                fields.OrderDate = new(2026, 9, 1);
                var registered = await orders.Update(orderId, fields, default);
                Check(registered.Status == "issued" && storage.Files.Count == 1, "Регистрация утверждает приказ");
                fields.Version = registered.Version;
                await Reject<DocumentConflictException>(() => orders.Update(orderId, fields, default));
                using (var docx = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(
                    (await orders.OpenFile(orderId, default)).Content, false))
                {
                    var text = docx.MainDocumentPart!.Document.InnerText;
                    Check(text.Contains("1218-ОД") && text.Contains("12.09.2026") && !text.Contains("ЧЕРНОВИК"),
                        "После регистрации Word содержит номер и обновлённые даты");
                }
                await using var parallelDb = new KnowledgeTestDbContext();
                var parallelPlanning = new GroupsTestingService(parallelDb, settings, clock, actor);
                var firstPlans = await Task.WhenAll(planning.AutoFill(default), parallelPlanning.AutoFill(default));
                Check(firstPlans.All(p => p.CurrentSemesterId == current.Id && p.Version == 1)
                    && await db.TestingPlanningStates.CountAsync() == 1 && !await db.Testings.AnyAsync(),
                    "Параллельные пересчёты сохраняют одну версию плана без истории");
                db.Testings.Add(new Testing { GroupId = groups[0].Id, SemesterId = past.Id, Status = "Completed" });
                await db.SaveChangesAsync();
                var plan = await planning.AutoFill(default);
                var studentPeriod = new StudentListFormationPeriodDto(new(2026, 11, 16), new(2026, 11, 30));
                plan = await planning.Update(new UpdateGroupsTestingRequest { CurrentSemesterId = current.Id, Version = plan.Version,
                    Changes = [], StudentListFormationPeriod = studentPeriod }, default);
                Check((await planning.Get(null, null, default))!.StudentListFormationPeriod == studentPeriod,
                    "Период формирования списка студентов сохраняется и читается после открытия страницы");
                var periodVersion = plan.Version;
                plan = await planning.Update(new UpdateGroupsTestingRequest { CurrentSemesterId = current.Id, Version = plan.Version,
                    Changes = [], StudentListFormationPeriod = studentPeriod }, default);
                Check(plan.Version == periodVersion, "Повторное сохранение того же периода не изменяет версию");
                await Reject<ArgumentException>(() => planning.Update(new UpdateGroupsTestingRequest {
                    CurrentSemesterId = current.Id, Version = plan.Version, Changes = [],
                    StudentListFormationPeriod = new(new(2026, 12, 1), new(2026, 11, 1)) }, default));
                await Reject<PlanningRuleException>(() => planning.Update(new UpdateGroupsTestingRequest {
                    CurrentSemesterId = current.Id, Version = plan.Version - 1, Changes = [],
                    StudentListFormationPeriod = new(new(2026, 12, 1), new(2026, 12, 10)) }, default));
                Check((await planning.Get(null, null, default))!.StudentListFormationPeriod == studentPeriod,
                    "Некорректный период и устаревшая версия не перезаписывают сроки");
                plan = await planning.Update(new UpdateGroupsTestingRequest { CurrentSemesterId = current.Id, Version = plan.Version,
                    Changes = [new(groups[1].Id, current.Id, true), new(pairs[0].Id, current.Id, true), new(archivedGroups[0].Id, current.Id, true)] }, default);
                await db.StudyGroups.Where(g => g.Id == archivedGroups[0].Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsActive, false));
                var hod = await planning.GetForHod(default);
                Check(hod.Plan!.StudentListFormationPeriod == studentPeriod, "Изменение назначений сохраняет период семестра");
                Check(hod.Plan!.StudyPrograms.Count == 4 && hod.Choices.All(c => c.StudyProgramId != foreign.Id), "Только своя кафедра");
                Check(hod.Choices.Single(c => c.StudyProgramId == archive.Id).RecommendedGroupId == archivedGroups[0].Id
                    && hod.Choices.Single(c => c.StudyProgramId == archive.Id).Editable, "Архивирование не стирает рекомендацию и не блокирует отказ/замену");
                Check(hod.Choices.Single(c => c.StudyProgramId == profile.Id).EligibleGroupIds.Order().SequenceEqual(new[] { groups[1].Id, groups[2].Id }.Order()),
                    "Замена ограничена циклом, соседним семестром и активностью");
                Check(hod.Plan.StudyPrograms.Single(p => p.StudyProgramId == single.Id).Groups.Single(g => g.GroupId == singles[0].Id)
                    .PlannedTestings.All(c => c.Planned), "Архивная группа не мешает правилу одиночной активной группы");
                var disciplines = new GroupDisciplineService(new GroupDisciplineRepository(db), actor, settings, clock);
                Check((await disciplines.GetGroupsAsync(null)).Count == 0, "До подтверждения нет новых групп на выборе дисциплин");

                HodProfileDecisionRequest Decision(int programId, int? groupId, string? reason) => new(programId, groupId, reason, 3);
                Task<HodGroupsResponse> Save(params HodProfileDecisionRequest[] decisions) => planning.UpdateForHod(
                    new UpdateHodGroupsRequest { CurrentSemesterId = current.Id, Version = hod.Plan!.Version, Decisions = decisions.ToList() }, default);
                // Новая активная группа не даёт заменить уже выданный автоподбор.
                await db.StudyGroups.Where(g => g.Id == singles[1].Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsActive, true));
                hod = await planning.GetForHod(default);
                Check(hod.Choices.Single(c => c.StudyProgramId == single.Id).EligibleGroupIds.SequenceEqual(new[] { singles[0].Id }),
                    "У автоподбора доступно только восстановление исходной группы");
                await Reject<PlanningRuleException>(() => Save(Decision(single.Id, singles[1].Id, "Обход автоподбора")));
                Check(!await db.GroupParticipationDecisions.AnyAsync(), "Запрещённая замена не сохраняет решение");
                await db.StudyGroups.Where(g => g.Id == singles[1].Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsActive, false));
                hod = await planning.GetForHod(default);
                await Reject<DocumentAccessException>(() => Save(Decision(foreign.Id, foreign.StudyGroups.Single().Id, "Причина")));
                await Reject<ArgumentException>(() => Save(Decision(profile.Id, groups[2].Id, " ")));
                await Reject<PlanningRuleException>(() => Save(Decision(profile.Id, pairs[0].Id, "Чужой профиль")));
                await Reject<PlanningRuleException>(() => Save(Decision(profile.Id, groups[0].Id, "Нельзя повторять")));
                await Reject<PlanningRuleException>(() => Save(Decision(profile.Id, groups[3].Id, "Архив")));
                hod = await Save(Decision(profile.Id, groups[2].Id, "Замена рекомендованной группы"),
                    Decision(pair.Id, pairs[0].Id, null), Decision(single.Id, null, "Нет возможности провести проверку"),
                    Decision(archive.Id, archivedGroups[1].Id, "Рекомендованная группа расформирована"));
                Check((await db.GroupParticipationDecisions.CountAsync()) == 4, "Пакет сохранён целиком");
                Check((await db.RecommendationHistory.SingleAsync(r => r.StudyGroupId == groups[1].Id && r.SemesterId == current.Id)).Author == "manual",
                    "Исходная рекомендация ЛПР сохранена");
                Check(!await db.RecommendationHistory.AnyAsync(r => r.StudyGroupId == groups[2].Id && r.SemesterId == current.Id), "Замена HOD не становится рекомендацией ЛПР");
                Check(await db.Testings.CountAsync(t => t.GroupId == groups[2].Id && t.SemesterId == current.Id && t.GroupParticipationDecisionId != null) == 2,
                    "У замены есть два места для дисциплин");
                Check(!await db.Testings.AnyAsync(t => t.GroupId == singles[0].Id && t.SemesterId == current.Id), "Отказ не создаёт тестирования");
                hod = await planning.GetForHod(default);
                Check(!hod.Plan!.RequiresRecalculation, "Замена не создаёт ложной потребности пересчёта");
                Check(hod.Choices.Single(c => c.StudyProgramId == single.Id).SelectedGroupId is null,
                    "Отмена автоподбора сохраняется при повторном открытии");
                await db.StudyGroups.Where(g => g.Id == singles[1].Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsActive, true));
                hod = await planning.GetForHod(default);
                await Reject<PlanningRuleException>(() => Save(Decision(single.Id, singles[1].Id, "Замена после отмены")));
                await db.StudyGroups.Where(g => g.Id == singles[1].Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsActive, false));
                hod = await planning.GetForHod(default);
                var lpr = await planning.Get(null, null, default);
                var lprProfile = lpr!.StudyPrograms.Single(p => p.StudyProgramId == profile.Id);
                Check(lprProfile.ParticipationDecision!.SelectedGroupId == groups[2].Id && lprProfile.ParticipationDecision.RecommendedGroupId == groups[1].Id,
                    "ЛПР видит обе стороны решения");
                Check((await disciplines.GetGroupsAsync(null)).Select(g => g.GroupId).Order().SequenceEqual(new[] { groups[2].Id, pairs[0].Id, archivedGroups[1].Id }.Order()),
                    "Выбор дисциплин использует итог HOD и текущий, а не самый поздний семестр");
                hod = await Save(Decision(single.Id, singles[0].Id, null));
                Check(hod.Choices.Single(c => c.StudyProgramId == single.Id).SelectedGroupId == singles[0].Id
                    && (await db.RecommendationHistory.SingleAsync(r => r.StudyGroupId == singles[0].Id && r.SemesterId == current.Id)).Author == "automatic",
                    "Снятую автоматическую рекомендацию можно восстановить без смены источника");
                hod = await Save(Decision(single.Id, null, "Повторная отмена автоподбора"));
                await Reject<PlanningRuleException>(() => planning.Update(new UpdateGroupsTestingRequest {
                    CurrentSemesterId = current.Id, Version = hod.Plan!.Version, Changes = [new(groups[1].Id, current.Id, false)] }, default));
                await planning.AutoFill(default);
                Check(await db.RecommendationHistory.AnyAsync(r => r.StudyGroupId == groups[1].Id && r.SemesterId == current.Id), "Повторный автоподбор не стирает рекомендацию");
                hod = await planning.GetForHod(default);
                var firstDecision = await db.GroupParticipationDecisions.SingleAsync(d => d.StudyProgramId == profile.Id && d.SemesterId == current.Id);
                Check(firstDecision.DecidedByUserId == user.Id && firstDecision.Reason == "Замена рекомендованной группы", "Сохраняются причина и автор");

                // Пока места пустые, решение можно отменить; затем снова выбрать ту же группу.
                hod = await Save(Decision(profile.Id, null, "Отмена до назначения дисциплин"));
                Check(!await db.Testings.AnyAsync(t => t.GroupId == groups[2].Id && t.SemesterId == current.Id), "Пустые места отменённой группы удалены");
                hod = await Save(Decision(profile.Id, groups[2].Id, "Участие восстановлено"));
                var discipline = new Discipline { Name = "Дисциплина проверки", DepartmentId = department.Id };
                db.Disciplines.Add(discipline); await db.SaveChangesAsync();
                db.StudyProgramDisciplines.Add(new StudyProgramDiscipline { StudyProgramId = profile.Id, DisciplineId = discipline.Id });
                await db.SaveChangesAsync();
                await disciplines.SetDisciplinesAsync(groups[2].Id, [discipline.Id], null);
                var oldVersion = hod.Plan!.Version;
                await Reject<PlanningRuleException>(() => Save(Decision(profile.Id, groups[1].Id, "Устаревшая версия")));
                hod = await planning.GetForHod(default);
                Check(!hod.Choices.Single(c => c.StudyProgramId == profile.Id).Editable, "После выбора дисциплин замена заблокирована");
                await Reject<PlanningRuleException>(() => Save(Decision(profile.Id, groups[1].Id, "Уже есть дисциплины")));
                Check(hod.Plan!.Version > oldVersion, "Изменение дисциплин обновляет общую версию плана");
                Check(await db.Testings.AnyAsync(t => t.GroupId == groups[2].Id && t.DisciplineId == discipline.Id), "Заблокированная замена не теряет дисциплины");

                StudyGroup Bachelor(string number) => new()
                {
                    GroupNumber = number, EducationLevel = TestingStudyEligibility.Bachelor
                };
                var secondA = Bachelor("251-701");
                var secondB = Bachelor("251-702");
                var thirdA = Bachelor("241-701");
                var thirdB = Bachelor("241-702");
                var first = Bachelor("261-701");
                var fourth = Bachelor("231-701");
                var unknown = new StudyGroup { GroupNumber = "251-704" };
                var mixedCourses = new StudyProgram
                {
                    Name = "Несколько курсов", DepartmentId = department.Id,
                    StudyGroups = [secondA, secondB, thirdA, thirdB, first, fourth, unknown]
                };
                db.StudyPrograms.Add(mixedCourses);
                await db.SaveChangesAsync();

                plan = await planning.AutoFill(default);
                var buckets = plan.StudyPrograms.Where(p => p.StudyProgramId == mixedCourses.Id).ToDictionary(p => p.Course);
                Check(buckets.Keys.Order().SequenceEqual(new[] { 1, 2, 3 })
                    && buckets[2].Groups.Select(g => g.GroupId).Order().SequenceEqual(new[] { secondA.Id, secondB.Id }.Order()),
                    "ЛПР видит курсы отдельно, исключая четвёртый курс бакалавриата и группы без уровня образования");
                var firstCells = buckets[1].Groups.Single().PlannedTestings;
                Check(!firstCells.Single(c => c.SemesterId == current.Id).Editable
                    && !firstCells.Single(c => c.SemesterId == current.Id).Planned,
                    "Первый курс бакалавриата не назначается в осенний семестр");
                var springId = plan.Semesters.Single(s => s.SemesterYear == 2027 && s.SemesterPart == 1).Id;
                Check(firstCells.Single(c => c.SemesterId == springId).Planned, "Первый курс можно запланировать на весну");

                Task<GroupsTestingResponse> Choose(params GroupsTestingChange[] changes) => planning.Update(new UpdateGroupsTestingRequest
                    { CurrentSemesterId = current.Id, Version = plan.Version, Changes = changes.ToList() }, default);
                await Reject<PlanningRuleException>(() => Choose(new GroupsTestingChange(first.Id, current.Id, true)));
                await Reject<PlanningRuleException>(() => Choose(new GroupsTestingChange(unknown.Id, current.Id, true)));
                await Reject<PlanningRuleException>(() => Choose(new(secondA.Id, current.Id, true), new(secondB.Id, current.Id, true)));
                plan = await Choose(new(secondA.Id, current.Id, true), new(thirdA.Id, current.Id, true));

                hod = await planning.GetForHod(default);
                var courseChoices = hod.Choices.Where(c => c.StudyProgramId == mixedCourses.Id).ToDictionary(c => c.Course);
                Check(courseChoices.Count == 2 && courseChoices[2].RecommendedGroupId == secondA.Id
                    && courseChoices[3].RecommendedGroupId == thirdA.Id, "Завкафедры видит обе рекомендации на текущий семестр");
                await Reject<ArgumentException>(() => Save(new(mixedCourses.Id, secondA.Id, null, 2),
                    new(mixedCourses.Id, secondB.Id, "Дубликат курса", 2)));
                await Reject<PlanningRuleException>(() => Save(new HodProfileDecisionRequest(mixedCourses.Id, thirdB.Id, "Другой курс", 2)));
                hod = await Save(new(mixedCourses.Id, secondB.Id, "Замена внутри второго курса", 2),
                    new(mixedCourses.Id, thirdA.Id, null, 3));
                Check(await db.GroupParticipationDecisions.CountAsync(d => d.StudyProgramId == mixedCourses.Id
                    && d.SemesterId == current.Id) == 2, "Оба решения сохранены в одном профиле");
                var slotIds = await db.Testings.Where(t => t.GroupId == thirdA.Id)
                    .OrderBy(t => t.Id).Select(t => t.Id).ToArrayAsync();
                hod = await Save(new HodProfileDecisionRequest(mixedCourses.Id, null, "Отмена только второго курса", 2));
                Check(slotIds.Length == 2 && (await db.Testings.Where(t => t.GroupId == thirdA.Id)
                    .OrderBy(t => t.Id).Select(t => t.Id).ToArrayAsync()).SequenceEqual(slotIds)
                    && !await db.Testings.AnyAsync(t => t.GroupId == secondB.Id),
                    "Отмена второго курса не затрагивает тестирования третьего");
                Check((await disciplines.GetGroupsAsync(current.Id)).Any(g => g.GroupId == thirdA.Id),
                    "После независимых подтверждений группа доступна на выборе дисциплин");

                var departmentFirst = Bachelor("251-711");
                var departmentSecond = Bachelor("251-712");
                var withoutRecommendation = new StudyProgram
                {
                    Name = "Выбор кафедры без рекомендации", DepartmentId = department.Id,
                    StudyGroups = [departmentFirst, departmentSecond]
                };
                db.StudyPrograms.Add(withoutRecommendation);
                await db.SaveChangesAsync();
                hod = await planning.GetForHod(default);
                Check(hod.Choices.Single(c => c.StudyProgramId == withoutRecommendation.Id).RecommendedGroupId is null,
                    "Для ручного выбора ЛПР ещё не рекомендовал группу");
                hod = await Save(new HodProfileDecisionRequest(withoutRecommendation.Id, departmentFirst.Id, "", 2));
                Check(await db.GroupParticipationDecisions.AnyAsync(d => d.StudyProgramId == withoutRecommendation.Id
                    && d.SelectedGroupId == departmentFirst.Id && d.RecommendedGroupId == null && d.Reason == null)
                    && await db.Testings.CountAsync(t => t.GroupId == departmentFirst.Id && t.SemesterId == current.Id) == 2,
                    "Первый выбор кафедры без рекомендации сохраняется без причины и создаёт места для дисциплин");
                hod = await Save(new HodProfileDecisionRequest(withoutRecommendation.Id, null, null, 2));
                Check(!await db.Testings.AnyAsync(t => t.GroupId == departmentFirst.Id),
                    "Снятие собственного выбора до начала работы не требует причины без рекомендации ЛПР");
                Console.WriteLine("PASS HOD: миграции, область кафедры, замена/отказ, архив, циклы, дисциплины и версии (MySQL)");
            }
            finally { await db.Database.EnsureDeletedAsync(); }
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static async Task Reject<T>(Func<Task> action) where T : Exception
    {
        try { await action(); } catch (T) { return; }
        throw new Exception($"Ожидалось исключение {typeof(T).Name}");
    }
    private sealed class Actor(int id, int departmentId) : ICurrentUserProvider
    {
        public int? UserId => id;
        public int? DepartmentId => departmentId;
        public int? FacultyId => null;
    }
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);
    }
}
