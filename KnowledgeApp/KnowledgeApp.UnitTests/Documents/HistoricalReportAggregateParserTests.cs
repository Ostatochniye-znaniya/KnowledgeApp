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
            (82f, 150f, "221-721"),
            (139f, 150f, "15.03.02 Технологические машины")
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
                DiscussionParagraphs = ["Пояснение сохраняется при объединении строк."],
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
        Assert.Equal("Пояснение сохраняется при объединении строк.", Assert.Single(tables[0].DiscussionParagraphs));
    }
}
