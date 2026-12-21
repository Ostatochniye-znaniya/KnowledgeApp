using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Infrastructure.Entities;
using KnowledgeApp.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using KnowledgeApp.Application.Interfaces;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace KnowledgeApp.IntegrationTests.Statistics;

/// <summary>
/// Statistics API contract: /Statistics/GetFilters, GetSummary, GetDepartmentDetails.
/// Auth via ICurrentUserProvider cookie (auth/me), same as Schedule/Report tests.
/// </summary>
public class StatisticsApiTests : IntegrationTestBase
{
    public StatisticsApiTests(KnowledgeAppFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task GetFilters_ReturnsSeededSemesters()
    {
        using var response = await Client.GetAsync("Statistics/GetFilters");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var semesters = json.GetProperty("semesters").EnumerateArray().ToList();
        Assert.NotEmpty(semesters);
        AssertFields(semesters[0], "id", "label", "isSpring");
        Assert.Contains(semesters, s => s.GetProperty("id").GetInt32() == TestSeed.CurrentSemesterId);
    }

    [Fact]
    public async Task GetReportProgress_CountsSubmittedAndSignedReportsForSemester()
    {
        await using (var db = Factory.CreateDbContext())
        {
            const int secondGroupId = 2;
            const int selectedDecisionId = 1;
            const int secondSelectedDecisionId = 2;
            const int unselectedDecisionId = 3;
            db.StudyGroups.Add(new StudyGroup
            {
                Id = secondGroupId,
                GroupNumber = "221-322",
                StudyProgramId = TestSeed.WebProgramId
            });
            db.GroupParticipationDecisions.AddRange(
                new GroupParticipationDecision
                {
                    Id = selectedDecisionId,
                    StudyProgramId = TestSeed.WebProgramId,
                    SemesterId = TestSeed.CurrentSemesterId,
                    Course = 1,
                    SelectedGroupId = TestSeed.WebGroupId,
                    DecidedAt = DateTime.UtcNow
                },
                new GroupParticipationDecision
                {
                    Id = secondSelectedDecisionId,
                    StudyProgramId = TestSeed.WebProgramId,
                    SemesterId = TestSeed.CurrentSemesterId,
                    Course = 2,
                    SelectedGroupId = secondGroupId,
                    DecidedAt = DateTime.UtcNow
                },
                new GroupParticipationDecision
                {
                    Id = unselectedDecisionId,
                    StudyProgramId = TestSeed.WebProgramId,
                    SemesterId = TestSeed.CurrentSemesterId,
                    Course = 3,
                    RecommendedGroupId = secondGroupId,
                    DecidedAt = DateTime.UtcNow
                });
            var signedReport = new Report
            {
                FilePath = "test-reports/signed.pdf",
                Status = DocumentStatus.Signed
            };
            var submittedReport = new Report
            {
                FilePath = "test-reports/pending.pdf",
                Status = DocumentStatus.Pending
            };
            db.Testings.AddRange(
                new Testing
                {
                    GroupId = TestSeed.WebGroupId,
                    SemesterId = TestSeed.CurrentSemesterId,
                    GroupParticipationDecisionId = selectedDecisionId,
                    Report = signedReport
                },
                new Testing
                {
                    GroupId = TestSeed.WebGroupId,
                    SemesterId = TestSeed.CurrentSemesterId,
                    GroupParticipationDecisionId = selectedDecisionId,
                    Report = submittedReport
                },
                new Testing
                {
                    GroupId = secondGroupId,
                    SemesterId = TestSeed.CurrentSemesterId,
                    GroupParticipationDecisionId = unselectedDecisionId,
                    Report = new Report
                    {
                        FilePath = "test-reports/not-selected.pdf",
                        Status = DocumentStatus.Pending
                    }
                });
            await db.SaveChangesAsync();
        }

        using var response = await Client.GetAsync(
            $"Statistics/GetReportProgress?semesterId={TestSeed.CurrentSemesterId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var progress = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(TestSeed.CurrentSemesterId, progress.GetProperty("semesterId").GetInt32());
        Assert.Equal(2, progress.GetProperty("selectedGroupCount").GetInt32());
        Assert.Equal(4, progress.GetProperty("expectedReports").GetInt32());
        Assert.Equal(2, progress.GetProperty("submittedReports").GetInt32());
        Assert.Equal(1, progress.GetProperty("signedReports").GetInt32());
    }

    [Fact]
    public async Task GetSummary_EmptySemester_IncludesGroupsWithoutTestings()
    {
        using var response = await Client.GetAsync(
            $"Statistics/GetSummary?semesterId=3&facultyId={TestSeed.ItFacultyId}&departmentId={TestSeed.IiitDepartmentId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, json.GetProperty("semesterId").GetInt32());
        AssertFields(json, "semesterId", "semesterLabel", "isSpring", "requiresPaperReports", "faculties");

        var faculties = json.GetProperty("faculties").EnumerateArray().ToList();
        Assert.NotEmpty(faculties);
        var dept = faculties[0].GetProperty("departments").EnumerateArray().Single();
        Assert.Equal(TestSeed.IiitDepartmentId, dept.GetProperty("id").GetInt32());
        Assert.Equal(1, dept.GetProperty("groupCount").GetInt32());
        Assert.Equal(2, dept.GetProperty("expectedReports").GetInt32());
        Assert.Equal(0, dept.GetProperty("submittedReports").GetInt32());
        var group = dept.GetProperty("studyPrograms")[0].GetProperty("groups")[0];
        Assert.Equal(TestSeed.WebGroupId, group.GetProperty("id").GetInt32());
        Assert.Equal("pending", group.GetProperty("eReportStatus").GetString());
        Assert.Equal("pending", group.GetProperty("pReportStatus").GetString());
        AssertTreeCounts(faculties[0], "departments");
    }

    [Fact]
    public async Task GetSummary_WithTestingAndOrder_ReturnsAggregatesAndPaperFlag()
    {
        await SeedStatisticsDataAsync(requiresPaperReports: false);

        using var response = await Client.GetAsync(
            $"Statistics/GetSummary?semesterId={TestSeed.CurrentSemesterId}&facultyId={TestSeed.ItFacultyId}&departmentId={TestSeed.IiitDepartmentId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(json.GetProperty("requiresPaperReports").GetBoolean());
        Assert.Equal(TestSeed.CurrentSemesterId, json.GetProperty("semesterId").GetInt32());

        var dept = json.GetProperty("faculties")[0].GetProperty("departments").EnumerateArray().Single();
        Assert.Equal(TestSeed.IiitDepartmentId, dept.GetProperty("id").GetInt32());
        Assert.Equal(1, dept.GetProperty("groupCount").GetInt32());
        Assert.Equal(2, dept.GetProperty("expectedReports").GetInt32());
        Assert.Equal(1, dept.GetProperty("eReportDone").GetInt32());
        Assert.Equal(0, dept.GetProperty("pReportDone").GetInt32());
        Assert.Equal(1, dept.GetProperty("submittedReports").GetInt32());
        AssertTreeCounts(json.GetProperty("faculties")[0], "departments");
    }

    [Fact]
    public async Task GetSummary_WithPaperRequiredOrder_SetsRequiresPaperReportsTrue()
    {
        await SeedStatisticsDataAsync(requiresPaperReports: true);

        using var response = await Client.GetAsync(
            $"Statistics/GetSummary?semesterId={TestSeed.CurrentSemesterId}&facultyId={TestSeed.ItFacultyId}&departmentId={TestSeed.IiitDepartmentId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("requiresPaperReports").GetBoolean());
    }

    [Fact]
    public async Task GetDepartmentDetails_ReturnsStudyProgramsAndGroupsMatchingSummary()
    {
        await SeedStatisticsDataAsync(requiresPaperReports: true);

        using var response = await Client.GetAsync(
            $"Statistics/GetDepartmentDetails?semesterId={TestSeed.CurrentSemesterId}&departmentId={TestSeed.IiitDepartmentId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(TestSeed.IiitDepartmentId, json.GetProperty("departmentId").GetInt32());
        Assert.True(json.GetProperty("requiresPaperReports").GetBoolean());

        var programs = json.GetProperty("studyPrograms").EnumerateArray().ToList();
        Assert.NotEmpty(programs);
        AssertFields(programs[0], "id", "name", "code", "groups", "groupCount", "expectedReports", "submittedReports");
        AssertTreeCounts(programs[0], "groups");
        using var summaryResponse = await Client.GetAsync(
            $"Statistics/GetSummary?semesterId={TestSeed.CurrentSemesterId}&departmentId={TestSeed.IiitDepartmentId}");
        summaryResponse.EnsureSuccessStatusCode();
        var summary = await summaryResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            summary.GetProperty("faculties")[0].GetProperty("departments")[0].GetProperty("studyPrograms").GetRawText(),
            json.GetProperty("studyPrograms").GetRawText());
    }

    [Fact]
    public async Task GetDepartmentDetails_WithoutDepartment_ReturnsBadRequest()
    {
        using var response = await Client.GetAsync(
            $"Statistics/GetDepartmentDetails?semesterId={TestSeed.CurrentSemesterId}&departmentId=0");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("Lpr")]
    [InlineData("Admin")]
    public async Task UniversityRoles_IgnoreOwnOrganizationalIdsButHonorExplicitFilters(string role)
    {
        await AuthenticateAsAsync(role);
        var summary = await Client.GetFromJsonAsync<JsonElement>("Statistics/GetSummary");
        Assert.Equal(new[] { TestSeed.ItFacultyId, TestSeed.BasicFacultyId },
            summary.GetProperty("faculties").EnumerateArray().Select(f => f.GetProperty("id").GetInt32()).Order().ToArray());
        var filtered = await Client.GetFromJsonAsync<JsonElement>(
            $"Statistics/GetSummary?facultyId={TestSeed.BasicFacultyId}");
        Assert.Equal(TestSeed.BasicFacultyId, Assert.Single(filtered.GetProperty("faculties").EnumerateArray()).GetProperty("id").GetInt32());
        using var details = await Client.GetAsync("Statistics/GetDepartmentDetails");
        Assert.Equal(HttpStatusCode.BadRequest, details.StatusCode);
    }

    [Fact]
    public async Task Dean_SeesAllOwnFacultyDepartmentsAndCannotExpandWithQuery()
    {
        await AuthenticateAsAsync("Rod");
        var summary = await Client.GetFromJsonAsync<JsonElement>(
            $"Statistics/GetSummary?facultyId={TestSeed.BasicFacultyId}");
        var faculty = Assert.Single(summary.GetProperty("faculties").EnumerateArray());
        Assert.Equal(TestSeed.ItFacultyId, faculty.GetProperty("id").GetInt32());
        Assert.Equal(new[] { TestSeed.IctDepartmentId, TestSeed.SmartDepartmentId, TestSeed.IiitDepartmentId },
            faculty.GetProperty("departments").EnumerateArray().Select(d => d.GetProperty("id").GetInt32()).Order().ToArray());
        var filtered = await Client.GetFromJsonAsync<JsonElement>(
            $"Statistics/GetSummary?departmentId={TestSeed.FbkDepartmentId}");
        Assert.All(filtered.GetProperty("faculties").EnumerateArray(),
            f => Assert.Empty(f.GetProperty("departments").EnumerateArray()));
        using var details = await Client.GetAsync($"Statistics/GetDepartmentDetails?departmentId={TestSeed.FbkDepartmentId}");
        Assert.Equal(HttpStatusCode.Forbidden, details.StatusCode);
    }

    [Theory]
    [InlineData("Hod")]
    [InlineData("department_responsible")]
    [InlineData("Teacher")]
    public async Task DepartmentRoles_CannotExpandScopeWithQuery(string role)
    {
        await AuthenticateAsAsync(role);
        var summary = await Client.GetFromJsonAsync<JsonElement>(
            $"Statistics/GetSummary?facultyId={TestSeed.BasicFacultyId}&departmentId={TestSeed.FbkDepartmentId}");
        var faculty = Assert.Single(summary.GetProperty("faculties").EnumerateArray());
        Assert.Equal(TestSeed.ItFacultyId, faculty.GetProperty("id").GetInt32());
        Assert.Equal(TestSeed.SmartDepartmentId, Assert.Single(faculty.GetProperty("departments").EnumerateArray()).GetProperty("id").GetInt32());
        using var details = await Client.GetAsync($"Statistics/GetDepartmentDetails?departmentId={TestSeed.FbkDepartmentId}");
        Assert.Equal(HttpStatusCode.Forbidden, details.StatusCode);
        var ownDetails = await Client.GetFromJsonAsync<JsonElement>("Statistics/GetDepartmentDetails");
        Assert.Equal(TestSeed.SmartDepartmentId, ownDetails.GetProperty("departmentId").GetInt32());
    }

    [Theory]
    [InlineData("Rod")]
    [InlineData("Hod")]
    public async Task MissingOrganizationalIds_ReturnForbiddenEvenWithQueryIds(string role)
    {
        using var application = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICurrentUserProvider>();
                services.AddSingleton<ICurrentUserProvider>(new FixedCurrentUser(
                    userId: role == "Rod" ? TestSeed.RodUserId : TestSeed.HodUserId,
                    facultyId: null,
                    departmentId: null));
            }));
        using var client = application.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"http://localhost{KnowledgeAppFactory.PathBase}/"),
            HandleCookies = true
        });
        // Seed + role cookie not required: provider is fixed; still need DB seeded via factory reset already done.
        using var summary = await client.GetAsync(
            $"Statistics/GetSummary?facultyId={TestSeed.ItFacultyId}&departmentId={TestSeed.IiitDepartmentId}");
        Assert.Equal(HttpStatusCode.Forbidden, summary.StatusCode);
        using var details = await client.GetAsync($"Statistics/GetDepartmentDetails?departmentId={TestSeed.IiitDepartmentId}");
        Assert.Equal(HttpStatusCode.Forbidden, details.StatusCode);
    }

    [Fact]
    public async Task MultipleTestings_CountGroupOnceAndIncludeUntestedGroupsAndEmptyPrograms()
    {
        await SeedStatisticsDataAsync(requiresPaperReports: true);
        await using (var db = Factory.CreateDbContext())
        {
            db.StudyGroups.Add(new StudyGroup { Id = 20, GroupNumber = "222-222", StudyProgramId = TestSeed.WebProgramId });
            db.StudyPrograms.Add(new StudyProgram { Id = 20, Name = "Без групп", DepartmentId = TestSeed.IiitDepartmentId });
            db.Disciplines.Add(new Discipline { Id = 51, Name = "Вторая дисциплина", DepartmentId = TestSeed.IiitDepartmentId });
            db.Testings.Add(new Testing
            {
                Id = 81, GroupId = TestSeed.WebGroupId, DisciplineId = 51,
                SemesterId = TestSeed.CurrentSemesterId, ReportId = 70
            });
            await db.SaveChangesAsync();
        }
        var summary = await Client.GetFromJsonAsync<JsonElement>(
            $"Statistics/GetSummary?semesterId={TestSeed.CurrentSemesterId}&departmentId={TestSeed.IiitDepartmentId}");
        var faculty = Assert.Single(summary.GetProperty("faculties").EnumerateArray());
        var department = Assert.Single(faculty.GetProperty("departments").EnumerateArray());
        Assert.Equal(2, department.GetProperty("groupCount").GetInt32());
        Assert.Equal(4, department.GetProperty("expectedReports").GetInt32());
        Assert.Equal(2, department.GetProperty("submittedReports").GetInt32());
        AssertTreeCounts(faculty, "departments");
        var programs = department.GetProperty("studyPrograms").EnumerateArray().ToList();
        Assert.Equal(0, programs.Single(p => p.GetProperty("id").GetInt32() == 20).GetProperty("expectedReports").GetInt32());
        var group = programs.Single(p => p.GetProperty("id").GetInt32() == TestSeed.WebProgramId).GetProperty("groups")[0];
        Assert.Equal("done", group.GetProperty("eReportStatus").GetString());
        Assert.Equal("done", group.GetProperty("pReportStatus").GetString());

        await using (var db = Factory.CreateDbContext())
        {
            db.Testings.Add(new Testing
            {
                Id = 82, GroupId = TestSeed.WebGroupId, DisciplineId = 50,
                SemesterId = TestSeed.CurrentSemesterId
            });
            await db.SaveChangesAsync();
        }
        var details = await Client.GetFromJsonAsync<JsonElement>(
            $"Statistics/GetDepartmentDetails?semesterId={TestSeed.CurrentSemesterId}&departmentId={TestSeed.IiitDepartmentId}");
        group = details.GetProperty("studyPrograms").EnumerateArray()
            .Single(p => p.GetProperty("id").GetInt32() == TestSeed.WebProgramId).GetProperty("groups")[0];
        Assert.Equal("pending", group.GetProperty("eReportStatus").GetString());
        Assert.Equal("pending", group.GetProperty("pReportStatus").GetString());
        Assert.Equal(2, group.GetProperty("expectedReports").GetInt32());
        Assert.Equal(0, group.GetProperty("submittedReports").GetInt32());
    }

    private static readonly string[] CountFields =
    [
        "groupCount", "expectedReports", "submittedReports", "eReportDone", "pReportDone", "eReportRemarks", "pReportRemarks"
    ];

    private static void AssertTreeCounts(JsonElement node, string? childrenName = null)
    {
        AssertFields(node, CountFields);
        Assert.Equal(2 * node.GetProperty("groupCount").GetInt32(), node.GetProperty("expectedReports").GetInt32());
        Assert.Equal(node.GetProperty("eReportDone").GetInt32() + node.GetProperty("pReportDone").GetInt32(),
            node.GetProperty("submittedReports").GetInt32());
        if (childrenName is null)
        {
            Assert.Equal(1, node.GetProperty("groupCount").GetInt32());
            return;
        }
        var children = node.GetProperty(childrenName).EnumerateArray().ToList();
        foreach (var field in CountFields)
            Assert.Equal(children.Sum(c => c.GetProperty(field).GetInt32()), node.GetProperty(field).GetInt32());
        var next = childrenName switch { "departments" => "studyPrograms", "studyPrograms" => "groups", _ => null };
        foreach (var child in children)
            AssertTreeCounts(child, next);
    }

    private async Task SeedStatisticsDataAsync(bool requiresPaperReports)
    {
        await using var db = Factory.CreateDbContext();

        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        db.Orders.Add(new Order
        {
            Id = 100,
            Name = "Тестовый приказ статистики",
            SemesterId = TestSeed.CurrentSemesterId,
            Status = "issued",
            RequiresPaperReports = requiresPaperReports,
            OrderDate = today,
            EducationControlDepartmentHead = "Иванов И. И.",
            EducationalMethodicalCenterHead = "Петров П. П.",
            InspectionSummaryDeadline = today.AddDays(30),
            SurveySummaryDeadline = today.AddDays(20),
            ElectronicReportDeadline = today.AddDays(25),
            TestingStartDate = today.AddDays(-10),
            TestingEndDate = today.AddDays(10),
            FileKey = "orders/test.docx",
            FileSize = 1024,
            CreatedAt = DateTime.UtcNow
        });

        db.Disciplines.Add(new Discipline
        {
            Id = 50,
            Name = "Сети и телекоммуникации",
            DepartmentId = TestSeed.IiitDepartmentId
        });

        db.Reports.Add(new Report
        {
            Id = 70,
            DisciplineId = 50,
            TeacherId = TestSeed.TeacherUserId,
            DoneInElectronicForm = true,
            DoneInPaperForm = requiresPaperReports,
            Status = DocumentStatus.Signed,
            FileName = "report.pdf",
            FilePath = "reports/report.pdf"
        });

        db.Testings.Add(new Testing
        {
            Id = 80,
            GroupId = TestSeed.WebGroupId,
            DisciplineId = 50,
            SemesterId = TestSeed.CurrentSemesterId,
            ReportId = 70,
            Status = "scheduled"
        });

        await db.SaveChangesAsync();
    }

    private static void AssertFields(JsonElement item, params string[] fields)
    {
        foreach (var field in fields)
            Assert.True(item.TryGetProperty(field, out _), $"Missing field «{field}»: {item}");
    }

    private sealed class FixedCurrentUser(int? userId, int? facultyId, int? departmentId) : ICurrentUserProvider
    {
        public int? UserId { get; } = userId;
        public int? FacultyId { get; } = facultyId;
        public int? DepartmentId { get; } = departmentId;
    }
}