using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using KnowledgeApp.Application.Services;
using KnowledgeApp.Infrastructure.Entities;
using KnowledgeApp.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.IntegrationTests.Workflow;

public sealed class TestingHistoryApiTests(KnowledgeAppFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task TemplateCanBeUploadedByLprAndIsRejectedForTeacher()
    {
        await using (var db = Factory.CreateDbContext())
        {
            var today = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Europe/Moscow");
            var year = today.Month == 1 ? today.Year - 1 : today.Year;
            var part = today.Month is >= 2 and <= 7 ? 1 : 2;
            if (!await db.Semesters.AnyAsync(s => s.SemesterYear == year && s.SemesterPart == part))
                db.Semesters.Add(new Semester { SemesterYear = year, SemesterPart = part, YearPart = 3 - part });
            db.StudyGroups.Add(new StudyGroup { GroupNumber = "241-361", StudyProgramId = TestSeed.WebProgramId });
            await db.SaveChangesAsync();
        }

        using var template = await Client.GetAsync("groupsTesting/history/template");
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        Assert.Equal(TestingHistoryWorkbook.ContentType, template.Content.Headers.ContentType?.MediaType);
        var bytes = await template.Content.ReadAsByteArrayAsync();

        using var denied = await Upload("teacher", bytes);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var uploaded = await Upload("lpr", bytes);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        Assert.Equal(new TestingHistoryImportResult(1, 0), await uploaded.Content.ReadFromJsonAsync<TestingHistoryImportResult>());
        using var repeated = await Upload("lpr", bytes);
        Assert.Equal(new TestingHistoryImportResult(0, 1), await repeated.Content.ReadFromJsonAsync<TestingHistoryImportResult>());
    }

    private async Task<HttpResponseMessage> Upload(string role, byte[] workbook)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "groupsTesting/history");
        request.Headers.Add("X-Mock-Role", role);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(workbook);
        file.Headers.ContentType = new MediaTypeHeaderValue(TestingHistoryWorkbook.ContentType);
        form.Add(file, "file", "example.xlsx");
        request.Content = form;
        return await Client.SendAsync(request);
    }
}
