using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Application.DTOs;
using KnowledgeApp.Application.DTOs.Documents;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using KnowledgeApp.Infrastructure.Storage;
using KnowledgeApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text;
using System.Text.Json;

namespace KnowledgeApp.Application.Services;

public sealed class AnalyticalReportService
{
    private const string PdfContentType = "application/pdf";
    private const string HistoricalSourceFileName = "Исходный_аналитический_отчёт_2023-2024.pdf";
    private const string HistoricalGeneratedFileName = "Сводный_аналитический_отчёт_2023-2024.pdf";
    private readonly KnowledgeTestDbContext _context;
    private readonly IFileStorage _storage;
    private readonly OrderPdfGenerator _orderPdf;
    private readonly OrderRepository _orders;
    private readonly IPdfGeneratorService _pdfGenerator;
    private readonly IStudentDirectoryClient _studentDirectory;
    private readonly ILogger<AnalyticalReportService> _logger;

    public AnalyticalReportService(
        KnowledgeTestDbContext context,
        IFileStorage storage,
        IPdfGeneratorService pdfGenerator,
        OrderPdfGenerator orderPdf,
        OrderRepository orders,
        IStudentDirectoryClient studentDirectory,
        ILogger<AnalyticalReportService> logger)
    {
        _context = context;
        _storage = storage;
        _orderPdf = orderPdf;
        _orders = orders;
        _pdfGenerator = pdfGenerator;
        _studentDirectory = studentDirectory;
        _logger = logger;
    }

