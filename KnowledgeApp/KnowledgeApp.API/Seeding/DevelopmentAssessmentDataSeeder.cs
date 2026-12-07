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
                    var programCode = programIndex == 1
                        ? DemoProgramCode
                        : $"{DemoProgramCode}-{programIndex:D2}";
                    var programName = programIndex == 1
                        ? "Демонстрационная образовательная программа"
                        : $"Демонстрационная образовательная программа {programIndex:D2}";
                    var program = await GetOrCreateStudyProgramAsync(
                        context,
                        demo.Department.Id,
                        programCode,
                        programName,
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
                        var students = CreateDemoStudents(groupNumber, LargeDemoStudentsPerGroup, isExam: true);
                        await SeedTestingAsync(
                            context,
                            program.Id,
                            demo.Department.Id,
                            demo.Semester.Id,
                            GetDemoDisciplineName(programIndex, groupIndex, isExam: true),
                            groupNumber,
                            students,
                            cancellationToken);
                        await SeedTestingAsync(
                            context,
                            program.Id,
                            demo.Department.Id,
                            demo.Semester.Id,
                            GetDemoDisciplineName(programIndex, groupIndex, isExam: false),
                            groupNumber,
                            CreateDemoStudents(groupNumber, LargeDemoStudentsPerGroup, isExam: false),
                            cancellationToken);
                    }
                }
            },
            cancellationToken);
    }

    private static IReadOnlyList<(string StudentName, string InterimGrade, string TestingResult)> CreateDemoStudents(
        string groupLabel,
        int count,
        bool isExam) =>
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
                    TestingResult: testingResult);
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

        var faculty = await context.Faculties
            .FirstOrDefaultAsync(item => item.FacultyName == DemoFacultyName, cancellationToken);
        if (faculty is null)
        {
            faculty = new Faculty { FacultyName = DemoFacultyName };
            context.Faculties.Add(faculty);
            await context.SaveChangesAsync(cancellationToken);
        }

        var department = await context.Departments
            .FirstOrDefaultAsync(item =>
                item.Name == DemoDepartmentName && item.FacultyId == faculty.Id, cancellationToken);
        if (department is null)
        {
            department = new Department { Name = DemoDepartmentName, FacultyId = faculty.Id };
            context.Departments.Add(department);
            await context.SaveChangesAsync(cancellationToken);
        }

        return (semester, department);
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
                item.CypherOfTheDirection == programCode && item.DepartmentId == departmentId,
                cancellationToken);
        if (program is not null)
            return program;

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
        IReadOnlyList<(string StudentName, string InterimGrade, string TestingResult)> students,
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
        context.TestingStudentResults.AddRange(students.Select((student, index) => new TestingStudentResult
        {
            TestingId = testing.Id,
            StudentNumber = index + 1,
            StudentName = student.StudentName,
            ResultValue = student.TestingResult,
            SourceSystem = DemoSourceSystem,
            RetrievedAt = DateTime.UtcNow
        }));

        await context.SaveChangesAsync(cancellationToken);
    }
}
