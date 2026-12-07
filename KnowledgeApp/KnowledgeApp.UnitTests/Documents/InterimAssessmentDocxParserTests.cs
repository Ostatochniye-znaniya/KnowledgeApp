using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using KnowledgeApp.Application.Services;

namespace KnowledgeApp.UnitTests.Documents;

public sealed class InterimAssessmentDocxParserTests
{
    [Fact]
    public void Parse_ExtractsEnteredInterimAssessmentGrades()
    {
        var report = DocxGeneratorServiceTests.Report(3);
        var content = new DocxGeneratorService().GenerateGroupReportDocx(report);
        using var documentStream = CreateEditableStream(content);
        using (var document = WordprocessingDocument.Open(documentStream, true))
        {
            var studentRows = document.MainDocumentPart!.Document.Body!.Elements<Table>().First()
                .Elements<TableRow>()
                .Where(row => report.StudentNames.Contains(
                    row.Elements<TableCell>().ElementAtOrDefault(1)?.InnerText))
                .ToList();
            SetCellText(studentRows[0].Elements<TableCell>().ElementAt(2), "Зачёт");
            SetCellText(studentRows[1].Elements<TableCell>().ElementAt(2), "незачёт");
            document.MainDocumentPart.Document.Save();
        }

        documentStream.Position = 0;
        var parsed = InterimAssessmentDocxParser.Parse(documentStream);

        Assert.Equal(2, parsed.Results.Count);
        Assert.Equal((1, report.StudentNames[0], "Зачёт"),
            (parsed.Results[0].StudentNumber, parsed.Results[0].StudentName, parsed.Results[0].AssessmentValue));
        Assert.Equal((2, report.StudentNames[1], "незачёт"),
            (parsed.Results[1].StudentNumber, parsed.Results[1].StudentName, parsed.Results[1].AssessmentValue));
        Assert.Equal(InterimAssessmentTypeClassifier.Credit, parsed.AssessmentType);
    }

    [Fact]
    public void Parse_ClassifiesNumericInterimGradesAsExam()
    {
        var report = DocxGeneratorServiceTests.Report(2);
        var content = new DocxGeneratorService().GenerateGroupReportDocx(report);
        using var documentStream = CreateEditableStream(content);
        using (var document = WordprocessingDocument.Open(documentStream, true))
        {
            var studentRows = document.MainDocumentPart!.Document.Body!.Elements<Table>().First()
                .Elements<TableRow>()
                .Where(row => report.StudentNames.Contains(
                    row.Elements<TableCell>().ElementAtOrDefault(1)?.InnerText))
                .ToList();
            SetCellText(studentRows[0].Elements<TableCell>().ElementAt(2), "3");
            SetCellText(studentRows[1].Elements<TableCell>().ElementAt(2), "5");
            document.MainDocumentPart.Document.Save();
        }

        documentStream.Position = 0;
        var parsed = InterimAssessmentDocxParser.Parse(documentStream);

        Assert.Equal(InterimAssessmentTypeClassifier.Exam, parsed.AssessmentType);
    }

    private static void SetCellText(TableCell cell, string value)
    {
        cell.RemoveAllChildren<Paragraph>();
        cell.AppendChild(new Paragraph(new Run(new Text(value))));
    }

    private static MemoryStream CreateEditableStream(byte[] content)
    {
        var stream = new MemoryStream();
        stream.Write(content);
        stream.Position = 0;
        return stream;
    }
}
