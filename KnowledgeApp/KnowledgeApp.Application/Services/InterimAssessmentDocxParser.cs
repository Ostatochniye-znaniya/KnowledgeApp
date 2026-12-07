using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Domain.Entities;

namespace KnowledgeApp.Application.Services;

public sealed record ParsedInterimAssessmentResults(
    IReadOnlyList<InterimAssessmentResultModel> Results,
    string? AssessmentType);

public static class InterimAssessmentDocxParser
{
    private const int HeaderRowIndex = 6;
    private const int FirstStudentRowIndex = HeaderRowIndex + 1;
    private const int SummaryRowCount = 4;

    public static ParsedInterimAssessmentResults Parse(Stream content)
    {
        try
        {
            using var document = WordprocessingDocument.Open(content, false);
            var table = document.MainDocumentPart?.Document.Body?.Elements<Table>().FirstOrDefault()
                ?? throw new DocumentValidationException("В DOCX отчёте отсутствует таблица результатов.");
            var rows = table.Elements<TableRow>().ToList();
            if (rows.Count < FirstStudentRowIndex + SummaryRowCount)
                throw new DocumentValidationException("Структура DOCX не соответствует шаблону отчёта.");

            var headerCells = rows[HeaderRowIndex].Elements<TableCell>().ToList();
            if (headerCells.Count != 4)
                throw new DocumentValidationException("В DOCX отчёте отсутствуют ожидаемые столбцы оценок.");
            var interimAssessmentHeader = NormalizeText(headerCells[2].InnerText)
                .ToLowerInvariant()
                .Replace('ё', 'е');
            if (!interimAssessmentHeader.Contains("промежуточной", StringComparison.Ordinal) ||
                !interimAssessmentHeader.Contains("аттестации", StringComparison.Ordinal))
            {
                throw new DocumentValidationException(
                    "В DOCX отчёте не найден столбец результатов промежуточной аттестации.");
            }

            var studentRows = new List<InterimAssessmentResultModel>();
            var studentNumbers = new HashSet<int>();
            var summaryStartIndex = rows.Count - SummaryRowCount;
            for (var index = FirstStudentRowIndex; index < summaryStartIndex; index++)
            {
                var cells = rows[index].Elements<TableCell>().ToList();
                if (cells.Count != 4)
                    throw new DocumentValidationException("Строка студента в DOCX отчёте должна содержать четыре столбца.");

                var numberText = cells[0].InnerText.Trim();
                var studentName = NormalizeText(cells[1].InnerText);
                var assessmentValue = NormalizeText(cells[2].InnerText);

                if (string.IsNullOrEmpty(numberText) && studentName.Length == 0)
                    continue;

                if (!int.TryParse(numberText, out var studentNumber) || studentNumber <= 0 ||
                    studentName.Length == 0)
                {
                    throw new DocumentValidationException(
                        "Не удалось определить номер или ФИО студента в DOCX отчёте.");
                }

                if (!studentNumbers.Add(studentNumber))
                    throw new DocumentValidationException("В DOCX отчёте повторяется номер студента.");

                if (assessmentValue.Length > 0)
                {
                    if (studentName.Length > 255 || assessmentValue.Length > 100)
                        throw new DocumentValidationException(
                            "ФИО или оценка в DOCX отчёте превышает допустимую длину.");
                    studentRows.Add(new InterimAssessmentResultModel(
                        studentNumber, studentName, assessmentValue));
                }
            }

            return new ParsedInterimAssessmentResults(
                studentRows,
                InterimAssessmentTypeClassifier.Classify(studentRows.Select(result => result.AssessmentValue)));
        }
        catch (DocumentValidationException)
        {
            throw;
        }
        catch (Exception exception) when (exception is InvalidDataException or OpenXmlPackageException)
        {
            throw new DocumentValidationException("Не удалось прочитать DOCX отчёт об остаточных знаниях.");
        }
    }

    private static string NormalizeText(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
