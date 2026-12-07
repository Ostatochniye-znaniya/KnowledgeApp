namespace KnowledgeApp.Application.DTOs;

public sealed class HistoricalReportAggregateDto
{
    public string Period { get; init; } = string.Empty;
    public DateTime GeneratedAt { get; init; }
    public int TotalRosterCount { get; init; }
    public string ParticipationPercent { get; init; } = string.Empty;
    public string NotAdmittedPercent { get; init; } = string.Empty;
    public string AbsentPercent { get; init; } = string.Empty;
    public int TotalGroupCount { get; init; }
    public int TotalGroupDisciplineCount { get; init; }
    public int TotalExamCount { get; init; }
    public int TotalCreditCount { get; init; }
    public int TotalProgramCount { get; init; }
    public int TotalBachelorProgramCount { get; init; }
    public int TotalSpecialistProgramCount { get; init; }
    public int TotalMasterProgramCount { get; init; }
    public IReadOnlyList<string> IntroductionParagraphs { get; init; } = [];
    public IReadOnlyList<string> SummaryAfterTable1Paragraphs { get; init; } = [];
    public IReadOnlyList<string> SummaryAfterTable2Paragraphs { get; init; } = [];
    public IReadOnlyList<string> SummaryAfterTable3Paragraphs { get; init; } = [];
    public IReadOnlyList<string> ConclusionParagraphs { get; init; } = [];
    public byte[]? OriginalOrderAppendixPdf { get; init; }
    public IReadOnlyList<HistoricalReportAbbreviationDto> Abbreviations { get; init; } = [];
    public IReadOnlyList<HistoricalReportFacultyDto> Faculties { get; init; } = [];
    public IReadOnlyList<HistoricalReportAssessmentTableDto> AssessmentTables { get; init; } = [];
    public IReadOnlyList<HistoricalReportAppendixDto> Appendices { get; init; } = [];
}

public sealed class HistoricalReportAbbreviationDto
{
    public int Number { get; init; }
    public string SourceText { get; init; } = string.Empty;
}

public sealed class HistoricalReportFacultyDto
{
    public string Abbreviation { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public IReadOnlyList<string> OverviewParagraphs { get; init; } = [];
    public int RosterCount { get; init; }
    public string ParticipationPercent { get; init; } = string.Empty;
    public string NotAdmittedPercent { get; init; } = string.Empty;
    public string AbsentPercent { get; init; } = string.Empty;
    public int GroupCount { get; init; }
    public int GroupDisciplineCount { get; init; }
    public int ExamCount { get; init; }
    public int CreditCount { get; init; }
    public int ProgramCount { get; init; }
    public int? BachelorProgramCount { get; init; }
    public int? SpecialistProgramCount { get; init; }
    public int? MasterProgramCount { get; init; }
}

public sealed class HistoricalReportAssessmentTableDto
{
    public int TableNumber { get; init; }
    public string FacultyAbbreviation { get; init; } = string.Empty;
    public string AssessmentType { get; init; } = string.Empty;
    public IReadOnlyList<string> DiscussionParagraphs { get; init; } = [];
    public IReadOnlyList<HistoricalReportAssessmentRowDto> Rows { get; init; } = [];
}

public sealed class HistoricalReportAssessmentRowDto
{
    public string Number { get; init; } = string.Empty;
    public string GroupName { get; init; } = string.Empty;
    public string DisciplineName { get; init; } = string.Empty;
    public string FirstResult { get; init; } = string.Empty;
    public string SecondResult { get; init; } = string.Empty;
    public int? RosterCount { get; init; }
    public int? PassedCount { get; init; }
    public int? NotAdmittedCount { get; init; }
    public int? AbsentCount { get; init; }
}

public sealed class HistoricalReportAppendixDto
{
    public int Number { get; init; }
    public string FacultyAbbreviation { get; init; } = string.Empty;
    public IReadOnlyList<HistoricalReportAppendixGroupDto> Groups { get; init; } = [];
}

public sealed class HistoricalReportAppendixGroupDto
{
    public string GroupName { get; init; } = string.Empty;
    public string SourceDetails { get; init; } = string.Empty;
}
