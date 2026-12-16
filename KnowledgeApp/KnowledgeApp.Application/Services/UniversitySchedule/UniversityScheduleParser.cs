using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;

namespace KnowledgeApp.Application.Services.UniversitySchedule;

/// <summary>
/// Разбор ответа lk_api.php?getScheduleTeacher: объект с днями недели («Monday»: [занятия]).
/// Admin API может вернуть его как есть или обёрнутым (data/body/result, в том числе строкой с JSON).
/// </summary>
public static partial class UniversityScheduleParser
{
    private const int MaxDepth = 4;

    private static readonly Dictionary<string, DayOfWeek> Days = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Monday"] = DayOfWeek.Monday, ["Tuesday"] = DayOfWeek.Tuesday, ["Wednesday"] = DayOfWeek.Wednesday,
        ["Thursday"] = DayOfWeek.Thursday, ["Friday"] = DayOfWeek.Friday, ["Saturday"] = DayOfWeek.Saturday,
        ["Sunday"] = DayOfWeek.Sunday,
        ["Понедельник"] = DayOfWeek.Monday, ["Вторник"] = DayOfWeek.Tuesday, ["Среда"] = DayOfWeek.Wednesday,
        ["Четверг"] = DayOfWeek.Thursday, ["Пятница"] = DayOfWeek.Friday, ["Суббота"] = DayOfWeek.Saturday,
        ["Воскресенье"] = DayOfWeek.Sunday
    };

    private static readonly string[] Months =
        ["янв", "фев", "мар", "апр", "ма", "июн", "июл", "авг", "сен", "окт", "ноя", "дек"];

    public static IReadOnlyList<UniversityLesson> Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var schedule = FindSchedule(document.RootElement, 0);
            if (schedule is not null)
                return ReadLessons(schedule.Value);
            if (IsEmpty(document.RootElement))
                return [];
            var error = FindError(document.RootElement);
            throw new UniversityScheduleException(error is null
                ? "Личный кабинет вернул расписание в неизвестном формате."
                : $"Личный кабинет не выдал расписание: {error}");
        }
        catch (JsonException exception)
        {
            throw new UniversityScheduleException("Личный кабинет вернул расписание не в формате JSON.", exception);
        }
    }

    /// <summary>
    /// Даты из «09 Ноя - 03 Янв» в годах, ближайших к опорной дате (середине периода тестирования):
    /// в ответе года нет, а семестр может переходить через Новый год. null — интервал не распознан.
    /// </summary>
    public static (DateOnly From, DateOnly To)? ParseDateInterval(string? interval, DateOnly reference)
    {
        if (string.IsNullOrWhiteSpace(interval))
            return null;
        var matches = DayMonthRegex().Matches(interval);
        if (matches.Count == 0)
            return null;

        var from = ResolveDate(matches[0], reference);
        var to = ResolveDate(matches[^1], reference);
        if (from is null || to is null)
            return null;
        if (to < from)
        {
            // «09 Ноя - 03 Янв»: конец в следующем году. Сдвигаем ту границу, что дальше от опорной даты.
            if (Math.Abs(to.Value.AddYears(1).DayNumber - reference.DayNumber) <=
                Math.Abs(from.Value.AddYears(-1).DayNumber - reference.DayNumber))
                to = to.Value.AddYears(1);
            else
                from = from.Value.AddYears(-1);
        }
        return (from.Value, to.Value);
    }

    /// <summary>Время «10:40 - 12:10» (дефис или тире). null — время не распознано.</summary>
    public static (TimeOnly Start, TimeOnly End)? ParseTimeInterval(string? interval)
    {
        if (string.IsNullOrWhiteSpace(interval))
            return null;
        var match = TimeRegex().Match(interval);
        if (!match.Success)
            return null;
        if (!TimeOnly.TryParseExact($"{int.Parse(match.Groups[1].Value):00}:{match.Groups[2].Value}", "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !TimeOnly.TryParseExact($"{int.Parse(match.Groups[3].Value):00}:{match.Groups[4].Value}", "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) ||
            end <= start)
            return null;
        return (start, end);
    }

    private static DateOnly? ResolveDate(Match match, DateOnly reference)
    {
        var day = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var monthText = match.Groups[2].Value.ToLowerInvariant();
        var month = Array.FindIndex(Months, prefix => monthText.StartsWith(prefix, StringComparison.Ordinal)) + 1;
        if (month == 0)
            return null;

        DateOnly? best = null;
        foreach (var year in new[] { reference.Year - 1, reference.Year, reference.Year + 1 })
        {
            if (day > DateTime.DaysInMonth(year, month))
                continue;
            var candidate = new DateOnly(year, month, day);
            if (best is null || Math.Abs(candidate.DayNumber - reference.DayNumber) <
                Math.Abs(best.Value.DayNumber - reference.DayNumber))
                best = candidate;
        }
        return best;
    }

    private static JsonElement? FindSchedule(JsonElement element, int depth)
    {
        if (depth > MaxDepth)
            return null;
        if (element.ValueKind == JsonValueKind.String)
        {
            var text = element.GetString()?.Trim();
            if (string.IsNullOrEmpty(text) || text[0] != '{')
                return null;
            try
            {
                // Клонируем, чтобы элемент пережил временный документ
                using var nested = JsonDocument.Parse(text);
                return FindSchedule(nested.RootElement.Clone(), depth + 1);
            }
            catch (JsonException)
            {
                return null;
            }
        }
        if (element.ValueKind != JsonValueKind.Object)
            return null;
        if (element.EnumerateObject().Any(p => Days.ContainsKey(p.Name) && p.Value.ValueKind == JsonValueKind.Array))
            return element;
        foreach (var property in element.EnumerateObject())
        {
            var found = FindSchedule(property.Value, depth + 1);
            if (found is not null)
                return found;
        }
        return null;
    }

    private static IReadOnlyList<UniversityLesson> ReadLessons(JsonElement schedule)
    {
        var lessons = new List<UniversityLesson>();
        foreach (var dayProperty in schedule.EnumerateObject())
        {
            if (!Days.TryGetValue(dayProperty.Name, out var day) || dayProperty.Value.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var item in dayProperty.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;
                var time = ParseTimeInterval(ReadText(item, "timeInterval"))
                           ?? throw new UniversityScheduleException(
                               $"В расписании не распознано время занятия «{ReadText(item, "timeInterval")}».");
                lessons.Add(new UniversityLesson(
                    day,
                    time.Start,
                    time.End,
                    ReadText(item, "name") ?? "Занятие",
                    ReadText(item, "groups"),
                    ReadText(item, "rooms"),
                    ReadText(item, "dateInterval")));
            }
        }
        return lessons;
    }

    /// <summary>Строка или массив строк (rooms, groups) — в одну строку через запятую.</summary>
    private static string? ReadText(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
            return null;
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Array => string.Join(", ", value.EnumerateArray()
                .Where(v => v.ValueKind == JsonValueKind.String)
                .Select(v => v.GetString()!.Trim())
                .Where(v => v.Length > 0)),
            _ => null
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static bool IsEmpty(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Array => element.GetArrayLength() == 0,
            JsonValueKind.Object => !element.EnumerateObject().Any(),
            _ => false
        };

    private static string? FindError(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var property in element.EnumerateObject())
        {
            if ((property.Name.Equals("error", StringComparison.OrdinalIgnoreCase) ||
                 property.Name.Equals("message", StringComparison.OrdinalIgnoreCase)) &&
                property.Value.ValueKind == JsonValueKind.String)
                return property.Value.GetString();
        }
        return null;
    }

    [GeneratedRegex(@"(\d{1,2})\s*([А-Яа-яЁё]{3,})")]
    private static partial Regex DayMonthRegex();

    [GeneratedRegex(@"(\d{1,2}):(\d{2})\s*[-–—]\s*(\d{1,2}):(\d{2})")]
    private static partial Regex TimeRegex();
}