    public async Task<AnalyticalReportFilterOptionsDto> GetFilterOptions(
        CancellationToken cancellationToken)
    {
        var currentDate = AcademicPeriod.MoscowToday();
        var currentPeriod = AcademicPeriod.GetCurrentPeriod(currentDate);
        var currentSemester = (await _context.Semesters.AsNoTracking()
                .Where(item => item.SemesterPart == currentPeriod.SemesterPart)
                .ToListAsync(cancellationToken))
            .FirstOrDefault(item => AcademicPeriod.IsCurrentSemester(
                item.SemesterYear, item.SemesterPart, item.YearPart, currentDate));

        var availableData = GetAvailableDataQuery();

        var candidates = await availableData
            .Select(testing => new
            {
                SemesterId = testing.SemesterId!.Value
            })
            .Distinct()
            .ToListAsync(cancellationToken);

        var reportSemesterIds = await _context.AnalyticalReportDocuments.AsNoTracking()
            .Where(item => item.FacultyId == null)
            .Select(item => item.SemesterId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var semesterIds = candidates.Select(item => item.SemesterId)
            .Concat(reportSemesterIds)
            .Concat(currentSemester is null ? Enumerable.Empty<int>() : new[] { currentSemester.Id })
            .Distinct()
            .ToList();
        var semesters = await _context.Semesters.AsNoTracking()
            .Where(item => semesterIds.Contains(item.Id))
            .ToListAsync(cancellationToken);

        return new AnalyticalReportFilterOptionsDto
        {
            Semesters = semesters
                .OrderByDescending(item => currentSemester is not null && item.Id == currentSemester.Id)
                .ThenByDescending(item => item.SemesterYear)
                .ThenByDescending(item => item.SemesterPart)
                .Select(item => new FilterOptionDto
                {
                    Value = item.Id.ToString(),
                    Label = currentSemester is not null && item.Id == currentSemester.Id
                        ? AcademicPeriod.FormatCurrentSemesterLabel(currentDate)
                        : PeriodLabel(item.SemesterYear, item.SemesterPart, item.YearPart)
                }).ToList(),
            CurrentSemesterId = currentSemester?.Id,
            CurrentSemesterLabel = AcademicPeriod.FormatCurrentSemesterLabel(currentDate)
        };
    }

    public async Task<List<AnalyticalReportDocumentDto>> GetReports(
        int? semesterId,
        CancellationToken cancellationToken)
    {
        ValidateFilterIds(null, semesterId);

        var rows = await (
                from document in _context.AnalyticalReportDocuments.AsNoTracking()
                join semester in _context.Semesters.AsNoTracking()
                    on document.SemesterId equals semester.Id
                join faculty in _context.Faculties.AsNoTracking()
                    on document.FacultyId equals (int?)faculty.Id into faculties
                from faculty in faculties.DefaultIfEmpty()
                where document.FacultyId == null
                    && (!semesterId.HasValue || document.SemesterId == semesterId.Value)
                orderby document.CreatedAt descending, document.Id descending
                select new
                {
                    Document = document,
                    semester.SemesterYear,
                    semester.SemesterPart,
                    semester.YearPart,
                    FacultyName = faculty == null ? null : faculty.FacultyName
                })
            .ToListAsync(cancellationToken);

        return rows.Select(row => ToDto(
            row.Document,
            row.FacultyName ?? "Все факультеты",
            PeriodLabel(row.SemesterYear, row.SemesterPart, row.YearPart))).ToList();
    }

    public async Task<AnalyticalReportDocumentDto> CreateReport(
        int semesterId,
        CancellationToken cancellationToken)
    {
        ValidateFilterIds(null, semesterId);

        var semester = await _context.Semesters.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == semesterId, cancellationToken)
            ?? throw new DocumentValidationException("Выбранный семестр не найден.");

        const string facultyName = "Все факультеты";

        var sections = await BuildSections(semesterId, null, cancellationToken);
        var rosterCounts = await GetRosterCounts(sections, cancellationToken);
        sections = sections.Select(section => WithRosterCount(
            section,
            rosterCounts.GetValueOrDefault(section.GroupName))).ToList();

        var createdAt = DateTime.UtcNow;
        var period = PeriodLabel(semester.SemesterYear, semester.SemesterPart, semester.YearPart);
        var order = await _context.Orders.AsNoTracking()
            .Where(item => item.SemesterId == semesterId && item.Status == OrderStatuses.Issued)
            .OrderByDescending(item => item.OrderDate)
            .ThenByDescending(item => item.CreatedAt)
            .Select(item => new
            {
                item.Number,
                item.Name,
                item.OrderDate,
                item.TestingStartDate,
                item.TestingEndDate,
                item.EducationControlDepartmentHead,
                item.EducationalMethodicalCenterHead
            })
            .FirstOrDefaultAsync(cancellationToken);
        var appendixDocuments = await BuildAppendixDocuments(
            semesterId,
            sections.Where(section => section.FacultyId.HasValue)
                .Select(section => section.FacultyId.GetValueOrDefault())
                .Distinct()
                .ToList(),
            cancellationToken);
        var pdf = _pdfGenerator.GenerateAnalyticalReportPdf(new AnalyticalReportPdfDto
        {
            Period = period,
            FacultyName = facultyName,
            GeneratedAt = createdAt,
            Sections = sections,
            OrderNumber = order?.Number,
            OrderDate = order?.OrderDate,
            OrderName = order?.Name,
            EducationControlDepartmentHead = order?.EducationControlDepartmentHead,
            EducationalMethodicalCenterHead = order?.EducationalMethodicalCenterHead,
            TestingStartDate = order?.TestingStartDate,
            TestingEndDate = order?.TestingEndDate,
            AppendixDocuments = appendixDocuments
        });

        var fileName = BuildFileName(semester.SemesterYear, semester.SemesterPart, facultyName);
        var fileKey = $"analytical-reports/{Guid.NewGuid():N}.pdf";
        await using var stream = new MemoryStream(pdf, writable: false);
        await _storage.SaveAsync(fileKey, stream, PdfContentType, cancellationToken);

        var document = new AnalyticalReportDocument
        {
            SemesterId = semesterId,
            FacultyId = null,
            CreatedAt = createdAt,
            FileKey = fileKey,
            FileName = fileName,
            GroupCount = sections.Select(section =>
                    (section.FacultyName, section.StudyProgramCode, section.GroupName))
                .Distinct().Count(),
            StudentCount = sections
                .GroupBy(section => (section.FacultyName, section.StudyProgramCode, section.GroupName))
                .Sum(group => group.First().RosterStudentCount ?? 0)
        };

        try
        {
            _context.AnalyticalReportDocuments.Add(document);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await DeleteQuietly(fileKey);
            throw;
        }

        return ToDto(document, facultyName, period);
    }

