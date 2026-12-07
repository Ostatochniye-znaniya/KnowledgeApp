using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using KnowledgeApp.Application.DTOs;

namespace KnowledgeApp.Application.Services;

public static class HistoricalReportAggregateParser
{
    private static readonly string[] FacultyAbbreviations =
    [
        "ИГРИК", "ИИДиЖ", "ПИ", "ТФ", "ФИТ", "ФМ", "ФУиГХ", "ФХТиБ", "ФЭиУ", "ПИШ"
    ];

    private static readonly Regex AssessmentHeading = new(
        @"Таблица\s+(?<number>\d+)\s*[–-]\s*Результаты проверки ОЗ обучающихся\s+(?<faculty>.+?)\s+по дисциплинам с формой контроля\s*[«""]?\s*(?<type>экзамен|зач[её]т)",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex AssessmentRow = new(
        @"(?<number>\d+\.\d+)\.\s+(?<group>\d{3}-\d{3,4})(?<body>.*?)(?=(?:\d+\.\d+\.\s+\d{3}-\d{3,4})|Всего\s*\(чел\.\)|Таблица\s+\d+|$)",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex MetricBlock = new(
        @"(?<![\d.,])(?<first>\d+(?:[,.]\d+)?%?)\s+(?<second>\d+(?:[,.]\d+)?%?)\s+(?<roster>\d+)\s+(?<passed>\d+)\s+(?<notAdmitted>\d+)\s+(?<absent>\d+)(?!\d)",
        RegexOptions.CultureInvariant);

    private static readonly Regex CoordinateRowNumber = new(
        @"^\d+\.\d+\.$",
        RegexOptions.CultureInvariant);

    public static HistoricalReportAggregateDto Parse(byte[] pdfBytes, string period)
    {
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(period);

        using var pdf = new PdfDocument(new PdfReader(new MemoryStream(pdfBytes, writable: false)));
        var pageTexts = new List<string>(pdf.GetNumberOfPages());
        var positionRows = new List<(string Number, string Group, string Discipline)>();
        var positionAppendixRows = new List<(int AppendixNumber, string Group, string Details)>();
        var activeAppendixNumber = 0;
        for (var pageNumber = 1; pageNumber <= pdf.GetNumberOfPages(); pageNumber++)
        {
            var page = pdf.GetPage(pageNumber);
            var pageText = PdfTextExtractor.GetTextFromPage(page);
            pageTexts.Add(pageText);
            foreach (var line in pageText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var appendixMatch = Regex.Match(line.Trim(), @"^Приложение\s+(?<number>\d{1,2})\s*\.?$");
                if (appendixMatch.Success &&
                    int.TryParse(appendixMatch.Groups["number"].Value, out var appendixNumber) &&
                    appendixNumber is >= 3 and <= 12)
                    activeAppendixNumber = appendixNumber;
            }

            var listener = new PositionListener();
            new PdfCanvasProcessor(listener).ProcessPageContent(page);
            positionRows.AddRange(ReadPositionRows(listener.Chunks));
            if (activeAppendixNumber is >= 3 and <= 12)
            {
                positionAppendixRows.AddRange(ReadPositionAppendixRows(listener.Chunks)
                    .Select(row => (activeAppendixNumber, row.Group, row.Details)));
            }
        }

        var reportText = string.Join(Environment.NewLine, pageTexts);
        if (pdf.GetNumberOfPages() != 93 ||
            !reportText.Contains("Приложение 12", StringComparison.Ordinal) ||
            !reportText.Contains("8993", StringComparison.Ordinal))
            throw new InvalidDataException("PDF не совпадает с исходным аналитическим отчётом за 2023/2024 учебный год.");

        var facultySummaries = ParseFacultySummaries(reportText);
        var assessmentTables = ParseAssessmentTables(reportText);
        AddPositionExtractedDisciplineNames(assessmentTables, positionRows);
        var appendices = ParseAppendices(reportText, positionAppendixRows);
        var abbreviations = ParseAbbreviations(reportText);
        var originalOrderAppendixPdf = ExtractOrderAppendixPdf(pdf, pageTexts);
        var introduction = ParseIntroduction(pageTexts);
        var facultyOverviews = ParseFacultyOverviews(pageTexts);
        var summaryAfterTable1 = ExtractParagraphBlock(
            reportText,
            @"В Таблице 2 представлены данные",
            @"(?m)^\s*Таблица\s+2\s*[–-]");
        var summaryAfterTable2 = ExtractParagraphBlock(
            reportText,
            @"В проверке ОЗ участвовали обучающиеся из 203 учебных групп",
            @"(?m)^\s*Таблица\s+3\s*[–-]");
        var summaryAfterTable3 = ExtractParagraphBlock(
            reportText,
            @"В рамках проверки было охвачено 118 ОП",
            @"(?m)^\s*1\s+Результаты проверки остаточных знаний");
        var conclusions = ExtractParagraphBlock(
            reportText,
            @"(?m)^\s*Выводы\s*$",
            @"(?m)^\s*Приложение\s+1\s*$");

        if (facultySummaries.Count != 10 ||
            assessmentTables.Count != 20 ||
            assessmentTables.Sum(table => table.Rows.Count) != 404 ||
            appendices.Count != 10 ||
            appendices.Sum(appendix => appendix.Groups.Count) != 203 ||
            abbreviations.Count != 55 ||
            originalOrderAppendixPdf.Length == 0 ||
            introduction.Count == 0 ||
            facultyOverviews.Count != 10 ||
            facultyOverviews.Any(section => section.Paragraphs.Count == 0 || section.Name.Length == 0) ||
            assessmentTables.Any(table => table.DiscussionParagraphs.Count == 0) ||
            summaryAfterTable1.Count == 0 ||
            summaryAfterTable2.Count == 0 ||
            summaryAfterTable3.Count == 0 ||
            conclusions.Count == 0)
            throw new InvalidDataException(
                $"Не удалось полностью разобрать отчёт: сводок {facultySummaries.Count}/10, " +
                $"таблиц результатов {assessmentTables.Count}/20, строк " +
                $"{assessmentTables.Sum(table => table.Rows.Count)}/404, " +
                $"приложений {appendices.Count}/10, групп в приложениях " +
                $"{appendices.Sum(appendix => appendix.Groups.Count)}/203 " +
                $"({string.Join(", ", appendices.Select(item => $"{item.FacultyAbbreviation}:{item.Groups.Count}"))}), " +
                $"сокращений {abbreviations.Count}/55, введение {introduction.Count}, " +
                $"разделов факультетов {facultyOverviews.Count}/10 " +
                $"({facultyOverviews.Count(section => section.Paragraphs.Count > 0)} заполнено), " +
                $"обсуждений таблиц {assessmentTables.Count(table => table.DiscussionParagraphs.Count > 0)}/20, " +
                $"сводных пояснений {summaryAfterTable1.Count},{summaryAfterTable2.Count},{summaryAfterTable3.Count}, " +
                $"выводы {conclusions.Count}.");

        var totals = ParseSummaryTotals(reportText);
        var facultyByName = facultySummaries.ToDictionary(item => item.Abbreviation, StringComparer.Ordinal);
        var mergedFaculty = FacultyAbbreviations.Select(abbreviation =>
        {
            var attendance = facultyByName[abbreviation];
            return new HistoricalReportFacultyDto
            {
                Abbreviation = attendance.Abbreviation,
                Name = facultyOverviews[Array.IndexOf(FacultyAbbreviations, abbreviation)].Name,
                OverviewParagraphs = facultyOverviews[Array.IndexOf(FacultyAbbreviations, abbreviation)].Paragraphs,
                RosterCount = attendance.RosterCount,
                ParticipationPercent = attendance.ParticipationPercent,
                NotAdmittedPercent = attendance.NotAdmittedPercent,
                AbsentPercent = attendance.AbsentPercent,
                GroupCount = ParseIntSummary(reportText, 2, abbreviation, 0),
                GroupDisciplineCount = ParseIntSummary(reportText, 2, abbreviation, 1),
                ExamCount = ParseIntSummary(reportText, 2, abbreviation, 2),
                CreditCount = ParseIntSummary(reportText, 2, abbreviation, 3),
                ProgramCount = ParseIntSummary(reportText, 3, abbreviation, 0),
                BachelorProgramCount = ParseNullableIntSummary(reportText, 3, abbreviation, 1),
                SpecialistProgramCount = ParseNullableIntSummary(reportText, 3, abbreviation, 2),
                MasterProgramCount = ParseNullableIntSummary(reportText, 3, abbreviation, 3)
            };
        }).ToList();

        if (mergedFaculty.Sum(item => item.RosterCount) != totals.RosterCount ||
            mergedFaculty.Sum(item => item.GroupCount) != totals.GroupCount ||
            mergedFaculty.Sum(item => item.GroupDisciplineCount) != totals.GroupDisciplineCount ||
            mergedFaculty.Sum(item => item.ExamCount) != totals.ExamCount ||
            mergedFaculty.Sum(item => item.CreditCount) != totals.CreditCount ||
            mergedFaculty.Sum(item => item.ProgramCount) != totals.ProgramCount)
            throw new InvalidDataException("Суммы по факультетам не совпали с итогами исходного отчёта.");

        return new HistoricalReportAggregateDto
        {
            Period = period,
            GeneratedAt = DateTime.UtcNow,
            TotalRosterCount = totals.RosterCount,
            ParticipationPercent = totals.ParticipationPercent,
            NotAdmittedPercent = totals.NotAdmittedPercent,
            AbsentPercent = totals.AbsentPercent,
            TotalGroupCount = totals.GroupCount,
            TotalGroupDisciplineCount = totals.GroupDisciplineCount,
            TotalExamCount = totals.ExamCount,
            TotalCreditCount = totals.CreditCount,
            TotalProgramCount = totals.ProgramCount,
            TotalBachelorProgramCount = totals.BachelorProgramCount,
            TotalSpecialistProgramCount = totals.SpecialistProgramCount,
            TotalMasterProgramCount = totals.MasterProgramCount,
            IntroductionParagraphs = introduction,
            SummaryAfterTable1Paragraphs = summaryAfterTable1,
            SummaryAfterTable2Paragraphs = summaryAfterTable2,
            SummaryAfterTable3Paragraphs = summaryAfterTable3,
            ConclusionParagraphs = conclusions,
            OriginalOrderAppendixPdf = originalOrderAppendixPdf,
            Abbreviations = abbreviations,
            Faculties = mergedFaculty,
            AssessmentTables = assessmentTables,
            Appendices = appendices
        };
    }

    private static List<HistoricalReportFacultyDto> ParseFacultySummaries(string reportText)
    {
        var rows = ReadSummaryRows(reportText, 1);
        return FacultyAbbreviations.Select(abbreviation =>
        {
            if (!rows.TryGetValue(abbreviation, out var values) || values.Length != 4)
                throw new InvalidDataException($"В таблице 1 отсутствует строка факультета {abbreviation}.");
            return new HistoricalReportFacultyDto
            {
                Abbreviation = abbreviation,
                RosterCount = ParseInt(values[0]),
                ParticipationPercent = values[1],
                NotAdmittedPercent = values[2],
                AbsentPercent = values[3]
            };
        }).ToList();
    }

    private static List<HistoricalReportAssessmentTableDto> ParseAssessmentTables(string reportText)
    {
        var normalizedText = Regex.Replace(reportText, @"\s+", " ");
        var headings = AssessmentHeading.Matches(normalizedText);
        var tables = new List<HistoricalReportAssessmentTableDto>();
        for (var index = 0; index < headings.Count; index++)
        {
            var heading = headings[index];
            var tableNumber = ParseInt(heading.Groups["number"].Value);
            if (tableNumber is < 4 or > 23)
                continue;

            var segmentEnd = index + 1 < headings.Count
                ? headings[index + 1].Index
                : normalizedText.Length;
            var segment = normalizedText[(heading.Index + heading.Length)..segmentEnd];
            var faculty = FindFacultyAbbreviation(heading.Groups["faculty"].Value);
            var rows = new List<HistoricalReportAssessmentRowDto>();
            foreach (Match rowMatch in AssessmentRow.Matches(segment))
            {
                rows.Add(ParseAssessmentRow(
                    rowMatch.Groups["number"].Value,
                    rowMatch.Groups["group"].Value,
                    rowMatch.Groups["body"].Value));
            }

            tables.Add(new HistoricalReportAssessmentTableDto
            {
                TableNumber = tableNumber,
                FacultyAbbreviation = faculty,
                AssessmentType = heading.Groups["type"].Value.StartsWith("зач", StringComparison.OrdinalIgnoreCase)
                    ? "зачёт"
                    : "экзамен",
                DiscussionParagraphs = ParseTableDiscussion(reportText, tableNumber),
                Rows = rows
            });
        }

        return tables;
    }

    internal static HistoricalReportAssessmentRowDto ParseAssessmentRow(
        string number,
        string group,
        string body)
    {
        body = body.Trim();
        var metricMatch = MetricBlock.Matches(body).Cast<Match>().LastOrDefault();
        var discipline = metricMatch is not null
            ? body.Remove(metricMatch.Index, metricMatch.Length).Trim()
            : body;
        return new HistoricalReportAssessmentRowDto
        {
            Number = number,
            GroupName = group,
            DisciplineName = NormalizeText(discipline),
            FirstResult = metricMatch?.Groups["first"].Value ?? string.Empty,
            SecondResult = metricMatch?.Groups["second"].Value ?? string.Empty,
            RosterCount = metricMatch is null ? null : ParseNullableInt(metricMatch, "roster"),
            PassedCount = metricMatch is null ? null : ParseNullableInt(metricMatch, "passed"),
            NotAdmittedCount = metricMatch is null ? null : ParseNullableInt(metricMatch, "notAdmitted"),
            AbsentCount = metricMatch is null ? null : ParseNullableInt(metricMatch, "absent")
        };
    }

    private static List<string> ParseIntroduction(IReadOnlyList<string> pageTexts)
    {
        var startPage = Array.FindIndex(pageTexts.ToArray(), page =>
            page.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => line.Trim() == "Введение"));
        var endPage = Array.FindIndex(pageTexts.ToArray(), page =>
            page.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => Regex.IsMatch(line.Trim(), @"^Таблица\s+1\s*[–-]")));
        if (startPage < 0 || endPage <= startPage)
            return [];

        var startLines = pageTexts[startPage].Split(new[] { '\r', '\n' });
        var endLines = pageTexts[endPage].Split(new[] { '\r', '\n' });
        var startLine = Array.FindIndex(startLines, line => line.Trim() == "Введение") + 1;
        var endLine = Array.FindIndex(endLines, line =>
            Regex.IsMatch(line.Trim(), @"^Таблица\s+1\s*[–-]"));
        return ExtractParagraphsFromPages(pageTexts, startPage, startLine, endPage, endLine);
    }

