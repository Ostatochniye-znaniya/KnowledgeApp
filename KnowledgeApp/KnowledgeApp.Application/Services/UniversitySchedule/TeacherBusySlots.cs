using KnowledgeApp.Application.DTOs;
using KnowledgeApp.Application.Interfaces;

namespace KnowledgeApp.Application.Services.UniversitySchedule;

/// <summary>
/// Переводит недельное расписание в занятые пары сетки тестирований по датам периода.
/// Сетка пар в университете и у тестирований различается (12:20 и 12:40 у 3-й пары), поэтому пара
/// считается занятой, если пересекается по времени с занятием, а не по номеру.
/// </summary>
public static class TeacherBusySlots
{
    public static IReadOnlyList<BusySlotDto> FromLessons(
        IEnumerable<UniversityLesson> lessons,
        DateOnly periodStart,
        DateOnly periodEnd)
    {
        var reference = periodStart.AddDays((periodEnd.DayNumber - periodStart.DayNumber) / 2);
        var busy = new SortedDictionary<(DateOnly, int), List<string>>();
        foreach (var lesson in lessons)
        {
            // Нераспознанный интервал дат — считаем, что дисциплина идёт весь период: лучше лишний раз
            // закрыть пару, чем предложить время, когда преподаватель на занятии
            var (from, to) = UniversityScheduleParser.ParseDateInterval(lesson.DateInterval, reference)
                             ?? (periodStart, periodEnd);
            if (from < periodStart) from = periodStart;
            if (to > periodEnd) to = periodEnd;
            var pairs = TestingPairSchedule.All
                .Where(slot => lesson.Start < slot.EndsAt && slot.StartsAt < lesson.End)
                .Select(slot => slot.PairNumber)
                .ToList();
            if (pairs.Count == 0)
                continue;

            for (var date = FirstOnOrAfter(from, lesson.Day); date <= to; date = date.AddDays(7))
            {
                foreach (var pair in pairs)
                {
                    if (!busy.TryGetValue((date, pair), out var titles))
                        busy[(date, pair)] = titles = [];
                    titles.Add(Describe(lesson));
                }
            }
        }

        return busy.Select(entry => new BusySlotDto(entry.Key.Item1, entry.Key.Item2, entry.Value.Distinct().ToList()))
            .ToList();
    }

    public static string Describe(UniversityLesson lesson)
    {
        var details = new[] { lesson.Groups, lesson.Rooms }.Where(part => !string.IsNullOrWhiteSpace(part));
        var suffix = string.Join(", ", details);
        return $"{lesson.Start:HH:mm}–{lesson.End:HH:mm} {lesson.Name}{(suffix.Length > 0 ? $" ({suffix})" : string.Empty)}";
    }

    private static DateOnly FirstOnOrAfter(DateOnly date, DayOfWeek day) =>
        date.AddDays(((int)day - (int)date.DayOfWeek + 7) % 7);
}
