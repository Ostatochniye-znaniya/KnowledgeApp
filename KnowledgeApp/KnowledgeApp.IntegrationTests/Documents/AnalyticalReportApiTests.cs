using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KnowledgeApp.API.Seeding;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Application.Services;
using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Infrastructure.Entities;
using KnowledgeApp.Infrastructure.Storage;
using KnowledgeApp.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;

namespace KnowledgeApp.IntegrationTests.Documents;

[Collection(IntegrationCollection.Name)]
public sealed class AnalyticalReportApiTests : IntegrationTestBase, IClassFixture<MinioFixture>
{
    private readonly MinioFixture _minio;
    private readonly string _bucket = $"analytical-reports-{Guid.NewGuid():N}";

    public AnalyticalReportApiTests(KnowledgeAppFactory factory, MinioFixture minio) : base(factory)
    {
        _minio = minio;
    }

    [Fact]
    public async Task GetAnalyticalReportFilters_OffersCurrentSemesterWithoutData()
    {
        var currentSemesterId = await EnsureCurrentSemesterExists();

        using var response = await Client.GetAsync("LprReports/GetAnalyticalReportFilters");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var filters = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(currentSemesterId, filters.GetProperty("currentSemesterId").GetInt32());
        Assert.Contains(filters.GetProperty("semesters").EnumerateArray(),
            option => option.GetProperty("value").GetString() == currentSemesterId.ToString());
    }

    [Fact]
    public async Task CreateReport_GeneratesPartialPdfWhenSemesterHasNoResults()
    {
        var currentSemesterId = await EnsureCurrentSemesterExists();
        using var client = await CreateAuthedClientWithMinio();

        using var createResponse = await client.PostAsJsonAsync("LprReports/CreateAnalyticalReport", new
        {
            semesterId = currentSemesterId
        });

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, created.GetProperty("groupCount").GetInt32());
        Assert.Equal(0, created.GetProperty("studentCount").GetInt32());

