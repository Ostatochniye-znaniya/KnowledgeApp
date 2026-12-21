using KnowledgeApp.Application.Services;
using KnowledgeApp.Domain.Enums;
using KnowledgeApp.Infrastructure.Context;
using KnowledgeApp.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.API.Seeding;

public static class DevelopmentAssessmentDataSeeder
{
    public const string DemoFacultyName = "ДЕМО — результаты остаточных знаний";
    public const string DemoDepartmentName = "ДЕМО — кафедра аналитики";
    public const string DemoProgramCode = "DEMO-ANALYTICS";
    public const string ExamGroupNumber = "DEMO-ANALYTICS-EXAM";
    public const string CreditGroupNumber = "DEMO-ANALYTICS-CREDIT";
    public const int DefaultStudentsPerGroup = 5;
    public const int LargeDemoStudentsPerGroup = 10;
    public const int LargeDemoProgramCount = 10;
    public const int LargeDemoGroupsPerProgram = 10;
    private const int MaximumStudentsPerGroup = 1000;
    private const string DemoReportFileName = "development-assessment-seed";
    private const string DemoSourceSystem = "demo";

    public static Task SeedAsync(
        KnowledgeTestDbContext context,
        int studentsPerGroup = DefaultStudentsPerGroup,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (studentsPerGroup is < 1 or > MaximumStudentsPerGroup)
            throw new ArgumentOutOfRangeException(
                nameof(studentsPerGroup),
                $"Количество студентов в группе должно быть от 1 до {MaximumStudentsPerGroup}.");

        return context.InTransactionAsync(
            async () =>
            {
                context.ChangeTracker.Clear();
                var demo = await EnsureDemoContextAsync(context, cancellationToken);
                var program = await GetOrCreateStudyProgramAsync(
                    context,
                    demo.Department.Id,
                    DemoProgramCode,
                    "Демонстрационная образовательная программа",
                    cancellationToken);

                await SeedTestingAsync(
                    context,
                    program.Id,
                    demo.Department.Id,
                    demo.Semester.Id,
                    "Демо дисциплина — экзамен",
                    ExamGroupNumber,
                    CreateDemoStudents("экзамен", studentsPerGroup, isExam: true),
                    cancellationToken);

                await SeedTestingAsync(
                    context,
                    program.Id,
                    demo.Department.Id,
                    demo.Semester.Id,
                    "Демо дисциплина — зачёт",
                    CreditGroupNumber,
                    CreateDemoStudents("зачёт", studentsPerGroup, isExam: false),
                    cancellationToken);
            },
            cancellationToken);
    }