    private async Task<IReadOnlyList<AnalyticalReportAppendixDocumentDto>> BuildAppendixDocuments(
        int semesterId,
        IReadOnlyList<int> facultyIds,
        CancellationToken cancellationToken)
    {
        var documents = new List<AnalyticalReportAppendixDocumentDto>();
        var orders = await _context.Orders.AsNoTracking()
            .Where(item => item.SemesterId == semesterId && item.Status == OrderStatuses.Issued)
            .OrderBy(item => item.OrderDate)
            .ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.Number, item.Name, item.OrderDate, item.FileKey })
            .ToListAsync(cancellationToken);

        foreach (var order in orders)
        {
            var number = string.IsNullOrWhiteSpace(order.Number) ? string.Empty : $" №{order.Number.Trim()}";
            var title = $"Приказ{number} от {order.OrderDate:dd.MM.yyyy} «{order.Name}»";
            documents.Add(new AnalyticalReportAppendixDocumentDto
            {
                Title = title,
                Content = order.FileKey.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)
                    ? _orderPdf.Generate(await _orders.GetDetails(order.Id, cancellationToken)
                        ?? throw new DocumentNotFoundException("Приказ не найден"))
                    : await ReadStoredPdf(title, order.FileKey, cancellationToken)
                        ?? throw new StoredFileMissingException($"Файл «{title}» не найден в хранилище."),
                IsOrder = true
            });
        }

        if (facultyIds.Count == 0)
            return documents;

        var schedules = await (
                from schedule in _context.ScheduleDocuments.AsNoTracking()
                join faculty in _context.Faculties.AsNoTracking()
                    on schedule.FacultyId equals faculty.Id
                where schedule.SemesterId == semesterId && facultyIds.Contains(schedule.FacultyId)
                orderby faculty.FacultyName, schedule.UploadedAt, schedule.Id
                select new { schedule.Id, schedule.FacultyId, schedule.FileKey, faculty.FacultyName })
            .ToListAsync(cancellationToken);

        foreach (var schedule in schedules)
        {
            var title = $"График проверки остаточных знаний обучающихся. {schedule.FacultyName}";
            var content = await ReadStoredPdf(title, schedule.FileKey, cancellationToken);
            if (content is null)
            {
                _logger.LogWarning("График {ScheduleId} за семестр {SemesterId} не добавлен в отчёт: PDF отсутствует в хранилище",
                    schedule.Id, semesterId);
                continue;
            }

            documents.Add(new AnalyticalReportAppendixDocumentDto
            {
                Title = title,
                Content = content,
                FacultyId = schedule.FacultyId
            });
        }

        return documents;
    }

    private async Task<Dictionary<string, int>> GetRosterCounts(
        IReadOnlyList<AnalyticalReportSectionDto> sections,
        CancellationToken cancellationToken)
    {
        var groupNames = sections.Select(section => section.GroupName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        using var concurrencyLimit = new SemaphoreSlim(4);
        var rosterCounts = await Task.WhenAll(groupNames.Select(async groupName =>
        {
            await concurrencyLimit.WaitAsync(cancellationToken);
            try
            {
                var studentNames = await _studentDirectory.GetStudentNamesAsync(groupName, cancellationToken);
                return new KeyValuePair<string, int>(
                    groupName,
                    studentNames.Count(name => !string.IsNullOrWhiteSpace(name)));
            }
            finally
            {
                concurrencyLimit.Release();
            }
        }));

        return rosterCounts.ToDictionary(
            item => item.Key,
            item => item.Value,
            StringComparer.OrdinalIgnoreCase);
    }

    private static AnalyticalReportSectionDto WithRosterCount(
        AnalyticalReportSectionDto section,
        int rosterStudentCount) =>
        new()
        {
            FacultyId = section.FacultyId,
            FacultyName = section.FacultyName,
            StudyProgramCode = section.StudyProgramCode,
            StudyProgramName = section.StudyProgramName,
            DepartmentName = section.DepartmentName,
            TeacherName = section.TeacherName,
            GroupName = section.GroupName,
            DisciplineName = section.DisciplineName,
            AssessmentType = section.AssessmentType,
            RosterStudentCount = rosterStudentCount,
            Students = section.Students
        };

    private async Task<byte[]?> ReadStoredPdf(
        string title,
        string fileKey,
        CancellationToken cancellationToken)
    {
        await using var source = await _storage.OpenReadAsync(fileKey, cancellationToken);
        if (source is null)
            return null;

        using var buffer = new MemoryStream();
        await source.CopyToAsync(buffer, cancellationToken);
        var content = buffer.ToArray();
        if (content.Length < 5 || Encoding.ASCII.GetString(content, 0, 5) != "%PDF-")
            throw new DocumentValidationException($"Файл «{title}» в хранилище не является PDF.");

        return content;
    }

    public async Task<AnalyticalReportDocumentDto> ImportHistoricalSourcePdf(
        Stream source,
        long fileLength,
        CancellationToken cancellationToken)
    {
        const long maxFileLength = 25L * 1024 * 1024;
        if (fileLength is <= 0 or > maxFileLength)
            throw new DocumentValidationException("Размер PDF должен быть от 1 байта до 25 МБ.");

        using var buffer = new MemoryStream((int)fileLength);
        await source.CopyToAsync(buffer, cancellationToken);
        var pdfBytes = buffer.ToArray();
        if (!pdfBytes.AsSpan().StartsWith("%PDF-"u8))
            throw new DocumentValidationException("Передан не PDF-файл.");

        const int semesterYear = 2024;
        const int semesterPart = 1;
        const int yearPart = 2;
        var period = PeriodLabel(semesterYear, semesterPart, yearPart);
        HistoricalReportAggregateDto aggregate;
        try
        {
            aggregate = HistoricalReportAggregateParser.Parse(pdfBytes, period);
        }
        catch (Exception exception) when (
            exception is iText.Kernel.Exceptions.PdfException or IOException or InvalidDataException)
        {
            throw new DocumentValidationException(exception is InvalidDataException
                ? exception.Message
                : "PDF-файл повреждён или не может быть прочитан.");
        }

        var semester = await _context.Semesters
            .OrderBy(item => item.Id)
            .FirstOrDefaultAsync(
                item => item.SemesterYear == semesterYear && item.SemesterPart == semesterPart,
                cancellationToken);
        if (semester is null)
        {
            semester = new Semester
            {
                SemesterYear = semesterYear,
                SemesterPart = semesterPart,
                YearPart = yearPart
            };
            _context.Semesters.Add(semester);
            await _context.SaveChangesAsync(cancellationToken);
        }
        else if (semester.YearPart != yearPart)
        {
            throw new DocumentConflictException("Для весеннего семестра 2023/2024 года найден конфликт учебного периода.");
        }

        var existingDocument = await _context.AnalyticalReportDocuments
            .SingleOrDefaultAsync(document =>
                document.SemesterId == semester.Id &&
                document.FacultyId == null &&
                (document.AggregateDataJson != null ||
                 document.FileName == HistoricalSourceFileName),
                cancellationToken);
        var createdAt = DateTime.UtcNow;
        var fileKey = $"analytical-reports/{Guid.NewGuid():N}.pdf";
        var generatedPdf = _pdfGenerator.GenerateHistoricalAggregateReportPdf(aggregate);
        await using var pdfStream = new MemoryStream(generatedPdf, writable: false);
        await _storage.SaveAsync(fileKey, pdfStream, PdfContentType, cancellationToken);

        var document = existingDocument ?? new AnalyticalReportDocument
        {
            SemesterId = semester.Id,
        };
        var previousFileKey = document.FileKey;
        document.FacultyId = null;
        document.CreatedAt = createdAt;
        document.FileKey = fileKey;
        document.FileName = HistoricalGeneratedFileName;
        document.GroupCount = aggregate.TotalGroupCount;
        document.StudentCount = aggregate.TotalRosterCount;
        document.AggregateDataJson = JsonSerializer.Serialize(aggregate);

        try
        {
            if (existingDocument is null)
                _context.AnalyticalReportDocuments.Add(document);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await DeleteQuietly(fileKey);
            throw;
        }

        if (!string.IsNullOrEmpty(previousFileKey) &&
            !string.Equals(previousFileKey, fileKey, StringComparison.Ordinal))
            await DeleteQuietly(previousFileKey);

        return ToDto(
            document,
            "Все факультеты",
            period);
    }

    public async Task<DocumentFileDto> OpenFile(int id, CancellationToken cancellationToken)
    {
        var document = await _context.AnalyticalReportDocuments.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new DocumentNotFoundException("Сводный отчёт не найден.");
        var stream = await _storage.OpenReadAsync(document.FileKey, cancellationToken)
            ?? throw new StoredFileMissingException("Файл сводного отчёта не найден в хранилище.");

        return new DocumentFileDto
        {
            Content = stream,
            FileName = document.FileName,
            ContentType = PdfContentType
        };
    }

    public async Task DeleteReport(int id, CancellationToken cancellationToken)
    {
        var reports = _context.AnalyticalReportDocuments.Where(item => item.Id == id && item.FacultyId == null);
        var document = await reports.AsNoTracking().SingleOrDefaultAsync(cancellationToken)
            ?? throw new DocumentNotFoundException("Сводный отчёт не найден.");
        if (IsImportedSource(document))
            throw new DocumentConflictException("Импортированный исторический отчёт нельзя удалить.");

        // Keep the record if storage fails; deleting an already missing object is safe on retry.
        await _storage.DeleteAsync(document.FileKey, cancellationToken);
        await reports.ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<List<AnalyticalReportSectionDto>> BuildSections(
        int semesterId,
        int? facultyId,
        CancellationToken cancellationToken)
    {
        var testingRows = await (
                from testing in _context.Testings.AsNoTracking()
                join studyGroup in _context.StudyGroups.AsNoTracking()
                    on testing.GroupId equals studyGroup.Id
                join program in _context.StudyPrograms.AsNoTracking()
                    on studyGroup.StudyProgramId equals program.Id
                join discipline in _context.Disciplines.AsNoTracking()
                    on testing.DisciplineId equals (int?)discipline.Id
                join department in _context.Departments.AsNoTracking()
                    on program.DepartmentId equals (int?)department.Id into departments
                from department in departments.DefaultIfEmpty()
                join faculty in _context.Faculties.AsNoTracking()
                    on department.FacultyId equals (int?)faculty.Id into faculties
                from faculty in faculties.DefaultIfEmpty()
                where testing.SemesterId == semesterId
                    && (facultyId == null || department.FacultyId == facultyId.Value)
                    && ((testing.ReportId != null &&
                         _context.ReportAssessmentResults.Any(result => result.ReportId == testing.ReportId)) ||
                        _context.TestingStudentResults.Any(result => result.TestingId == testing.Id))
                let disciplineDepartment = discipline.Department
                select new
                {
                    TestingId = testing.Id,
                    testing.ReportId,
                    testing.GroupId,
                    DisciplineId = discipline.Id,
                    FacultyId = faculty == null ? (int?)null : faculty.Id,
                    FacultyName = faculty == null ? null : faculty.FacultyName,
                    ProgramCode = program.CypherOfTheDirection,
                    ProgramName = program.Name,
                    DepartmentName = disciplineDepartment != null
                        ? disciplineDepartment.Name
                        : department == null ? null : department.Name,
                    GroupName = studyGroup.GroupNumber,
                    DisciplineName = discipline.Name
                })
            .ToListAsync(cancellationToken);

        if (testingRows.Count == 0)
            return [];

        var disciplineIds = testingRows.Select(item => item.DisciplineId).Distinct().ToList();
        var teacherRows = await _context.DisciplineTeachers.AsNoTracking()
            .Where(item => item.DisciplineId.HasValue && disciplineIds.Contains(item.DisciplineId.Value))
            .Select(item => new
            {
                DisciplineId = item.DisciplineId.GetValueOrDefault(),
                TeacherName = item.ResponsibleTeacher == null ? null : item.ResponsibleTeacher.Name
            })
            .ToListAsync(cancellationToken);
        var teacherNamesByDiscipline = teacherRows
            .Where(item => !string.IsNullOrWhiteSpace(item.TeacherName))
            .GroupBy(item => item.DisciplineId)
            .ToDictionary(
                group => group.Key,
                group => string.Join(", ", group
                    .Select(item => item.TeacherName!)
                    .Distinct(StringComparer.CurrentCultureIgnoreCase)
                    .OrderBy(name => name, StringComparer.CurrentCulture)));

        var reportIds = testingRows.Where(item => item.ReportId.HasValue)
            .Select(item => item.ReportId!.Value).Distinct().ToList();
        var testingIds = testingRows.Select(item => item.TestingId).ToList();
        var interimResults = await _context.ReportAssessmentResults.AsNoTracking()
            .Where(item => reportIds.Contains(item.ReportId))
            .Select(item => new
            {
                item.ReportId,
                item.StudentNumber,
                item.StudentName,
                item.AssessmentValue
            })
            .ToListAsync(cancellationToken);
        var testingResults = await _context.TestingStudentResults.AsNoTracking()
            .Where(item => testingIds.Contains(item.TestingId))
            .OrderBy(item => item.RetrievedAt)
            .Select(item => new
            {
                item.TestingId,
                item.StudentNumber,
                item.StudentName,
                item.ResultValue
            })
            .ToListAsync(cancellationToken);
        var assessmentTypes = await _context.Reports.AsNoTracking()
            .Where(item => reportIds.Contains(item.Id))
            .Select(item => new { item.Id, item.AssessmentType })
            .ToDictionaryAsync(item => item.Id, item => item.AssessmentType, cancellationToken);
        var interimByReport = interimResults.GroupBy(item => item.ReportId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var testingResultsById = testingResults.GroupBy(item => item.TestingId)
            .ToDictionary(group => group.Key, group => group.ToList());

        return testingRows
            .GroupBy(item => new { item.GroupId, item.DisciplineId, item.ReportId })
            .Select(group =>
            {
                var testings = group.ToList();
                var reportId = group.Key.ReportId;
                var gradeRows = reportId.HasValue && interimByReport.TryGetValue(reportId.Value, out var grades)
                    ? grades
                    : [];
                var resultRows = testings
                    .SelectMany(testing => testingResultsById.TryGetValue(testing.TestingId, out var results)
                        ? results
                        : [])
                    .GroupBy(item => item.StudentNumber)
                    .Select(results => results.Last())
                    .ToList();
                var students = gradeRows.Select(item => item.StudentNumber)
                    .Concat(resultRows.Select(item => item.StudentNumber))
                    .Distinct()
                    .OrderBy(number => number)
                    .Select(number =>
                    {
                        var grade = gradeRows.FirstOrDefault(item => item.StudentNumber == number);
                        var result = resultRows.FirstOrDefault(item => item.StudentNumber == number);
                        return new AnalyticalStudentResultDto
                        {
                            StudentNumber = number,
                            StudentName = grade?.StudentName ?? result?.StudentName ?? string.Empty,
                            InterimAssessment = grade?.AssessmentValue,
                            TestingResult = result?.ResultValue
                        };
                    })
                    .ToList();

                var first = testings[0];
                var assessmentType = reportId.HasValue &&
                    assessmentTypes.TryGetValue(reportId.Value, out var savedType) &&
                    !string.IsNullOrWhiteSpace(savedType)
                        ? savedType
                        : InterimAssessmentTypeClassifier.Classify(gradeRows.Select(item => item.AssessmentValue));

                return new AnalyticalReportSectionDto
                {
                    FacultyId = first.FacultyId,
                    FacultyName = first.FacultyName ?? "Факультет не указан",
                    StudyProgramCode = first.ProgramCode ?? string.Empty,
                    StudyProgramName = first.ProgramName,
                    DepartmentName = first.DepartmentName ?? "Кафедра не указана",
                    TeacherName = teacherNamesByDiscipline.TryGetValue(first.DisciplineId, out var teacherNames)
                        ? teacherNames
                        : "Не назначен",
                    GroupName = first.GroupName,
                    DisciplineName = first.DisciplineName,
                    AssessmentType = AssessmentTypeLabel(assessmentType),
                    Students = students
                };
            })
            .OrderBy(section => section.FacultyName)
            .ThenBy(section => section.GroupName)
            .ThenBy(section => section.DisciplineName)
            .ToList();
    }

    private IQueryable<Testing> GetAvailableDataQuery() =>
        _context.Testings.AsNoTracking()
            .Where(testing => testing.SemesterId != null && testing.DisciplineId != null &&
                ((testing.ReportId != null &&
                  _context.ReportAssessmentResults.Any(result => result.ReportId == testing.ReportId)) ||
                 _context.TestingStudentResults.Any(result => result.TestingId == testing.Id)));

    private static string AssessmentTypeLabel(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "exam" => "Экзамен",
            "credit" => "Зачёт",
            "mixed" => "Смешанный тип",
            "unknown" or null or "" => "Не определён",
            _ => value
        };

    private static string PeriodLabel(int semesterYear, int semesterPart, int yearPart)
    {
        var academicYear = AcademicPeriod.FormatAcademicYear(semesterYear, semesterPart, yearPart)
            ?? "учебный год не указан";
        var season = semesterPart == 1 ? "весенний" : "осенний";
        return $"{season} семестр {academicYear} учебного года";
    }

    private static string BuildFileName(int semesterYear, int semesterPart, string facultyName)
    {
        var season = semesterPart == 1 ? "весенний" : "осенний";
        var safeFaculty = new string(facultyName
            .Select(character => char.IsControl(character) || "<>:\"/\\|?*".Contains(character)
                ? '_'
                : character)
            .ToArray())
            .Trim(' ', '.');
        if (safeFaculty.Length == 0)
            safeFaculty = "Все_факультеты";
        return $"Сводный_аналитический_отчёт_{safeFaculty}_{season}_{semesterYear}.pdf";
    }

    private static AnalyticalReportDocumentDto ToDto(
        AnalyticalReportDocument document,
        string facultyName,
        string period) =>
        new(
            document.Id,
            document.SemesterId,
            document.FacultyId,
            facultyName,
            period,
            new DateTimeOffset(DateTime.SpecifyKind(document.CreatedAt, DateTimeKind.Utc)),
            document.FileName,
            document.GroupCount,
            document.StudentCount,
            IsImportedSource(document));

    private static bool IsImportedSource(AnalyticalReportDocument document) =>
        document.AggregateDataJson is not null ||
        string.Equals(document.FileName, HistoricalSourceFileName, StringComparison.Ordinal);

    private async Task DeleteQuietly(string key)
    {
        try
        {
            await _storage.DeleteAsync(key);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось удалить объект {Key} из хранилища", key);
        }
    }

    private static void ValidateFilterIds(int? facultyId, int? semesterId)
    {
        if (facultyId is <= 0 || semesterId is <= 0)
            throw new DocumentValidationException("Некорректный факультет или семестр.");
    }
}
