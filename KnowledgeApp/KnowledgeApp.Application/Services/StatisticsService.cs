using KnowledgeApp.Application.DTOs.Statistics;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Domain.Planning;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.Application.Services;

public sealed class StatisticsService
{
    private static readonly HashSet<string> UniversityRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Администратор",
        "Admin",
        "Лицо, принимающее решения (ЛПР)",
        "ЛПР",
        "Lpr",
    };

    private static readonly HashSet<string> FacultyRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Руководитель факультета / института",
        "Декан",
        "Rod",
    };

    private static readonly HashSet<string> DepartmentRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Руководитель подразделения (заведующий кафедрой)",
        "Заведующий кафедрой",
        "Hod",
        "Ответственный за подразделение",
        "DepartmentResponsible",
        "Преподаватель",
        "Teacher",
    };

    private readonly KnowledgeTestDbContext _context;
    private readonly ICurrentUserProvider _currentUser;

    public StatisticsService(KnowledgeTestDbContext context, ICurrentUserProvider currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<StatisticsFilterOptionsDto> GetFilters(CancellationToken cancellationToken)
    {
        var semesters = await _context.Semesters.AsNoTracking()
            .OrderByDescending(s => s.SemesterYear)
            .ThenByDescending(s => s.SemesterPart)
            .ToListAsync(cancellationToken);

        return new StatisticsFilterOptionsDto
        {
            Semesters = semesters.Select(s => new StatisticsSemesterOptionDto
            {
                Id = s.Id,
                Label = AcademicPeriod.FormatSemester(s.SemesterYear, s.SemesterPart),
                IsSpring = IsSpring(s)
            }).ToList()
        };
    }

    public async Task<ReportSubmissionProgressDto> GetReportProgress(
        int? semesterId,
        CancellationToken cancellationToken)
    {
        var scope = await ResolveScope(cancellationToken);
        ValidateFilter(semesterId, "семестр");

        var semesters = await _context.Semesters.AsNoTracking().ToListAsync(cancellationToken);
        var currentDate = AcademicPeriod.MoscowToday();
        var currentSemester = semesters.FirstOrDefault(semester => AcademicPeriod.IsCurrentSemester(
            semester.SemesterYear, semester.SemesterPart, semester.YearPart, currentDate));
        var selectedSemester = semesterId.HasValue
            ? semesters.FirstOrDefault(semester => semester.Id == semesterId.Value)
                ?? throw new DocumentNotFoundException("Семестр не найден.")
            : currentSemester;
        var semesterOptions = semesters
            .OrderByDescending(semester => currentSemester is not null && semester.Id == currentSemester.Id)
            .ThenByDescending(semester => semester.SemesterYear)
            .ThenByDescending(semester => semester.SemesterPart)
            .Select(semester => new StatisticsSemesterOptionDto
            {
                Id = semester.Id,
                Label = currentSemester is not null && semester.Id == currentSemester.Id
                    ? AcademicPeriod.FormatCurrentSemesterLabel(currentDate)
                    : AcademicPeriod.FormatSemester(semester.SemesterYear, semester.SemesterPart),
                IsSpring = IsSpring(semester)
            })
            .ToList();
        var result = new ReportSubmissionProgressDto
        {
            Semesters = semesterOptions,
            CurrentSemesterId = currentSemester?.Id,
            CurrentSemesterLabel = AcademicPeriod.FormatCurrentSemesterLabel(currentDate),
            SemesterId = selectedSemester?.Id,
            SemesterLabel = selectedSemester is null
                ? null
                : semesterOptions.Single(option => option.Id == selectedSemester.Id).Label
        };
        if (selectedSemester is null)
            return result;

        var selectedGroups = _context.GroupParticipationDecisions.AsNoTracking()
            .Where(decision => decision.SemesterId == selectedSemester.Id &&
                decision.SelectedGroupId.HasValue)
            .Join(_context.StudyPrograms.AsNoTracking(),
                decision => decision.StudyProgramId,
                program => program.Id,
                (decision, program) => new { Decision = decision, Program = program })
            .Join(_context.StudyGroups.AsNoTracking(),
                item => item.Decision.SelectedGroupId,
                group => (int?)group.Id,
                (item, group) => new { item.Decision, item.Program, Group = group })
            .Where(item => item.Group.StudyProgramId == item.Decision.StudyProgramId &&
                item.Program.Department != null &&
                (scope.FacultyId == null || item.Program.Department.FacultyId == scope.FacultyId) &&
                (scope.DepartmentId == null || item.Program.DepartmentId == scope.DepartmentId))
            .Select(item => new
            {
                item.Decision.Id,
                GroupId = item.Group.Id
            });
        var approvedDecisions = await selectedGroups
            .Distinct()
            .ToListAsync(cancellationToken);
        var selectedGroupIds = approvedDecisions.Select(item => item.GroupId).Distinct().ToArray();
        var approvedDecisionIds = approvedDecisions.Select(item => item.Id).ToArray();
        result.SelectedGroupCount = selectedGroupIds.Length;
        result.ExpectedReports = result.SelectedGroupCount * 2;

        var reportStates = await (
                from testing in _context.Testings.AsNoTracking()
                join decision in _context.GroupParticipationDecisions.AsNoTracking()
                    on testing.GroupParticipationDecisionId equals (int?)decision.Id
                join report in _context.Reports.AsNoTracking()
                    on testing.ReportId equals (int?)report.Id
                where testing.SemesterId == selectedSemester.Id
                    && approvedDecisionIds.Contains(decision.Id)
                    && decision.SelectedGroupId == testing.GroupId
                    && selectedGroupIds.Contains(testing.GroupId)
                    && report.FilePath != null
                    && report.FilePath != ""
                    && (scope.FacultyId == null ||
                        testing.Group!.StudyProgram!.Department!.FacultyId == scope.FacultyId)
                    && (scope.DepartmentId == null ||
                        testing.Group!.StudyProgram!.DepartmentId == scope.DepartmentId)
                select new { report.Id, report.Status })
            .Distinct()
            .ToListAsync(cancellationToken);
        var distinctReports = reportStates
            .GroupBy(report => report.Id)
            .Select(group => group.First())
            .ToList();
        result.SubmittedReports = distinctReports.Count;
        result.SignedReports = distinctReports.Count(report => report.Status == DocumentStatus.Signed);
        return result;
    }

    public async Task<StatisticsSummaryDto> GetSummary(
        int? semesterId,
        int? facultyId,
        int? departmentId,
        CancellationToken cancellationToken)
    {
        var scope = await ResolveScope(cancellationToken);
        ValidateFilter(facultyId, "факультет");
        ValidateFilter(departmentId, "кафедру");
        facultyId = scope.FacultyId ?? facultyId;
        departmentId = scope.DepartmentId ?? departmentId;

        var semester = await ResolveSemester(semesterId, cancellationToken);
        var order = await ResolveOrder(semester.Id, cancellationToken);
        var departmentsQuery = DepartmentsQuery();
        if (facultyId.HasValue)
            departmentsQuery = departmentsQuery.Where(d => d.FacultyId == facultyId);
        if (departmentId.HasValue)
            departmentsQuery = departmentsQuery.Where(d => d.Id == departmentId);

        var departments = await departmentsQuery.OrderBy(d => d.Name).ToListAsync(cancellationToken);
        var reports = await LoadReports(departments.Select(d => d.Id).ToList(), semester.Id, cancellationToken);
        var departmentDtos = departments.Select(d => BuildDepartment(d, reports)).ToDictionary(d => d.Id);
        var departmentsByFaculty = departments.ToLookup(d => d.FacultyId);

        var facultiesQuery = _context.Faculties.AsNoTracking().AsQueryable();
        if (facultyId.HasValue)
            facultiesQuery = facultiesQuery.Where(f => f.Id == facultyId);
        if (departmentId.HasValue)
            facultiesQuery = facultiesQuery.Where(f => f.Departments.Any(d => d.Id == departmentId));
        var faculties = await facultiesQuery.OrderBy(f => f.FacultyName).ToListAsync(cancellationToken);
        var facultyDtos = faculties.Select(f =>
        {
            var dto = new FacultyStatisticsDto
            {
                Id = f.Id,
                Name = f.FacultyName,
                Code = StatisticsCalculations.ShortCode(f.FacultyName),
                Departments = departmentsByFaculty[f.Id].Select(d => departmentDtos[d.Id]).ToList()
            };
            SumCounts(dto, dto.Departments);
            return dto;
        }).ToList();

        if (departmentsByFaculty[null].Any())
        {
            var unassigned = new FacultyStatisticsDto
            {
                Id = 0,
                Name = "Без факультета",
                Code = "—",
                Departments = departmentsByFaculty[null].Select(d => departmentDtos[d.Id]).ToList()
            };
            SumCounts(unassigned, unassigned.Departments);
            facultyDtos.Add(unassigned);
        }

        return new StatisticsSummaryDto
        {
            SemesterId = semester.Id,
            SemesterLabel = AcademicPeriod.FormatSemester(semester.SemesterYear, semester.SemesterPart),
            IsSpring = IsSpring(semester),
            OrderId = order?.Id,
            RequiresPaperReports = order?.RequiresPaperReports ?? true,
            Faculties = facultyDtos
        };
    }

    public async Task<DepartmentStatisticsDetailsDto> GetDepartmentDetails(
        int? semesterId,
        int? departmentId,
        CancellationToken cancellationToken)
    {
        var scope = await ResolveScope(cancellationToken);
        ValidateFilter(departmentId, "кафедру");
        departmentId ??= scope.DepartmentId;
        if (!departmentId.HasValue)
            throw new DocumentValidationException("Укажите кафедру.");
        if (scope.DepartmentId.HasValue && departmentId != scope.DepartmentId)
            throw new DocumentAccessException("Кафедра вне области доступа пользователя.");

        var department = await DepartmentsQuery()
            .FirstOrDefaultAsync(d => d.Id == departmentId, cancellationToken)
            ?? throw new DocumentNotFoundException("Кафедра не найдена.");
        if (scope.FacultyId.HasValue && department.FacultyId != scope.FacultyId)
            throw new DocumentAccessException("Кафедра вне области доступа пользователя.");

        var semester = await ResolveSemester(semesterId, cancellationToken);
        var order = await ResolveOrder(semester.Id, cancellationToken);
        var reports = await LoadReports([department.Id], semester.Id, cancellationToken);
        return new DepartmentStatisticsDetailsDto
        {
            DepartmentId = department.Id,
            DepartmentName = department.Name,
            FacultyCode = StatisticsCalculations.ShortCode(department.Faculty?.FacultyName ?? ""),
            SemesterId = semester.Id,
            RequiresPaperReports = order?.RequiresPaperReports ?? true,
            StudyPrograms = BuildDepartment(department, reports).StudyPrograms
        };
    }

    private IQueryable<Department> DepartmentsQuery() => _context.Departments.AsNoTracking()
        .Include(d => d.Faculty)
        .Include(d => d.StudyPrograms).ThenInclude(p => p.StudyGroups)
        .AsSplitQuery();

    private async Task<ILookup<int, Report?>> LoadReports(
        List<int> departmentIds, int semesterId, CancellationToken cancellationToken)
    {
        var testings = await _context.Testings.AsNoTracking()
            .Where(t => t.SemesterId == semesterId
                        && t.Group != null
                        && t.Group.StudyProgram != null
                        && t.Group.StudyProgram.DepartmentId.HasValue
                        && departmentIds.Contains(t.Group.StudyProgram.DepartmentId.Value))
            .Select(t => new { t.GroupId, t.Report })
            .ToListAsync(cancellationToken);
        return testings.ToLookup(t => t.GroupId, t => t.Report);
    }

    private static DepartmentStatisticsDto BuildDepartment(Department department, ILookup<int, Report?> reports)
    {
        var dto = new DepartmentStatisticsDto
        {
            Id = department.Id,
            Name = department.Name,
            StudyPrograms = department.StudyPrograms.OrderBy(p => p.Name).Select(program =>
            {
                var programDto = new StudyProgramStatisticsDto
                {
                    Id = program.Id,
                    Name = program.Name,
                    Code = program.CypherOfTheDirection ?? string.Empty,
                    Groups = program.StudyGroups.OrderBy(g => g.GroupNumber).Select(group =>
                    {
                        var statuses = StatisticsCalculations.GroupStatuses(reports[group.Id]);
                        var electronicDone = statuses.Electronic == "done" ? 1 : 0;
                        var paperDone = statuses.Paper == "done" ? 1 : 0;
                        return new GroupStatisticsDto
                        {
                            Id = group.Id,
                            GroupNumber = group.GroupNumber,
                            EReportStatus = statuses.Electronic,
                            PReportStatus = statuses.Paper,
                            GroupCount = 1,
                            ExpectedReports = 2,
                            SubmittedReports = electronicDone + paperDone,
                            EReportDone = electronicDone,
                            PReportDone = paperDone,
                            EReportRemarks = statuses.Electronic == "remarks" ? 1 : 0,
                            PReportRemarks = statuses.Paper == "remarks" ? 1 : 0
                        };
                    }).ToList()
                };
                SumCounts(programDto, programDto.Groups);
                return programDto;
            }).ToList()
        };
        SumCounts(dto, dto.StudyPrograms);
        return dto;
    }

    private static void SumCounts<T>(StatisticsCountsDto target, IEnumerable<T> children) where T : StatisticsCountsDto
    {
        foreach (var child in children)
        {
            target.GroupCount += child.GroupCount;
            target.ExpectedReports += child.ExpectedReports;
            target.SubmittedReports += child.SubmittedReports;
            target.EReportDone += child.EReportDone;
            target.PReportDone += child.PReportDone;
            target.EReportRemarks += child.EReportRemarks;
            target.PReportRemarks += child.PReportRemarks;
        }
    }

    private async Task<(int? FacultyId, int? DepartmentId)> ResolveScope(CancellationToken ct)
    {
        if (_currentUser.UserId is not int userId || userId <= 0)
            throw new DocumentAccessException("Не определён текущий пользователь.");

        var roleNames = await _context.UserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId && ur.Role != null)
            .Select(ur => ur.Role!.RoleName)
            .ToListAsync(ct);

        if (roleNames.Count == 0)
            throw new DocumentAccessException("Роль пользователя не имеет доступа к статистике.");

        if (roleNames.Any(UniversityRoles.Contains))
            return (null, null);

        if (roleNames.Any(FacultyRoles.Contains))
        {
            var facultyId = _currentUser.FacultyId
                ?? throw new DocumentAccessException("Не определён факультет пользователя.");
            if (!await _context.Faculties.AnyAsync(f => f.Id == facultyId, ct))
                throw new DocumentAccessException("Факультет пользователя не найден.");
            return (facultyId, null);
        }

        if (roleNames.Any(DepartmentRoles.Contains))
        {
            var departmentId = _currentUser.DepartmentId
                ?? throw new DocumentAccessException("Не определена кафедра пользователя.");
            var department = await _context.Departments.AsNoTracking()
                .Where(d => d.Id == departmentId).Select(d => new { d.FacultyId }).SingleOrDefaultAsync(ct)
                ?? throw new DocumentAccessException("Кафедра пользователя не найдена.");
            return (department.FacultyId, departmentId);
        }

        throw new DocumentAccessException("Роль пользователя не имеет доступа к статистике.");
    }

    private static void ValidateFilter(int? id, string name)
    {
        if (id.HasValue && id <= 0)
            throw new DocumentValidationException($"Укажите корректный {name}.");
    }

    private async Task<Semester> ResolveSemester(int? semesterId, CancellationToken cancellationToken)
    {
        if (semesterId is > 0)
        {
            return await _context.Semesters.AsNoTracking()
                       .FirstOrDefaultAsync(s => s.Id == semesterId, cancellationToken)
                   ?? throw new DocumentNotFoundException("Семестр не найден.");
        }

        return await _context.Semesters.AsNoTracking()
                   .OrderByDescending(s => s.SemesterYear)
                   .ThenByDescending(s => s.SemesterPart)
                   .FirstOrDefaultAsync(cancellationToken)
               ?? throw new DocumentNotFoundException("В системе нет семестров.");
    }

    private Task<Order?> ResolveOrder(int semesterId, CancellationToken cancellationToken) =>
        _context.Orders.AsNoTracking()
            .Where(o => o.SemesterId == semesterId)
            .OrderByDescending(o => o.Status == "issued")
            .ThenByDescending(o => o.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private static bool IsSpring(Semester semester) =>
        semester.YearPart == 2 || ((semester.YearPart is 0) && semester.SemesterPart == 1) || semester.SemesterPart == 1;
}