        using var downloadResponse = await client.GetAsync(
            $"LprReports/DownloadAnalyticalReport/{created.GetProperty("id").GetInt32()}");
        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
        var pdf = await downloadResponse.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
        var pdfText = ReadPdfText(pdf);
        Assert.Contains("За выбранный семестр нет данных о результатах проверки.", pdfText);
        Assert.DoesNotContain("во исполнение Приказа", pdfText);
        Assert.DoesNotContain("Приложение", pdfText);
    }

    [Fact]
    public async Task DeleteAnalyticalReport_RemovesItsRecordAndPdfFromMinioOnlyForLpr()
    {
        var semesterId = await EnsureCurrentSemesterExists();
        using var client = await CreateAuthedClientWithMinio();
        using var createResponse = await client.PostAsJsonAsync("LprReports/CreateAnalyticalReport", new { semesterId });
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var reportId = created.GetProperty("id").GetInt32();

        await using var db = Factory.CreateDbContext();
        var key = await db.AnalyticalReportDocuments.Where(report => report.Id == reportId)
            .Select(report => report.FileKey).SingleAsync();
        using var storage = new S3FileStorage(_minio.CreateOptions(_bucket), NullLogger<S3FileStorage>.Instance);
        var deletePath = $"LprReports/DeleteAnalyticalReport/{reportId}";

        using var teacherRequest = new HttpRequestMessage(HttpMethod.Delete, deletePath);
        teacherRequest.Headers.Add("X-Mock-Role", "Teacher");
        using var forbidden = await client.SendAsync(teacherRequest);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        await using (var originalPdf = await storage.OpenReadAsync(key))
            Assert.NotNull(originalPdf);
        Assert.True(await db.AnalyticalReportDocuments.AnyAsync(report => report.Id == reportId));

        using var lprRequest = new HttpRequestMessage(HttpMethod.Delete, deletePath);
        lprRequest.Headers.Add("X-Mock-Role", "Lpr");
        using var deleted = await client.SendAsync(lprRequest);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(await db.AnalyticalReportDocuments.AnyAsync(report => report.Id == reportId));
        await using var deletedPdf = await storage.OpenReadAsync(key);
        Assert.Null(deletedPdf);

        using var download = await client.GetAsync($"LprReports/DownloadAnalyticalReport/{reportId}");
        Assert.Equal(HttpStatusCode.NotFound, download.StatusCode);
        using var repeatedDelete = await client.DeleteAsync(deletePath);
        Assert.Equal(HttpStatusCode.NotFound, repeatedDelete.StatusCode);
    }

    [Fact]
    public async Task CreateReport_DoesNotReuseImportedPdfWhenDatabaseHasNoResults()
    {
        var semesterId = await EnsureCurrentSemesterExists();
        using var client = await CreateAuthedClientWithMinio();
        var sourcePdf = CreateMarkerPdf("IMPORTED_PDF_SOURCE_MARKER");
        var sourceKey = $"analytical-reports/{Guid.NewGuid():N}.pdf";
        using var storage = new S3FileStorage(_minio.CreateOptions(_bucket), NullLogger<S3FileStorage>.Instance);
        await storage.SaveAsync(sourceKey, new MemoryStream(sourcePdf), "application/pdf");

        int sourceDocumentId;
        await using (var db = Factory.CreateDbContext())
        {
            var sourceDocument = new AnalyticalReportDocument
            {
                SemesterId = semesterId,
                CreatedAt = DateTime.UtcNow,
                FileKey = sourceKey,
                FileName = "Исходный_аналитический_отчёт_2023-2024.pdf",
                AggregateDataJson = "{\"source\":\"imported-pdf\"}"
            };
            db.AnalyticalReportDocuments.Add(sourceDocument);
            await db.SaveChangesAsync();
            sourceDocumentId = sourceDocument.Id;
        }

        using var createResponse = await client.PostAsJsonAsync("LprReports/CreateAnalyticalReport", new
        {
            semesterId
        });

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var reportId = created.GetProperty("id").GetInt32();
        Assert.NotEqual(sourceDocumentId, reportId);
        Assert.False(created.GetProperty("isImportedSource").GetBoolean());

        using var downloadResponse = await client.GetAsync($"LprReports/DownloadAnalyticalReport/{reportId}");
        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
        var pdf = await downloadResponse.Content.ReadAsByteArrayAsync();
        var pdfText = ReadPdfText(pdf);
        Assert.DoesNotContain("IMPORTED_PDF_SOURCE_MARKER", pdfText);

        using var deleteSource = await client.DeleteAsync($"LprReports/DeleteAnalyticalReport/{sourceDocumentId}");
        Assert.Equal(HttpStatusCode.Conflict, deleteSource.StatusCode);
        await using var storedSource = await storage.OpenReadAsync(sourceKey);
        Assert.NotNull(storedSource);
    }

    [Fact]
    public async Task CreateReport_PersistsPdfAndReturnsItInFilteredList()
    {
        int semesterId;
        int facultyId;
        var orderPdf = CreateMarkerPdf("ORDER_APPENDIX_MARKER");
        var schedulePdf = CreateMarkerPdf("SCHEDULE_APPENDIX_MARKER");
        var teacherPdf = CreateMarkerPdf("TEACHER_APPENDIX_MARKER");
        var orderKey = $"orders/{Guid.NewGuid():N}.pdf";
        var scheduleKey = $"schedules/{Guid.NewGuid():N}.pdf";
        var teacherReportKey = $"reports/{Guid.NewGuid():N}.pdf";
        using var storage = new S3FileStorage(_minio.CreateOptions(_bucket), NullLogger<S3FileStorage>.Instance);
        await storage.SaveAsync(orderKey, new MemoryStream(orderPdf), "application/pdf");
        await storage.SaveAsync(scheduleKey, new MemoryStream(schedulePdf), "application/pdf");
        await storage.SaveAsync(teacherReportKey, new MemoryStream(teacherPdf), "application/pdf");

        await using (var db = Factory.CreateDbContext())
        {
            await DevelopmentAssessmentDataSeeder.SeedAsync(db);
            semesterId = await db.Semesters
                .OrderByDescending(item => item.SemesterYear)
                .ThenByDescending(item => item.SemesterPart)
                .Select(item => item.Id)
                .FirstAsync();
            facultyId = await db.Faculties
                .Where(item => item.FacultyName == DevelopmentAssessmentDataSeeder.DemoFacultyName)
                .Select(item => item.Id)
                .SingleAsync();
            var semester = await db.Semesters.SingleAsync(item => item.Id == semesterId);
            var scheduledTesting = await db.Testings
                .Where(item => item.SemesterId == semesterId &&
                               item.Group!.StudyProgram!.Department!.FacultyId == facultyId)
                .OrderBy(item => item.Id)
                .FirstAsync();
            scheduledTesting.ScheduledDate = semester.SemesterPart == 1
                ? new DateTime(semester.SemesterYear, 3, 15)
                : new DateTime(semester.SemesterYear, 10, 15);
            scheduledTesting.ScheduledTime = new TimeSpan(9, 0, 0);
            scheduledTesting.Room = "101";

            var teacherReport = await db.Reports.OrderBy(item => item.Id).FirstAsync();
            teacherReport.FilePath = teacherReportKey;
            teacherReport.FileName = "teacher-report.pdf";
            teacherReport.UploadedAt = DateTime.UtcNow;
            teacherReport.Status = DocumentStatus.Pending;

            db.Orders.Add(new Order
            {
                Number = null,
                Name = "Integration order",
                Status = "draft",
                OrderDate = new DateOnly(2026, 12, 1),
                SemesterId = semesterId,
                EducationControlDepartmentHead = "Test",
                EducationalMethodicalCenterHead = "Test",
                InspectionSummaryDeadline = new DateOnly(2026, 12, 10),
                SurveySummaryDeadline = new DateOnly(2026, 12, 11),
                ElectronicReportDeadline = new DateOnly(2026, 12, 12),
                TestingStartDate = new DateOnly(2026, 12, 2),
                TestingEndDate = new DateOnly(2026, 12, 9),
                FileKey = orderKey,
                FileSize = orderPdf.Length,
                CreatedAt = DateTime.UtcNow
            });
            db.ScheduleDocuments.Add(new ScheduleDocument
            {
                FacultyId = facultyId,
                SemesterId = semesterId,
                FileKey = scheduleKey,
                FileName = "integration-schedule.pdf",
                FileSize = schedulePdf.Length,
                UploadedAt = DateTime.UtcNow,
                Status = DocumentStatus.Pending
            });

            var otherFaculty = new Faculty { FacultyName = "UNIVERSITY_UNION_FACULTY" };
            var otherDepartment = new Department
            {
                Name = "UNIVERSITY_UNION_DEPARTMENT",
                Faculty = otherFaculty
            };
            var otherProgram = new StudyProgram
            {
                Name = "University-wide test program",
                CypherOfTheDirection = "UNION-01",
                Department = otherDepartment
            };
            var otherGroup = new StudyGroup
            {
                GroupNumber = "UNION-TEST",
                StudyProgram = otherProgram
            };
            var otherDiscipline = new Discipline
            {
                Name = "UNIVERSITY_UNION_DISCIPLINE",
                Department = otherDepartment
            };
            var otherTesting = new Testing
            {
                Group = otherGroup,
                Discipline = otherDiscipline,
                SemesterId = semesterId,
                Status = "Completed"
            };
            db.Testings.Add(otherTesting);
            await db.SaveChangesAsync();

            db.TestingStudentResults.Add(new TestingStudentResult
            {
                TestingId = otherTesting.Id,
                StudentNumber = 900001,
                StudentName = "University-wide test student",
                ResultValue = "Зачёт",
                SourceSystem = "integration-test",
                RetrievedAt = DateTime.UtcNow
            });

            var oldSemesterId = await db.Semesters.Where(item => item.Id != semesterId)
                .OrderBy(item => item.Id)
                .Select(item => item.Id)
                .FirstAsync();
            db.ScheduleDocuments.AddRange(
                new ScheduleDocument
                {
                    FacultyId = otherFaculty.Id,
                    SemesterId = semesterId,
                    FileKey = $"schedules/{Guid.NewGuid():N}.pdf",
                    FileName = "missing-schedule.pdf",
                    FileSize = schedulePdf.Length,
                    UploadedAt = DateTime.UtcNow,
                    Status = DocumentStatus.Pending
                },
                new ScheduleDocument
                {
                    FacultyId = otherFaculty.Id,
                    SemesterId = oldSemesterId,
                    FileKey = scheduleKey,
                    FileName = "old-schedule.pdf",
                    FileSize = schedulePdf.Length,
                    UploadedAt = DateTime.UtcNow,
                    Status = DocumentStatus.Pending
                },
                new ScheduleDocument
                {
                    Faculty = new Faculty { FacultyName = "FACULTY_WITHOUT_RESULTS" },
                    SemesterId = semesterId,
                    FileKey = scheduleKey,
                    FileName = "unreported-faculty-schedule.pdf",
                    FileSize = schedulePdf.Length,
                    UploadedAt = DateTime.UtcNow,
                    Status = DocumentStatus.Pending
                });
            await db.SaveChangesAsync();
        }

        using var client = await CreateAuthedClientWithMinio();
        using var filtersResponse = await client.GetAsync("LprReports/GetAnalyticalReportFilters");
        Assert.Equal(HttpStatusCode.OK, filtersResponse.StatusCode);
        var filters = await filtersResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(filters.GetProperty("semesters").EnumerateArray(),
            option => option.GetProperty("value").GetString() == semesterId.ToString());

        using var createResponse = await client.PostAsJsonAsync("LprReports/CreateAnalyticalReport", new
        {
            semesterId
        });

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var reportId = created.GetProperty("id").GetInt32();
        Assert.Equal("Все факультеты", created.GetProperty("facultyName").GetString());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("facultyId").ValueKind);
        Assert.Equal(3, created.GetProperty("groupCount").GetInt32());
        Assert.Equal(15, created.GetProperty("studentCount").GetInt32());

        using var listResponse = await client.GetAsync(
            $"LprReports/GetAnalyticalReports?semesterId={semesterId}");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var reports = await listResponse.Content.ReadFromJsonAsync<JsonElement[]>();
        var listed = Assert.Single(reports!, item => item.GetProperty("id").GetInt32() == reportId);
        Assert.Equal(reportId, listed.GetProperty("id").GetInt32());

        using var downloadResponse = await client.GetAsync($"LprReports/DownloadAnalyticalReport/{reportId}");
        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
        Assert.Equal("application/pdf", downloadResponse.Content.Headers.ContentType?.MediaType);
        var pdf = await downloadResponse.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
        var pdfText = ReadPdfText(pdf);
        Assert.DoesNotContain("Отчет о проверке остаточных знаний", pdfText);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(pdfText, "График проверки остаточных знаний"));
        Assert.DoesNotContain("integration-schedule.pdf", pdfText);
        Assert.Contains("Приложение 1. Приказ от 01.12.2026", pdfText);
        Assert.DoesNotContain("Приказ №", pdfText);
        Assert.Contains("Приложение 2. Список используемых сокращений", pdfText);
        Assert.DoesNotContain("Таблица результаты проверки остаточных знаний", pdfText);
        Assert.Contains("Приложение 3. График проверки остаточных знаний", pdfText);
        Assert.Contains("UNIVERSITY_UNION_FACULTY", pdfText);
        Assert.Contains("ORDER_APPENDIX_MARKER", pdfText);
        Assert.Contains("SCHEDULE_APPENDIX_MARKER", pdfText);
        Assert.DoesNotContain("missing-schedule.pdf", pdfText);
        Assert.DoesNotContain("old-schedule.pdf", pdfText);
        Assert.DoesNotContain("FACULTY_WITHOUT_RESULTS", pdfText);
        Assert.DoesNotContain("TEACHER_APPENDIX_MARKER", pdfText);
        var approvalPosition = pdfText.LastIndexOf("Лист согласования", StringComparison.Ordinal);
        Assert.True(approvalPosition > pdfText.IndexOf("ORDER_APPENDIX_MARKER", StringComparison.Ordinal));
        Assert.True(approvalPosition > pdfText.IndexOf("SCHEDULE_APPENDIX_MARKER", StringComparison.Ordinal));
    }

    private static string ReadPdfText(byte[] pdf)
    {
        using var document = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfReader(new MemoryStream(pdf)));
        return string.Join(Environment.NewLine, Enumerable.Range(1, document.GetNumberOfPages())
            .Select(page => iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(document.GetPage(page))));
    }

    private static byte[] CreateMarkerPdf(string marker)
    {
        using var stream = new MemoryStream();
        using (var document = new iText.Layout.Document(
                   new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(stream))))
            document.Add(new iText.Layout.Element.Paragraph(marker));
        return stream.ToArray();
    }

    private async Task<int> EnsureCurrentSemesterExists()
    {
        var currentDate = AcademicPeriod.MoscowToday();
        var (semesterPart, academicYearStart) = AcademicPeriod.GetCurrentPeriod(currentDate);
        var semesterYear = academicYearStart + (semesterPart == 1 ? 1 : 0);
        var yearPart = semesterPart == 1 ? 2 : 1;

        await using var db = Factory.CreateDbContext();
        var semesters = await db.Semesters.ToListAsync();
        var semester = semesters.FirstOrDefault(item => AcademicPeriod.IsCurrentSemester(
            item.SemesterYear, item.SemesterPart, item.YearPart, currentDate));
        if (semester is not null)
            return semester.Id;

        var id = (semesters.Max(item => (int?)item.Id) ?? 0) + 1;
        db.Semesters.Add(new Semester
        {
            Id = id,
            SemesterYear = semesterYear,
            SemesterPart = semesterPart,
            YearPart = yearPart
        });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<HttpClient> CreateAuthedClientWithMinio()
    {
        var options = _minio.CreateOptions(_bucket);
        var factory = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<KnowledgeApp.Infrastructure.Storage.S3StorageOptions>();
            services.AddSingleton(options);
            services.RemoveAll<IStudentDirectoryClient>();
            services.AddScoped<IStudentDirectoryClient, DevelopmentStudentDirectoryClient>();
        }));
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"http://localhost{KnowledgeAppFactory.PathBase}/"),
            HandleCookies = true
        });
        await KnowledgeAppFactory.AuthenticateAsAsync(client);
        return client;
    }
}
