using System.Globalization;

namespace KnowledgeApp.Application.Services;

public static class InterimAssessmentTypeClassifier
{
    public const string Credit = "credit";
    public const string Exam = "exam";
    public const string Mixed = "mixed";
    public const string Unknown = "unknown";

    public static string? Classify(IEnumerable<string> assessmentValues)
    {
        var values = assessmentValues
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(ClassifyValue)
            .ToList();

        if (values.Count == 0)
            return null;
        if (values.Any(value => value is null))
            return Unknown;

        var types = values.Distinct(StringComparer.Ordinal).ToList();
        return types.Count == 1 ? types[0] : Mixed;
    }

    private static string? ClassifyValue(string value)
    {
        var normalized = string.Join(' ', value
            .Trim()
            .ToLowerInvariant()
            .Replace('ё', 'е')
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (normalized is "зачет" or "зачтено" or "незачет" or "незачтено" or "не зачет" or "не зачтено")
            return Credit;

        if ((decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint,
                 CultureInfo.GetCultureInfo("ru-RU"), out var grade)
             || decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint,
                 CultureInfo.InvariantCulture, out grade))
            && grade is >= 2 and <= 5
            && decimal.Truncate(grade) == grade)
        {
            return Exam;
        }

        return null;
    }
}