    private static List<(string Name, List<string> Paragraphs)> ParseFacultyOverviews(
        IReadOnlyList<string> pageTexts)
    {
        var overviewPages = new List<(string Name, List<string> Paragraphs)>();
        foreach (var pageText in pageTexts)
        {
            var lines = pageText.Split(new[] { '\r', '\n' });
            var headingLine = Array.FindIndex(lines, line => Regex.IsMatch(
                line.Trim(),
                @"^\d{1,2}\s+Результаты проверки остаточных знаний",
                RegexOptions.CultureInvariant));
            if (headingLine < 0)
                continue;

            var startLine = Array.FindIndex(lines, line =>
                line.Trim().StartsWith("В проверке остаточных знаний", StringComparison.Ordinal));
            var endLine = Array.FindIndex(lines, line =>
                Regex.IsMatch(line.Trim(), @"^Таблица\s+\d+\s*[–-]\s*Результаты проверки ОЗ"));
            if (startLine >= 0 && endLine > startLine)
            {
                var name = Regex.Replace(
                    NormalizeText(string.Join(" ", lines[headingLine..startLine])),
                    @"^\d{1,2}\s+Результаты проверки остаточных знаний\s*",
                    string.Empty,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                overviewPages.Add((name.Trim(), NormalizeParagraphs(lines[startLine..endLine])));
            }
        }

        return overviewPages;
    }

    private static List<string> ParseTableDiscussion(string reportText, int tableNumber)
    {
        var endPattern = tableNumber < 23
            ? $@"(?m)^\s*Таблица\s+{tableNumber + 1}\s*[–-]\s*Результаты проверки ОЗ"
            : @"(?m)^\s*Выводы\s*$";
        return ExtractParagraphBlock(
            reportText,
            $@"В Таблице\s+{tableNumber}\s+отражены результаты ПОЗ",
            endPattern);
    }

    private static List<string> ExtractParagraphBlock(
        string text,
        string startPattern,
        string endPattern)
    {
        var options = RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant;
        var start = Regex.Match(text, startPattern, options);
        if (!start.Success)
            return [];
        var end = new Regex(endPattern, options).Match(text, start.Index + start.Length);
        if (!end.Success || end.Index <= start.Index)
            return [];
        return NormalizeParagraphs(text[start.Index..end.Index].Split(new[] { '\r', '\n' }));
    }

    private static List<string> ExtractParagraphsFromPages(
        IReadOnlyList<string> pages,
        int startPage,
        int startLine,
        int endPage,
        int endLine)
    {
        var lines = new List<string>();
        for (var pageIndex = startPage; pageIndex <= endPage; pageIndex++)
        {
            var pageLines = pages[pageIndex].Split(new[] { '\r', '\n' });
            var first = pageIndex == startPage ? startLine : 0;
            var last = pageIndex == endPage ? endLine : pageLines.Length;
            lines.AddRange(pageLines[first..last]);
            lines.Add(string.Empty);
        }
        return NormalizeParagraphs(lines);
    }

    private static List<string> NormalizeParagraphs(IEnumerable<string> lines)
    {
        var paragraphs = new List<string>();
        var current = new StringBuilder();

        void SaveParagraph()
        {
            var text = NormalizeText(current.ToString());
            if (text.Length > 0)
                paragraphs.Add(text);
            current.Clear();
        }

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                SaveParagraph();
                continue;
            }
            if (Regex.IsMatch(line, @"^\d{1,3}$", RegexOptions.CultureInvariant))
                continue;
            if (current.Length > 0)
                current.Append(' ');
            current.Append(line);
        }
        SaveParagraph();
        return paragraphs;
    }

    internal static IReadOnlyList<(string Group, string Details)> ReadPositionAppendixRows(
        IReadOnlyList<(float X, float Y, string Text)> chunks)
    {
        var ordered = chunks.OrderByDescending(chunk => chunk.Y).ThenBy(chunk => chunk.X).ToList();
        var lines = new List<List<(float X, float Y, string Text)>>();
        foreach (var chunk in ordered)
        {
            var line = lines.LastOrDefault();
            if (line is null || Math.Abs(line[0].Y - chunk.Y) > 1.2f)
                lines.Add([chunk]);
            else
                line.Add(chunk);
        }

        var anchors = lines
            .Where(line => line[0].Y is >= 70 and <= 420)
            .Select(line => (Group: JoinChunks(line.Where(chunk => chunk.X is >= 70 and < 130)), line[0].Y))
            .Where(anchor => Regex.IsMatch(
                anchor.Group,
                @"^\d{3}-\d{3,4}$",
                RegexOptions.CultureInvariant))
            .ToList();
        var rows = new List<(string Group, string Details)>();
        for (var index = 0; index < anchors.Count; index++)
        {
            var top = anchors[index].Y;
            var bottom = index + 1 < anchors.Count ? anchors[index + 1].Y : 70f;
            var rowChunks = ordered.Where(chunk =>
                chunk.Y <= top + 1.2f && chunk.Y > bottom + 1.2f && chunk.Y > 70f);
            var direction = JoinPositionColumn(rowChunks.Where(chunk => chunk.X is >= 130 and < 290));
            var program = JoinPositionColumn(rowChunks.Where(chunk => chunk.X is >= 290 and < 430));
            var disciplines = JoinPositionColumn(rowChunks.Where(chunk => chunk.X is >= 430 and < 590));
            var departments = JoinPositionColumn(rowChunks.Where(chunk => chunk.X is >= 590 and < 655));
            var teachers = JoinPositionColumn(rowChunks.Where(chunk => chunk.X >= 655));

            if (direction.Length == 0 || program.Length == 0 || disciplines.Length == 0)
                continue;

            var details = new List<string>
            {
                $"Шифр и наименование направления: {direction}",
                $"Образовательная программа: {program}",
                $"Дисциплины: {disciplines}"
            };
            if (departments.Length > 0)
                details.Add($"Кафедры: {departments}");
            if (teachers.Length > 0)
                details.Add($"Преподаватели: {teachers}");
            rows.Add((anchors[index].Group, string.Join("; ", details)));
        }

        return rows;
    }

    private static string JoinPositionColumn(
        IEnumerable<(float X, float Y, string Text)> chunks)
    {
        var lines = new List<List<(float X, float Y, string Text)>>();
        foreach (var chunk in chunks.OrderByDescending(chunk => chunk.Y).ThenBy(chunk => chunk.X))
        {
            var line = lines.LastOrDefault();
            if (line is null || Math.Abs(line[0].Y - chunk.Y) > 1.2f)
                lines.Add([chunk]);
            else
                line.Add(chunk);
        }

        return NormalizeText(string.Join(" ", lines.Select(JoinChunks)));
    }

    private static List<HistoricalReportAppendixDto> ParseAppendices(
        string reportText,
        IReadOnlyList<(int AppendixNumber, string Group, string Details)> positionRows)
    {
        var lines = reportText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var appendices = new List<HistoricalReportAppendixDto>();
        var positionedDetails = positionRows
            .GroupBy(row => (row.AppendixNumber, row.Group))
            .ToDictionary(group => group.Key, group => group.Last().Details);
        List<HistoricalReportAppendixGroupDto>? groups = null;
        var currentNumber = 0;
        var appendixSectionStarted = false;
        var currentGroup = string.Empty;
        var currentDetails = new StringBuilder();

        void SaveGroup()
        {
            if (groups is null || string.IsNullOrEmpty(currentGroup))
                return;
            var sourceDetails = NormalizeText(currentDetails.ToString());
            if (positionedDetails.TryGetValue((currentNumber, currentGroup), out var positioned))
                sourceDetails = positioned;
            groups.Add(new HistoricalReportAppendixGroupDto
            {
                GroupName = currentGroup,
                SourceDetails = sourceDetails
            });
            currentGroup = string.Empty;
            currentDetails.Clear();
        }

        void SaveAppendix()
        {
            SaveGroup();
            if (groups is null)
                return;
            appendices.Add(new HistoricalReportAppendixDto
            {
                Number = currentNumber,
                FacultyAbbreviation = FacultyAbbreviations[currentNumber - 3],
                Groups = groups
            });
            groups = null;
        }

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var line = lines[lineIndex].Trim();
            var appendixMatch = Regex.Match(line, @"^Приложение\s+(?<number>\d{1,2})\s*\.?$");
            if (appendixMatch.Success)
            {
                var number = ParseInt(appendixMatch.Groups["number"].Value);
                if (number == 1)
                {
                    appendixSectionStarted = true;
                    continue;
                }
                if (!appendixSectionStarted)
                    continue;
                if (number is >= 3 and <= 12)
                {
                    SaveAppendix();
                    currentNumber = number;
                    groups = [];
                    continue;
                }
            }

            if (groups is null)
                continue;

            var groupMatch = Regex.Match(
                line,
                @"^\d{1,2}\s+(?<group>\d{3}-\d{3,4})(?<details>.*)$",
                RegexOptions.CultureInvariant);
            if (!groupMatch.Success)
            {
                var splitGroupMatch = Regex.Match(
                    line,
                    @"^\d{1,2}\s+(?<prefix>\d{3})-\s*(?<details>.*)$",
                    RegexOptions.CultureInvariant);
                if (splitGroupMatch.Success && lineIndex + 1 < lines.Length)
                {
                    var continuation = Regex.Match(
                        lines[lineIndex + 1].Trim(),
                        @"^(?<suffix>\d{3,4})\s+(?<details>.*)$",
                        RegexOptions.CultureInvariant);
                    if (continuation.Success)
                    {
                        SaveGroup();
                        currentGroup = $"{splitGroupMatch.Groups["prefix"].Value}-{continuation.Groups["suffix"].Value}";
                        AppendDetail(splitGroupMatch.Groups["details"].Value);
                        AppendDetail(continuation.Groups["details"].Value);
                        lineIndex++;
                        continue;
                    }
                }
            }
            if (groupMatch.Success)
            {
                SaveGroup();
                currentGroup = groupMatch.Groups["group"].Value;
                AppendDetail(groupMatch.Groups["details"].Value);
                continue;
            }

            if (IsAppendixNoise(line))
                continue;
            if (!string.IsNullOrWhiteSpace(currentGroup))
                AppendDetail(line);
        }

        SaveAppendix();
        return appendices;

        void AppendDetail(string line)
        {
            var value = NormalizeText(line);
            if (value.Length == 0)
                return;
            if (currentDetails.Length > 0)
                currentDetails.Append(' ');
            currentDetails.Append(value);
        }
    }

    private static List<HistoricalReportAbbreviationDto> ParseAbbreviations(string reportText)
    {
        var lines = reportText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var start = FindStandaloneAppendixMarker(lines, 2, 0);
        var end = FindStandaloneAppendixMarker(lines, 3, start + 1);
        if (start < 0 || end < 0)
            throw new InvalidDataException("Не удалось найти приложение со списком сокращений.");

        var abbreviations = new List<HistoricalReportAbbreviationDto>();
        var currentNumber = 0;
        var currentText = new StringBuilder();

        void SaveRow()
        {
            if (currentNumber == 0)
                return;
            abbreviations.Add(new HistoricalReportAbbreviationDto
            {
                Number = currentNumber,
                SourceText = NormalizeText(currentText.ToString())
            });
            currentNumber = 0;
            currentText.Clear();
        }

        for (var index = start + 1; index < end; index++)
        {
            var line = lines[index].Trim();
            if (Regex.IsMatch(line, @"^1\s+2\s+3$", RegexOptions.CultureInvariant) ||
                line.StartsWith("№ ", StringComparison.Ordinal) ||
                Regex.IsMatch(line, @"^\d{1,2}$", RegexOptions.CultureInvariant))
                continue;

            var rowMatch = Regex.Match(
                line,
                @"^(?<number>\d{1,2})\s+(?<text>.+)$",
                RegexOptions.CultureInvariant);
            if (rowMatch.Success)
            {
                var number = ParseInt(rowMatch.Groups["number"].Value);
                if (number is >= 1 and <= 55)
                {
                    SaveRow();
                    currentNumber = number;
                    AppendText(rowMatch.Groups["text"].Value);
                    continue;
                }
            }

            if (currentNumber > 0)
                AppendText(line);
        }
        SaveRow();
        return abbreviations;

        void AppendText(string value)
        {
            if (currentText.Length > 0)
                currentText.Append(' ');
            currentText.Append(value);
        }
    }

    private static byte[] ExtractOrderAppendixPdf(PdfDocument sourcePdf, IReadOnlyList<string> pageTexts)
    {
        var startPage = Array.FindIndex(pageTexts.ToArray(), page =>
            page.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => line.Trim() == "Приложение 1")) + 1;
        var endPage = Array.FindIndex(pageTexts.ToArray(), page =>
            page.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => line.Trim() == "Приложение 2")) + 1;
        if (startPage <= 0 || endPage <= startPage)
            throw new InvalidDataException("Не удалось определить страницы приложения с приказом.");

        using var stream = new MemoryStream();
        using (var appendixPdf = new PdfDocument(new iText.Kernel.Pdf.PdfWriter(stream)))
            sourcePdf.CopyPagesTo(startPage, endPage - 1, appendixPdf);
        return stream.ToArray();
    }

    private static int FindStandaloneAppendixMarker(IReadOnlyList<string> lines, int number, int startIndex)
    {
        var marker = $"Приложение {number}";
        for (var index = Math.Max(0, startIndex); index < lines.Count; index++)
        {
            if (lines[index].Trim().TrimEnd('.') == marker)
                return index;
        }
        return -1;
    }

    internal static void AddPositionExtractedDisciplineNames(
        List<HistoricalReportAssessmentTableDto> tables,
        IReadOnlyList<(string Number, string Group, string Discipline)> positionRows)
    {
        var positionIndex = 0;
        for (var tableIndex = 0; tableIndex < tables.Count; tableIndex++)
        {
            var table = tables[tableIndex];
            var rows = new List<HistoricalReportAssessmentRowDto>(table.Rows.Count);
            foreach (var row in table.Rows)
            {
                var matchIndex = -1;
                for (var index = positionIndex; index < positionRows.Count; index++)
                {
                    if (positionRows[index].Number == row.Number &&
                        positionRows[index].Group == row.GroupName)
                    {
                        matchIndex = index;
                        break;
                    }
                }

                if (matchIndex < 0)
                {
                    rows.Add(row);
                    continue;
                }

                var positioned = positionRows[matchIndex];
                positionIndex = matchIndex + 1;
                rows.Add(string.IsNullOrWhiteSpace(positioned.Discipline)
                    ? row
                    : new HistoricalReportAssessmentRowDto
                    {
                        Number = row.Number,
                        GroupName = row.GroupName,
                        DisciplineName = positioned.Discipline,
                        FirstResult = row.FirstResult,
                        SecondResult = row.SecondResult,
                        RosterCount = row.RosterCount,
                        PassedCount = row.PassedCount,
                        NotAdmittedCount = row.NotAdmittedCount,
                        AbsentCount = row.AbsentCount
                    });
            }

            tables[tableIndex] = new HistoricalReportAssessmentTableDto
            {
                TableNumber = table.TableNumber,
                FacultyAbbreviation = table.FacultyAbbreviation,
                AssessmentType = table.AssessmentType,
                DiscussionParagraphs = table.DiscussionParagraphs,
                Rows = rows
            };
        }
    }

    internal static IReadOnlyList<(string Number, string Group, string Discipline)> ReadPositionRows(
        IReadOnlyList<(float X, float Y, string Text)> chunks)
    {
        var ordered = chunks.OrderByDescending(chunk => chunk.Y).ThenBy(chunk => chunk.X).ToList();
        var lines = new List<List<(float X, float Y, string Text)>>();
        foreach (var chunk in ordered)
        {
            var line = lines.LastOrDefault();
            if (line is null || Math.Abs(line[0].Y - chunk.Y) > 1.2f)
            {
                lines.Add([chunk]);
                continue;
            }
            line.Add(chunk);
        }

        var anchors = new List<(string Number, string Group, float Y)>();
        foreach (var line in lines)
        {
            var number = JoinChunks(line.Where(chunk => chunk.X < 100));
            if (!CoordinateRowNumber.IsMatch(number))
                continue;
            var group = JoinChunks(line.Where(chunk => chunk.X is >= 100 and < 129));
            if (!Regex.IsMatch(group, @"^\d{3}-\d{3,4}$", RegexOptions.CultureInvariant))
                continue;
            anchors.Add((number[..^1], group, line[0].Y));
        }

        var disciplineChunksByRow = anchors
            .Select(_ => new List<(float X, float Y, string Text)>())
            .ToArray();
        foreach (var chunk in ordered.Where(chunk => chunk.X is >= 129 and < 290))
        {
            var nearestIndex = -1;
            var nearestDistance = float.MaxValue;
            for (var index = 0; index < anchors.Count; index++)
            {
                var distance = Math.Abs(anchors[index].Y - chunk.Y);
                if (distance < nearestDistance)
                {
                    nearestIndex = index;
                    nearestDistance = distance;
                }
            }

            if (nearestIndex < 0)
                continue;

            var maximumDistance = 8f;
            if (nearestIndex > 0)
                maximumDistance = Math.Min(
                    maximumDistance,
                    Math.Abs(anchors[nearestIndex - 1].Y - anchors[nearestIndex].Y) / 2f);
            if (nearestIndex + 1 < anchors.Count)
                maximumDistance = Math.Min(
                    maximumDistance,
                    Math.Abs(anchors[nearestIndex].Y - anchors[nearestIndex + 1].Y) / 2f);
            maximumDistance = Math.Max(5f, maximumDistance);

            if (nearestDistance <= maximumDistance)
                disciplineChunksByRow[nearestIndex].Add(chunk);
        }

        var rows = new List<(string Number, string Group, string Discipline)>(anchors.Count);
        for (var index = 0; index < anchors.Count; index++)
        {
            var disciplineLines = new List<List<(float X, float Y, string Text)>>();
            foreach (var chunk in disciplineChunksByRow[index]
                         .OrderByDescending(chunk => chunk.Y)
                         .ThenBy(chunk => chunk.X))
            {
                var line = disciplineLines.LastOrDefault();
                if (line is null || Math.Abs(line[0].Y - chunk.Y) > 1.2f)
                    disciplineLines.Add([chunk]);
                else
                    line.Add(chunk);
            }

            var discipline = NormalizeText(string.Join(" ",
                disciplineLines.Select(JoinChunks)));
            rows.Add((anchors[index].Number, anchors[index].Group, discipline));
        }

        return rows;
    }

    private static string JoinChunks(IEnumerable<(float X, float Y, string Text)> chunks) =>
        NormalizeText(string.Concat(chunks.OrderBy(chunk => chunk.X).Select(chunk => chunk.Text)));

    private static Dictionary<string, string[]> ReadSummaryRows(string reportText, int tableNumber)
    {
        var lines = reportText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var headerPattern = new Regex(
            $@"^Таблица\s+{tableNumber}\s*[–-]",
            RegexOptions.CultureInvariant);
        var nextTablePattern = new Regex(@"^Таблица\s+\d+\s*[–-]", RegexOptions.CultureInvariant);
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var started = false;
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (headerPattern.IsMatch(line))
            {
                started = true;
                continue;
            }
            if (started && nextTablePattern.IsMatch(line))
                break;
            if (!started)
                continue;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !int.TryParse(parts[0], out var rowNumber) ||
                rowNumber is < 1 or > 10 || !FacultyAbbreviations.Contains(NormalizeFaculty(parts[1])))
                continue;
            var abbreviation = NormalizeFaculty(parts[1]);
            result[abbreviation] = parts.Skip(2).ToArray();
        }

        return result;
    }

    private static int ParseIntSummary(string reportText, int tableNumber, string faculty, int valueIndex)
    {
        var rows = ReadSummaryRows(reportText, tableNumber);
        if (!rows.TryGetValue(faculty, out var values) || valueIndex >= values.Length)
            throw new InvalidDataException($"В таблице {tableNumber} отсутствует показатель для {faculty}.");
        return ParseInt(values[valueIndex]);
    }

    private static int? ParseNullableIntSummary(string reportText, int tableNumber, string faculty, int valueIndex)
    {
        var rows = ReadSummaryRows(reportText, tableNumber);
        if (!rows.TryGetValue(faculty, out var values) || valueIndex >= values.Length)
            throw new InvalidDataException($"В таблице {tableNumber} отсутствует показатель для {faculty}.");
        return ParseNullableInt(values[valueIndex]);
    }

    private static (
        int RosterCount,
        string ParticipationPercent,
        string NotAdmittedPercent,
        string AbsentPercent,
        int GroupCount,
        int GroupDisciplineCount,
        int ExamCount,
        int CreditCount,
        int ProgramCount,
        int BachelorProgramCount,
        int SpecialistProgramCount,
        int MasterProgramCount) ParseSummaryTotals(string reportText)
    {
        var lines = reportText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .ToList();
        var rosterLine = lines.FirstOrDefault(line => line.StartsWith("Всего по ", StringComparison.Ordinal))
            ?? throw new InvalidDataException("В таблице 1 отсутствует итоговая строка.");
        var rosterParts = rosterLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var groupLine = lines.FirstOrDefault(line => line.StartsWith("Итого:", StringComparison.Ordinal) &&
            line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 5)
            ?? throw new InvalidDataException("В таблице 2 отсутствует итоговая строка.");
        var programLine = lines.SkipWhile(line => !line.StartsWith("Таблица 3", StringComparison.Ordinal))
            .Skip(1)
            .FirstOrDefault(line => line.StartsWith("Итого:", StringComparison.Ordinal))
            ?? throw new InvalidDataException("В таблице 3 отсутствует итоговая строка.");
        var groupParts = groupLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var programParts = programLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (
            ParseInt(rosterParts[2]),
            rosterParts[3],
            rosterParts[4],
            rosterParts[5],
            ParseInt(groupParts[1]),
            ParseInt(groupParts[2]),
            ParseInt(groupParts[3]),
            ParseInt(groupParts[4]),
            ParseInt(programParts[1]),
            ParseInt(programParts[2]),
            ParseInt(programParts[3]),
            ParseInt(programParts[4]));
    }

    private static string FindFacultyAbbreviation(string value)
    {
        var normalized = NormalizeText(value).ToUpperInvariant().Replace('I', 'И');
        if (normalized.Contains("ИДИЖ", StringComparison.Ordinal))
            return "ИИДиЖ";
        foreach (var abbreviation in FacultyAbbreviations.OrderByDescending(item => item.Length))
        {
            if (normalized.Contains(abbreviation.ToUpperInvariant(), StringComparison.Ordinal))
                return abbreviation;
        }
        throw new InvalidDataException($"Не удалось определить факультет в заголовке таблицы: {value}");
    }

    private static string NormalizeFaculty(string value)
    {
        var normalized = value.ToUpperInvariant().Replace('I', 'И');
        if (normalized is "ИДИЖ" or "ИИДИЖ")
            return "ИИДиЖ";
        if (normalized is "ПИШЭ" or "ПИШ")
            return "ПИШ";
        return FacultyAbbreviations.FirstOrDefault(item =>
            item.ToUpperInvariant() == normalized) ?? value;
    }

    private static bool IsAppendixNoise(string line) =>
        line.StartsWith("№ ", StringComparison.Ordinal) ||
        line.StartsWith("Группа ", StringComparison.Ordinal) ||
        line.StartsWith("направления", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("программа", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("Образовательная", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("Дисциплина", StringComparison.OrdinalIgnoreCase) ||
        Regex.IsMatch(line, @"^\d{1,2}$", RegexOptions.CultureInvariant);

    private static int ParseInt(string value) =>
        int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);

    private static int? ParseNullableInt(string value) =>
        value is "-" or "—" or "–"
            ? null
            : ParseInt(value);

    private static int? ParseNullableInt(Match match, string groupName) =>
        match.Success && int.TryParse(match.Groups[groupName].Value, out var value) ? value : null;

    private static string NormalizeText(string value) =>
        Regex.Replace(value, @"\s+", " ").Trim();

    private sealed class PositionListener : IEventListener
    {
        public List<(float X, float Y, string Text)> Chunks { get; } = [];

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_TEXT || data is not TextRenderInfo text)
                return;
            var start = text.GetBaseline().GetStartPoint();
            Chunks.Add((start.Get(0), start.Get(1), text.GetText()));
        }

        public ICollection<EventType>? GetSupportedEvents() => null;
    }
}