    public static async Task SeedLargeDemoAsync(
        KnowledgeTestDbContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        await context.InTransactionAsync(
            async () =>
            {
                context.ChangeTracker.Clear();
                var demo = await EnsureDemoContextAsync(context, cancellationToken);

                for (var programIndex = 1; programIndex <= LargeDemoProgramCount; programIndex++)
                {
                    var department = programIndex == 1
                        ? demo.Department
                        : await GetOrCreateDemoDepartmentAsync(
                            context,
                            $"{DemoFacultyName} {programIndex:D2}",
                            $"{DemoDepartmentName} {programIndex:D2}",
                            cancellationToken);
                    var programCode = programIndex == 1
                        ? DemoProgramCode
                        : $"{DemoProgramCode}-{programIndex:D2}";
                    var programName = programIndex == 1
                        ? "Демонстрационная образовательная программа"
                        : $"Демонстрационная образовательная программа {programIndex:D2}";
                    var program = await GetOrCreateStudyProgramAsync(
                        context,
                        department.Id,
                        programCode,
                        programName,
                        cancellationToken);
                    if (programIndex > 1)
                        await MoveLegacyDemoDisciplinesAsync(
                            context,
                            demo.Department.Id,
                            department.Id,
                            programIndex,
                            cancellationToken);

                    for (var groupIndex = 1; groupIndex <= LargeDemoGroupsPerProgram; groupIndex++)
                    {
                        var groupNumber = GetLargeDemoGroupNumber(programIndex, groupIndex);
                        await RenameLegacyDemoGroupAsync(
                            context,
                            program.Id,
                            GetDemoGroupNumber(programIndex, groupIndex),
                            groupNumber,
                            cancellationToken);
                        var missingResultsEvery = (programIndex % 3) switch
                        {
                            1 => 5,
                            2 => 10,
                            _ => int.MaxValue
                        };
                        var students = CreateDemoStudents(
                            groupNumber,
                            LargeDemoStudentsPerGroup,
                            isExam: true,
                            missingTestingResultEvery: missingResultsEvery);
                        await SeedTestingAsync(
                            context,
                            program.Id,
                            department.Id,
                            demo.Semester.Id,
                            GetDemoDisciplineName(programIndex, groupIndex, isExam: true),
                            groupNumber,
                            students,
                            cancellationToken);
                        await SeedTestingAsync(
                            context,
                            program.Id,
                            department.Id,
                            demo.Semester.Id,
                            GetDemoDisciplineName(programIndex, groupIndex, isExam: false),
                            groupNumber,
                            CreateDemoStudents(
                                groupNumber,
                                LargeDemoStudentsPerGroup,
                                isExam: false,
                                missingTestingResultEvery: missingResultsEvery),
                            cancellationToken);
                    }
                }
            },
            cancellationToken);
    }

    private static IReadOnlyList<(string StudentName, string InterimGrade, string? TestingResult)> CreateDemoStudents(
        string groupLabel,
        int count,
        bool isExam,
        int missingTestingResultEvery = int.MaxValue) =>
        Enumerable.Range(1, count)
            .Select(index =>
            {
                var interimGrade = isExam
                    ? (index % 5) switch
                    {
                        1 => "5",
                        2 => "4",
                        3 => "3",
                        4 => "2",
                        _ => "5"
                    }
                    : index % 4 is 0 or 1 ? "Зачтено" : "Незачтено";
                var testingResult = (35 + (index * 37 % 66)).ToString(
                    System.Globalization.CultureInfo.InvariantCulture);

                return (
                    StudentName: $"Демо {groupLabel} {index:D4}",
                    InterimGrade: interimGrade,
                    TestingResult: index % missingTestingResultEvery == 0 ? null : testingResult);
            })
            .ToList();

    private static async Task<(Semester Semester, Department Department)> EnsureDemoContextAsync(
        KnowledgeTestDbContext context,
        CancellationToken cancellationToken)
    {
        var semester = await context.Semesters
            .OrderByDescending(item => item.SemesterYear)
            .ThenByDescending(item => item.SemesterPart)
            .FirstOrDefaultAsync(cancellationToken);
        if (semester is null)
        {
            var now = DateTime.UtcNow;
            var semesterPart = now.Month is >= 8 or <= 1 ? 2 : 1;
            semester = new Semester
            {
                SemesterYear = now.Year,
                SemesterPart = semesterPart,
                YearPart = semesterPart == 1 ? 2 : 1
            };
            context.Semesters.Add(semester);
            await context.SaveChangesAsync(cancellationToken);
        }

        var department = await GetOrCreateDemoDepartmentAsync(
            context,
            DemoFacultyName,
            DemoDepartmentName,
            cancellationToken);
        return (semester, department);
    }

    private static async Task<Department> GetOrCreateDemoDepartmentAsync(
        KnowledgeTestDbContext context,
        string facultyName,
        string departmentName,
        CancellationToken cancellationToken)
    {
        var faculty = await context.Faculties
            .FirstOrDefaultAsync(item => item.FacultyName == facultyName, cancellationToken);
        if (faculty is null)
        {
            faculty = new Faculty { FacultyName = facultyName };
            context.Faculties.Add(faculty);
            await context.SaveChangesAsync(cancellationToken);
        }

        var department = await context.Departments
            .FirstOrDefaultAsync(item =>
                item.Name == departmentName && item.FacultyId == faculty.Id, cancellationToken);
        if (department is null)
        {
            department = new Department { Name = departmentName, FacultyId = faculty.Id };
            context.Departments.Add(department);
            await context.SaveChangesAsync(cancellationToken);
        }

        return department;
    }

