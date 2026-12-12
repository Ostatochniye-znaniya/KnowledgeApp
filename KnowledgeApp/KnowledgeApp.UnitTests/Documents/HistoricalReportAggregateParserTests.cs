using KnowledgeApp.Application.DTOs;
using KnowledgeApp.Application.Services;
using Xunit;

namespace KnowledgeApp.UnitTests.Documents;

public sealed class HistoricalReportAggregateParserTests
{
    [Fact]
    public void ReadPositionAppendixRows_CombinesWrappedCellsByColumn()
    {
        var rows = HistoricalReportAggregateParser.ReadPositionAppendixRows(
        [
            (82f, 200f, "221-711"),
            (139f, 200f, "27.03.02 Управление"),
            (139f, 190f, "качеством"),
            (294f, 200f, "Управление качеством"),
            (294f, 190f, "на производстве"),
            (436f, 200f, "Статистические методы в"),
            (436f, 190f, "управлении качеством производства"),
            (436f, 180f, "Логистика производства"),
            (591f, 200f, "ТУКвПУП"),
            (658f, 200f, "Кублашвили Оксана"),
            (658f, 190f, "Вячеславовна"),
            (658f, 180f, "Ивлев Сергей Петрович"),
            (82f, 150f, "221-721")
        ]);

        var row = Assert.Single(rows);
        Assert.Equal("221-711", row.Group);
        Assert.Contains(
            "Шифр и наименование направления: 27.03.02 Управление качеством",
            row.Details);
        Assert.Contains("Образовательная программа: Управление качеством на производстве", row.Details);
        Assert.Contains(
            "Дисциплины: Статистические методы в управлении качеством производства Логистика производства",
            row.Details);
        Assert.Contains("Кафедры: ТУКвПУП", row.Details);
        Assert.Contains(
            "Преподаватели: Кублашвили Оксана Вячеславовна Ивлев Сергей Петрович",
            row.Details);
    }

    [Fact]
    public void ReadPositionAppendixRows_UsesHeaderCoordinatesForShiftedColumns()
    {
        var firstPageRows = HistoricalReportAggregateParser.ReadPositionAppendixRows(
        [
            (130f, 260f, "Шифр и наименование"),
            (220f, 260f, "направления"),
            (440f, 260f, "Образовательная"),
            (530f, 260f, "программа"),
            (620f, 260f, "Дисциплины"),
            (790f, 260f, "Кафедры"),
            (950f, 260f, "Преподаватели"),
            (82f, 230f, "221-711"),
            (132f, 230f, "09.03.01 Информатика"),
            (442f, 230f, "Прикладная информатика"),
            (622f, 230f, "Базы данных"),
            (792f, 230f, "АиУ"),
            (952f, 230f, "Иванов Иван Иванович")
        ], null, out var detectedColumnStarts);

        Assert.NotNull(detectedColumnStarts);
        var row = Assert.Single(firstPageRows);
        Assert.Equal("221-711", row.Group);
        Assert.Contains("Шифр и наименование направления: 09.03.01 Информатика", row.Details);
        Assert.Contains("Образовательная программа: Прикладная информатика", row.Details);
        Assert.Contains("Дисциплины: Базы данных", row.Details);
        Assert.Contains("Кафедры: АиУ", row.Details);
        Assert.Contains("Преподаватели: Иванов Иван Иванович", row.Details);

        var nextPageRows = HistoricalReportAggregateParser.ReadPositionAppendixRows(
        [
            (82f, 230f, "221-721"),
            (132f, 230f, "09.03.02 Информационные системы"),
            (442f, 230f, "Прикладная информатика"),
            (622f, 230f, "Информатика"),
            (792f, 230f, "АиУ"),
            (952f, 230f, "Петров Петр Петрович")
        ], detectedColumnStarts, out var nextPageDetectedStarts);

        var nextPageRow = Assert.Single(nextPageRows);
        Assert.Null(nextPageDetectedStarts);
        Assert.Contains("Образовательная программа: Прикладная информатика", nextPageRow.Details);
        Assert.Contains("Преподаватели: Петров Петр Петрович", nextPageRow.Details);
    }

