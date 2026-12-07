using KnowledgeApp.Domain.Entities;
using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.Infrastructure.Repositories;

public class ReportDocumentRepository
{
    private readonly KnowledgeTestDbContext _context;

    public ReportDocumentRepository(KnowledgeTestDbContext context)
    {
        _context = context;
    }

    public Task<List<ReportDocumentModel>> GetSubmittedByFaculty(int facultyId, int? departmentId, DocumentStatus? status) =>
        GetSubmitted(facultyId, departmentId, status);

    public async Task<List<ReportDocumentModel>> GetSubmitted(int? facultyId, int? departmentId,
        DocumentStatus? status, CancellationToken cancellationToken = default)
    {
        var query = _context.Reports.AsNoTracking()
            .Where(r => r.FilePath != null && r.FilePath != "");

        if (facultyId.HasValue)
            query = query.Where(r => r.Discipline != null && r.Discipline.Department != null
                && r.Discipline.Department.FacultyId == facultyId);

        if (departmentId.HasValue)
            query = query.Where(r => r.Discipline!.DepartmentId == departmentId.Value);

        if (status.HasValue)
        {
            query = status.Value == DocumentStatus.Pending
                ? query.Where(r => r.Status == DocumentStatus.Pending || r.Status == null)
                : query.Where(r => r.Status == status.Value);
        }

        return await LoadModels(query, cancellationToken);
    }

    public async Task<ReportDocumentModel?> GetById(int reportId, CancellationToken cancellationToken = default)
    {
        var models = await LoadModels(_context.Reports.AsNoTracking().Where(r => r.Id == reportId), cancellationToken);
        return models.FirstOrDefault();
    }

    public Task<bool> IsAssignedToTeacher(int reportId, int teacherId, CancellationToken cancellationToken) =>
        _context.Testings.AnyAsync(t =>
            t.ReportId == reportId &&
            t.DisciplineId != null &&
            _context.DisciplineTeachers.Any(dt =>
                dt.DisciplineId == t.DisciplineId &&
                dt.ResponsibleTeacherId == teacherId),
            cancellationToken);