    private static async Task<StudyProgram> GetOrCreateStudyProgramAsync(
        KnowledgeTestDbContext context,
        int departmentId,
        string programCode,
        string programName,
        CancellationToken cancellationToken)
    {
        var program = await context.StudyPrograms
            .FirstOrDefaultAsync(item =>
                item.CypherOfTheDirection == programCode &&
                item.Name.StartsWith("Демонстрационная образовательная программа"),
                cancellationToken);
        if (program is not null)
        {
            if (program.DepartmentId != departmentId)
            {
                program.DepartmentId = departmentId;
                program.Name = programName;
                await context.SaveChangesAsync(cancellationToken);
            }
            return program;
        }

        program = new StudyProgram
        {
            Name = programName,
            CypherOfTheDirection = programCode,
            DepartmentId = departmentId
        };
        context.StudyPrograms.Add(program);
        await context.SaveChangesAsync(cancellationToken);
        return program;
    }

    private static async Task MoveLegacyDemoDisciplinesAsync(
        KnowledgeTestDbContext context,
        int previousDepartmentId,
        int targetDepartmentId,
        int programIndex,
        CancellationToken cancellationToken)
    {
        var disciplinePrefix = $"Демо дисциплина {programIndex:D2}-";
        var disciplines = await context.Disciplines
            .Where(item =>
                item.DepartmentId == previousDepartmentId &&
                item.Name.StartsWith(disciplinePrefix))
            .ToListAsync(cancellationToken);
        if (disciplines.Count == 0)
            return;

        foreach (var discipline in disciplines)
            discipline.DepartmentId = targetDepartmentId;
        await context.SaveChangesAsync(cancellationToken);
    }

    private static string GetDemoGroupNumber(int programIndex, int groupIndex) =>
        (programIndex, groupIndex) switch
        {
            (1, 1) => ExamGroupNumber,
            (1, 2) => CreditGroupNumber,
            _ => $"{DemoProgramCode}-{programIndex:D2}-{groupIndex:D2}"
        };

    private static string GetLargeDemoGroupNumber(int programIndex, int groupIndex) =>
        $"999-{((programIndex - 1) * LargeDemoGroupsPerProgram) + groupIndex:D3}";

    private static async Task RenameLegacyDemoGroupAsync(
        KnowledgeTestDbContext context,
        int programId,
        string previousGroupNumber,
        string currentGroupNumber,
        CancellationToken cancellationToken)
    {
        if (previousGroupNumber == currentGroupNumber)
            return;

        var legacyGroup = await context.StudyGroups.FirstOrDefaultAsync(item =>
            item.GroupNumber == previousGroupNumber && item.StudyProgramId == programId,
            cancellationToken);
        if (legacyGroup is null)
            return;

        var targetGroupExists = await context.StudyGroups.AnyAsync(item =>
            item.GroupNumber == currentGroupNumber && item.Id != legacyGroup.Id,
            cancellationToken);
        if (targetGroupExists)
            throw new InvalidOperationException(
                $"Невозможно перенести демо-группу {previousGroupNumber}: номер {currentGroupNumber} уже занят.");

        legacyGroup.GroupNumber = currentGroupNumber;
        await context.SaveChangesAsync(cancellationToken);
    }

    private static string GetDemoDisciplineName(int programIndex, int groupIndex, bool isExam) =>
        (programIndex, groupIndex, isExam) switch
        {
            (1, 1, true) => "Демо дисциплина — экзамен",
            (1, 2, false) => "Демо дисциплина — зачёт",
            _ => $"Демо дисциплина {programIndex:D2}-{groupIndex:D2} — {(isExam ? "экзамен" : "зачёт")}"
        };