    [Fact]
    public void ReadPositionAppendixRows_JoinsCharacterChunksWithoutAddingLetterSpaces()
    {
        static IEnumerable<(float X, float Y, string Text)> SplitIntoCharacters(
            float startX,
            float y,
            string value) =>
            value.Select((character, index) => (startX + index * 2f, y, character.ToString()));

        var chunks = new List<(float X, float Y, string Text)>
        {
            (130f, 260f, "Шифр и наименование направления"),
            (440f, 260f, "Образовательная программа"),
            (620f, 260f, "Дисциплины"),
            (790f, 260f, "Кафедры"),
            (950f, 260f, "Преподаватели"),
            (82f, 230f, "221-711")
        };
        chunks.AddRange(SplitIntoCharacters(132f, 230f, "09.03.01 Технология"));
        chunks.AddRange(SplitIntoCharacters(442f, 230f, "Информационные системы"));
        chunks.AddRange(SplitIntoCharacters(622f, 230f, "Базы данных"));
        chunks.AddRange(SplitIntoCharacters(792f, 230f, "АиУ"));
        chunks.AddRange(SplitIntoCharacters(952f, 230f, "Иванов Иван"));

        var row = Assert.Single(HistoricalReportAggregateParser.ReadPositionAppendixRows(chunks));

        Assert.Contains("09.03.01 Технология", row.Details);
        Assert.DoesNotContain("Т е х н о л о г и я", row.Details);
        Assert.Contains("Информационные системы", row.Details);
    }

    [Fact]
    public void ReadPositionAppendixRows_CombinesGroupNumberSplitAcrossAdjacentLines()
    {
        var rows = HistoricalReportAggregateParser.ReadPositionAppendixRows(
        [
            (82f, 200f, "9 211-"),
            (139f, 200f, "09.03.02 Информационные"),
            (294f, 200f, "Информационные"),
            (436f, 200f, "Иностранный язык"),
            (591f, 200f, "ИЯ"),
            (658f, 200f, "Володина Елена"),
            (82f, 190f, "7211"),
            (139f, 190f, "системы и технологии"),
            (294f, 190f, "системы"),
            (658f, 190f, "Владимировна")
        ]);

        var row = Assert.Single(rows);
        Assert.Equal("211-7211", row.Group);
        Assert.Contains("Шифр и наименование направления: 09.03.02 Информационные системы и технологии", row.Details);
        Assert.Contains("Преподаватели: Володина Елена Владимировна", row.Details);
    }

    [Fact]
    public void ParseAssessmentRow_SeparatesMetricsAndReconstructsWrappedDiscipline()
    {
        var positionRows = HistoricalReportAggregateParser.ReadPositionRows(
        [
            (87f, 371f, "1.3."),
            (105f, 371f, "221-171"),
            (132f, 372f, "Программирование микроконтроллеров"),
            (87f, 357f, "1.4."),
            (105f, 357f, "221-171"),
            (132f, 362f, "Основы материаловедения и"),
            (132f, 353f, "сопротивления материалов"),
            (290f, 357f, "4,5"),
            (87f, 339f, "1.5."),
            (105f, 339f, "211-172"),
            (132f, 339f, "Разработка электронных блоков управления")
        ]);
        Assert.Equal(
            [
                ("1.3", "221-171", "Программирование микроконтроллеров"),
                ("1.4", "221-171", "Основы материаловедения и сопротивления материалов"),
                ("1.5", "211-172", "Разработка электронных блоков управления")
            ],
            positionRows);
        var row = HistoricalReportAggregateParser.ParseAssessmentRow(
            "1.4",
            "221-171",
            "4,5 4,5 37 21 9 7 сопротивления материалов");
        var tables = new List<HistoricalReportAssessmentTableDto>
        {
            new()
            {
                TableNumber = 10,
                FacultyAbbreviation = "ТФ",
                AssessmentType = "экзамен",
                Rows = [row]
            }
        };

        HistoricalReportAggregateParser.AddPositionExtractedDisciplineNames(tables, positionRows);

        var parsedRow = Assert.Single(tables[0].Rows);
        Assert.Equal("Основы материаловедения и сопротивления материалов", parsedRow.DisciplineName);
        Assert.Equal("4,5", parsedRow.FirstResult);
        Assert.Equal("4,5", parsedRow.SecondResult);
        Assert.Equal(37, parsedRow.RosterCount);
        Assert.Equal(21, parsedRow.PassedCount);
        Assert.Equal(9, parsedRow.NotAdmittedCount);
        Assert.Equal(7, parsedRow.AbsentCount);
    }