    public async Task<(bool Replaced, string? PreviousKey)> AttachFile(
        int reportId,
        string fileKey,
        string fileName,
        DateTime uploadedAt,
        IReadOnlyList<InterimAssessmentResultModel> assessmentResults,
        string? assessmentType,
        CancellationToken cancellationToken)
    {
        return await _context.InTransactionAsync<(bool Replaced, string? PreviousKey)>(
            null,
            async () =>
            {
                var current = await _context.Reports.AsNoTracking()
                    .Where(r => r.Id == reportId)
                    .Select(r => new { r.FilePath, r.Status })
                    .SingleOrDefaultAsync(cancellationToken);

                if (current == null || current.Status == DocumentStatus.Signed)
                    return (false, null);

                var previousKey = current.FilePath;
                var affected = await _context.Reports
                    .Where(r => r.Id == reportId
                                && (r.Status == null || r.Status != DocumentStatus.Signed)
                                && r.FilePath == previousKey)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(r => r.FilePath, fileKey)
                        .SetProperty(r => r.FileName, fileName)
                        .SetProperty(r => r.UploadedAt, uploadedAt)
                        .SetProperty(r => r.AssessmentType, assessmentType)
                        .SetProperty(r => r.Status, DocumentStatus.Pending)
                        .SetProperty(r => r.ReviewComment, (string?)null)
                        .SetProperty(r => r.ReviewedAt, (DateTime?)null)
                        .SetProperty(r => r.ReviewedByUserId, (int?)null)
                        // Наличие файла ещё не означает, что электронный отчёт принят ЛПР.
                        .SetProperty(r => r.DoneInElectronicForm, (bool?)false)
                        .SetProperty(r => r.DoneInPaperForm, (bool?)null)
                        .SetProperty(r => r.AllDone, (bool?)false), cancellationToken);

                if (affected == 0)
                    return (false, null);

                foreach (var trackedResult in _context.ChangeTracker
                             .Entries<ReportAssessmentResult>()
                             .Where(entry => entry.Entity.ReportId == reportId)
                             .ToList())
                {
                    trackedResult.State = EntityState.Detached;
                }

                await _context.ReportAssessmentResults
                    .Where(result => result.ReportId == reportId)
                    .ExecuteDeleteAsync(cancellationToken);
                if (assessmentResults.Count > 0)
                {
                    _context.ReportAssessmentResults.AddRange(assessmentResults.Select(result =>
                        new ReportAssessmentResult
                        {
                            ReportId = reportId,
                            StudentNumber = result.StudentNumber,
                            StudentName = result.StudentName,
                            AssessmentValue = result.AssessmentValue
                        }));
                    await _context.SaveChangesAsync(cancellationToken);
                }

                return (true, previousKey);
            },
            cancellationToken);
    }

    public async Task<bool> Review(int reportId, DocumentStatus newStatus, string? comment, DateTime reviewedAt,
        int? reviewerId, string? expectedFileKey = null, CancellationToken cancellationToken = default)
    {
        var affected = await _context.Reports
            .Where(r => r.Id == reportId &&
                        r.FilePath != null &&
                        (expectedFileKey == null || r.FilePath == expectedFileKey) &&
                        (r.Status == DocumentStatus.Pending || r.Status == null))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.Status, newStatus)
                .SetProperty(r => r.ReviewComment, comment)
                .SetProperty(r => r.ReviewedAt, reviewedAt)
                .SetProperty(r => r.ReviewedByUserId, reviewerId)
                .SetProperty(r => r.DoneInElectronicForm, (bool?)(newStatus == DocumentStatus.Signed))
                .SetProperty(r => r.AllDone,
                    r => newStatus == DocumentStatus.Signed && r.DoneInPaperForm == true), cancellationToken);

        return affected > 0;
    }

    public async Task<bool> SetPaperDelivery(int reportId, bool submitted, CancellationToken cancellationToken)
    {
        var affected = await _context.Reports
            .Where(r => r.Id == reportId && r.Status == DocumentStatus.Signed)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.DoneInPaperForm, (bool?)submitted)
                .SetProperty(r => r.AllDone,
                    r => !submitted || r.DoneInElectronicForm == false
                        ? false
                        : r.DoneInElectronicForm == true
                            ? true
                            : (bool?)null),
                cancellationToken);

        return affected > 0;
    }

    private async Task<List<ReportDocumentModel>> LoadModels(IQueryable<Report> reports,
        CancellationToken cancellationToken = default)
    {
        var rows = await reports
            .Select(r => new ReportDocumentModel
            {
                ReportId = r.Id,
                FacultyId = r.Discipline != null && r.Discipline.Department != null
                    ? r.Discipline.Department.FacultyId
                    : null,
                DepartmentId = r.Discipline != null ? r.Discipline.DepartmentId : null,
                DepartmentName = r.Discipline != null && r.Discipline.Department != null
                    ? r.Discipline.Department.Name
                    : null,
                DisciplineName = r.Discipline != null ? r.Discipline.Name : null,
                TeacherId = r.TeacherId,
                TeacherName = r.Teacher != null ? r.Teacher.Name : null,
                FileKey = r.FilePath,
                FileName = r.FileName,
                AssessmentType = r.AssessmentType,
                UploadedAt = r.UploadedAt,
                Status = r.Status,
                ReviewComment = r.ReviewComment,
                ReviewedAt = r.ReviewedAt,
                DoneInPaperForm = r.DoneInPaperForm,
                DoneInElectronicForm = r.DoneInElectronicForm,
                AllDone = r.AllDone
            })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0) return rows;

        // Связываем именно по report_id; группа и семестр берутся из тестирования.
        var reportIds = rows.Select(r => r.ReportId).ToList();
        var testings = await (
                from t in _context.Testings.AsNoTracking()
                where t.ReportId != null && reportIds.Contains(t.ReportId.Value)
                join s in _context.Semesters.AsNoTracking() on t.SemesterId equals (int?)s.Id into semesters
                from s in semesters.DefaultIfEmpty()
                select new
                {
                    t.Id,
                    ReportId = t.ReportId!.Value,
                    GroupNumber = t.Group != null ? t.Group.GroupNumber : null,
                    StudyProgramCode = t.Group != null && t.Group.StudyProgram != null
                        ? t.Group.StudyProgram.CypherOfTheDirection
                        : null,
                    SemesterYear = s != null ? (int?)s.SemesterYear : null,
                    SemesterPart = s != null ? (int?)s.SemesterPart : null,
                    YearPart = s != null ? (int?)s.YearPart : null
                })
            .ToListAsync(cancellationToken);

        var firstTestingByReport = testings
            .GroupBy(t => t.ReportId)
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.Id).First());

        foreach (var row in rows)
        {
            if (!firstTestingByReport.TryGetValue(row.ReportId, out var testing)) continue;

            row.GroupNumber = testing.GroupNumber;
            row.StudyProgramCode = testing.StudyProgramCode;
            row.SemesterYear = testing.SemesterYear;
            row.SemesterPart = testing.SemesterPart;
            row.YearPart = testing.YearPart;
        }

        return rows;
    }
}