    private static async Task SeedTestingAsync(
        KnowledgeTestDbContext context,
        int programId,
        int departmentId,
        int semesterId,
        string disciplineName,
        string groupNumber,
        IReadOnlyList<(string StudentName, string InterimGrade, string? TestingResult)> students,
        CancellationToken cancellationToken)
    {
        var discipline = await context.Disciplines
            .FirstOrDefaultAsync(item =>
                item.Name == disciplineName && item.DepartmentId == departmentId, cancellationToken);
        if (discipline is null)
        {
            discipline = new Discipline { Name = disciplineName, DepartmentId = departmentId };
            context.Disciplines.Add(discipline);
            await context.SaveChangesAsync(cancellationToken);
        }

        var group = await context.StudyGroups
            .FirstOrDefaultAsync(item => item.GroupNumber == groupNumber, cancellationToken);
        if (group is null)
        {
            group = new StudyGroup { GroupNumber = groupNumber, StudyProgramId = programId };
            context.StudyGroups.Add(group);
            await context.SaveChangesAsync(cancellationToken);
        }

        var report = await context.Reports
            .FirstOrDefaultAsync(item =>
                item.DisciplineId == discipline.Id && item.FileName == DemoReportFileName,
                cancellationToken);
        if (report is null)
        {
            report = new Report
            {
                DisciplineId = discipline.Id,
                FileName = DemoReportFileName,
                Status = DocumentStatus.Pending
            };
            context.Reports.Add(report);
            await context.SaveChangesAsync(cancellationToken);
        }

        var testing = await context.Testings.FirstOrDefaultAsync(item =>
            item.GroupId == group.Id &&
            item.DisciplineId == discipline.Id &&
            item.SemesterId == semesterId, cancellationToken);
        if (testing is null)
        {
            testing = new Testing
            {
                GroupId = group.Id,
                DisciplineId = discipline.Id,
                SemesterId = semesterId,
                ReportId = report.Id,
                Status = "Completed"
            };
            context.Testings.Add(testing);
            await context.SaveChangesAsync(cancellationToken);
        }
        else
        {
            testing.ReportId = report.Id;
            testing.Status = "Completed";
        }

        var interimResults = students.Select((student, index) =>
            (StudentNumber: index + 1, student.StudentName, student.InterimGrade)).ToList();
        report.AssessmentType = InterimAssessmentTypeClassifier.Classify(
            interimResults.Select(result => result.InterimGrade));

        await context.ReportAssessmentResults
            .Where(result => result.ReportId == report.Id)
            .ExecuteDeleteAsync(cancellationToken);
        await context.TestingStudentResults
            .Where(result => result.TestingId == testing.Id && result.SourceSystem == DemoSourceSystem)
            .ExecuteDeleteAsync(cancellationToken);

        context.ReportAssessmentResults.AddRange(interimResults.Select(result => new ReportAssessmentResult
        {
            ReportId = report.Id,
            StudentNumber = result.StudentNumber,
            StudentName = result.StudentName,
            AssessmentValue = result.InterimGrade
        }));
        var testingResults = new List<TestingStudentResult>();
        for (var index = 0; index < students.Count; index++)
        {
            var student = students[index];
            var testingResult = student.TestingResult;
            if (string.IsNullOrWhiteSpace(testingResult))
                continue;

            testingResults.Add(new TestingStudentResult
            {
                TestingId = testing.Id,
                StudentNumber = index + 1,
                StudentName = student.StudentName,
                ResultValue = testingResult,
                SourceSystem = DemoSourceSystem,
                RetrievedAt = DateTime.UtcNow
            });
        }
        context.TestingStudentResults.AddRange(testingResults);

        await context.SaveChangesAsync(cancellationToken);
    }
}