    [Fact]
    public void ReadPositionRows_AssociatesWrappedTextWithShiftedRowsWithoutMetricColumns()
    {
        var rows = HistoricalReportAggregateParser.ReadPositionRows(
        [
            (86f, 100f, "3.2."),
            (98f, 100f, "221"),
            (108f, 100f, "-"),
            (110f, 100f, "371"),
            (120f, 100f, "2"),
            (126f, 108f, "Основы баз"),
            (126f, 100f, "данных"),
            (271f, 100f, "83%"),
            (86f, 80f, "3.3."),
            (98f, 80f, "211"),
            (108f, 80f, "-"),
            (110f, 80f, "721"),
            (120f, 80f, "2"),
            (126f, 80f, "Инженерия требований"),
            (271f, 80f, "78%")
        ]);

        Assert.Equal(
            [
                ("3.2", "221-3712", "Основы баз данных"),
                ("3.3", "211-7212", "Инженерия требований")
            ],
            rows);
    }

    [Fact]
    public void ReadPositionAssessmentMetrics_ExtractsCountColumnsByCoordinate()
    {
        var rows = HistoricalReportAggregateParser.ReadPositionAssessmentMetrics(
        [
            (88f, 100f, "1.1."),
            (102f, 100f, "234"),
            (112f, 100f, "-"),
            (115f, 100f, "911"),
            (378f, 100.5f, "7"),
            (423f, 100f, "7"),
            (473f, 100f, "0"),
            (525f, 100f, "0"),
            (88f, 80f, "1.2."),
            (102f, 80f, "234"),
            (112f, 80f, "-"),
            (115f, 80f, "912"),
            (378f, 80f, "11"),
            (423f, 80f, "7"),
            (473f, 80f, "0"),
            (525f, 80f, "4")
        ]);

        Assert.Equal(
            [
                ("1.1", "234-911", (int?)7, 7, 0, 0),
                ("1.2", "234-912", (int?)11, 7, 0, 4)
            ],
            rows);

        var tables = new List<HistoricalReportAssessmentTableDto>
        {
            new()
            {
                TableNumber = 22,
                FacultyAbbreviation = "ПИШ",
                AssessmentType = "экзамен",
                Rows =
                [
                    new HistoricalReportAssessmentRowDto
                    {
                        Number = "1.1",
                        GroupName = "234-911",
                        FirstResult = "4,9",
                        SecondResult = "4,9"
                    }
                ]
            }
        };
        HistoricalReportAggregateParser.AddPositionExtractedAssessmentMetrics(tables, rows);

        var recovered = Assert.Single(tables[0].Rows);
        Assert.Equal(7, recovered.RosterCount);
        Assert.Equal(7, recovered.PassedCount);
        Assert.Equal(0, recovered.NotAdmittedCount);
        Assert.Equal(0, recovered.AbsentCount);
    }

    [Fact]
    public void AddPositionExtractedDisciplineNames_SkipsEmptyDuplicateCoordinateRows()
    {
        var tables = new List<HistoricalReportAssessmentTableDto>
        {
            new()
            {
                TableNumber = 8,
                FacultyAbbreviation = "ПИ",
                AssessmentType = "экзамен",
                Rows =
                [
                    new HistoricalReportAssessmentRowDto
                    {
                        Number = "4.1",
                        GroupName = "231-711"
                    }
                ]
            }
        };
        var positionRows = new[]
        {
            ("4.1", "231-711", ""),
            ("4.1", "231-711", "Введение в технологии материалов")
        };

        HistoricalReportAggregateParser.AddPositionExtractedDisciplineNames(tables, positionRows);

        Assert.Equal("Введение в технологии материалов", Assert.Single(tables[0].Rows).DisciplineName);
    }
}
