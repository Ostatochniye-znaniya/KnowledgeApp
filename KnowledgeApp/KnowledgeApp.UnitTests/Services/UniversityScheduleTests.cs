using System.Net;
using System.Text;
using System.Text.Json;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using KnowledgeApp.Application.Services.UniversitySchedule;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.UnitTests.Services;

public class UniversityScheduleTests
{
    // Фрагмент реального ответа lk_api.php?getScheduleTeacher
    private const string ScheduleJson = """
        {
          "Monday": [
            {
              "name": "Основы программирования 2 п/г(Лаб. работа)",
              "timeInterval": "10:40 - 12:10",
              "place": "Прянишникова",
              "rooms": ["Пр ВЦ 4 (1420)"],
              "teachers": ["Харченко Елена Алексеевна"],
              "groups": "261-362",
              "dateInterval": "09 Ноя - 03 Янв",
              "link": null
            },
            {
              "name": "Основы программирования 1 п/г(Лаб. работа)",
              "timeInterval": "12:20 – 13:50",
              "place": "Прянишникова",
              "rooms": ["Пр ВЦ 4 (1420)"],
              "teachers": ["Харченко Елена Алексеевна"],
              "groups": "261-362",
              "dateInterval": "07 Сен - 02 Ноя",
              "link": null
            }
          ],
          "Tuesday": []
        }
        """;

    [Fact]
    public void Parse_ReadsLessonsOfEachDay()
    {
        var lessons = UniversityScheduleParser.Parse(ScheduleJson);

        Assert.Equal(2, lessons.Count);
        var first = lessons[0];
        Assert.Equal(DayOfWeek.Monday, first.Day);
        Assert.Equal(new TimeOnly(10, 40), first.Start);
        Assert.Equal(new TimeOnly(12, 10), first.End);
        Assert.Equal("261-362", first.Groups);
        Assert.Equal("Пр ВЦ 4 (1420)", first.Rooms);
        Assert.Equal(new TimeOnly(12, 20), lessons[1].Start);
    }

    [Theory]
    [InlineData("{\"status\":200,\"data\":%SCHEDULE%}")]
    [InlineData("{\"body\":%STRING%}")]
    public void Parse_UnwrapsAdminApiProxyResponse(string template)
    {
        var json = template
            .Replace("%SCHEDULE%", ScheduleJson)
            .Replace("%STRING%", JsonSerializer.Serialize(ScheduleJson));

        Assert.Equal(2, UniversityScheduleParser.Parse(json).Count);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Parse_EmptyResponse_IsEmptySchedule(string json) =>
        Assert.Empty(UniversityScheduleParser.Parse(json));

    [Fact]
    public void Parse_ErrorOrUnknownFormat_Throws()
    {
        var error = Assert.Throws<UniversityScheduleException>(() =>
            UniversityScheduleParser.Parse("{\"status\":\"error\",\"message\":\"Неверный токен\"}"));
        Assert.Contains("Неверный токен", error.Message);
        Assert.Throws<UniversityScheduleException>(() => UniversityScheduleParser.Parse("<html>"));
        Assert.Throws<UniversityScheduleException>(() => UniversityScheduleParser.Parse("{\"items\":[1,2]}"));
    }

    [Fact]
    public void ParseDateInterval_CrossesNewYear()
    {
        var range = UniversityScheduleParser.ParseDateInterval("09 Ноя - 03 Янв", new DateOnly(2026, 12, 2));

        Assert.Equal((new DateOnly(2026, 11, 9), new DateOnly(2027, 1, 3)), range);
    }

    [Fact]
    public void ParseDateInterval_PicksYearNearestToPeriod()
    {
        // Тестирование в январе: осенняя дисциплина «с сентября» — прошлого года
        Assert.Equal((new DateOnly(2026, 9, 7), new DateOnly(2027, 1, 20)),
            UniversityScheduleParser.ParseDateInterval("07 Сен - 20 Янв", new DateOnly(2027, 1, 15)));
        Assert.Equal((new DateOnly(2027, 5, 4), new DateOnly(2027, 5, 25)),
            UniversityScheduleParser.ParseDateInterval("04 Мая - 25 Май", new DateOnly(2027, 5, 10)));
        Assert.Null(UniversityScheduleParser.ParseDateInterval("весь семестр", new DateOnly(2027, 5, 10)));
    }

    [Fact]
    public void FromLessons_MapsByTimeOverlapAndDateInterval()
    {
        var lessons = UniversityScheduleParser.Parse(ScheduleJson);

        var busy = TeacherBusySlots.FromLessons(lessons, new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 15));

        var slots = busy.Select(b => (b.Date, b.PairNumber)).ToList();
        // 10:40–12:10 — 2-я пара по понедельникам с 09.11; 12:20–13:50 перекрывает 3-ю пару (12:40–14:10) до 02.11
        Assert.Equal(
            [
                (new DateOnly(2026, 10, 26), 3),
                (new DateOnly(2026, 11, 2), 3),
                (new DateOnly(2026, 11, 9), 2)
            ],
            slots);
        Assert.Contains("Основы программирования 2 п/г(Лаб. работа)", busy[2].Reasons.Single());
    }

    [Fact]
    public void FromLessons_UnknownDateInterval_BlocksWholePeriod()
    {
        var lesson = new UniversityLesson(DayOfWeek.Friday, new TimeOnly(9, 0), new TimeOnly(10, 30), "Лекция",
            null, null, null);

        var busy = TeacherBusySlots.FromLessons([lesson], new DateOnly(2026, 11, 23), new DateOnly(2026, 12, 12));

        Assert.Equal(3, busy.Count);
        Assert.All(busy, b => Assert.Equal(1, b.PairNumber));
    }

    [Fact]
    public async Task AdminClient_PostsProxyRequestFromCurrentUserAndCaches()
    {
        var handler = new RecordingHandler(ScheduleJson);
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie =
            "access_token=token-1; user_data=" + Uri.EscapeDataString("{\"external_id\":\"uuid-1\"}");
        var client = new AdminUniversityScheduleClient(
            new HttpClient(handler),
            Options.Create(new AdminUniversityScheduleOptions { BaseUrl = "https://admin.example" }),
            new HttpContextAccessor { HttpContext = context },
            new MemoryCache(new MemoryCacheOptions()));

        var lessons = await client.GetTeacherLessonsAsync("  Харченко  Елена Алексеевна ", CancellationToken.None);
        await client.GetTeacherLessonsAsync("Харченко Елена Алексеевна", CancellationToken.None);

        Assert.Equal(2, lessons.Count);
        Assert.Equal(1, handler.Calls);
        Assert.Equal("https://admin.example/api/proxy", handler.LastUri);
        Assert.Equal("Bearer token-1", handler.LastAuthorization);
        using var body = JsonDocument.Parse(handler.LastBody!);
        Assert.Equal("uuid-1", body.RootElement.GetProperty("user_id").GetString());
        Assert.Equal("GET", body.RootElement.GetProperty("method").GetString());
        Assert.Equal("https://old-e.mospolytech.ru/lk_api.php", body.RootElement.GetProperty("url").GetString());
        var query = body.RootElement.GetProperty("query");
        Assert.Equal("", query.GetProperty("getScheduleTeacher").GetString());
        Assert.Equal("Харченко Елена Алексеевна", query.GetProperty("fio").GetString());
    }

    [Fact]
    public async Task AdminClient_WithoutCookiesOrOnHttpError_Throws()
    {
        var anonymous = new AdminUniversityScheduleClient(
            new HttpClient(new RecordingHandler(ScheduleJson)),
            Options.Create(new AdminUniversityScheduleOptions()),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
            new MemoryCache(new MemoryCacheOptions()));
        await Assert.ThrowsAsync<UniversityScheduleException>(() =>
            anonymous.GetTeacherLessonsAsync("Иванов Иван", CancellationToken.None));

        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = "access_token=t; user_data=" + Uri.EscapeDataString("{\"external_id\":\"u\"}");
        var unauthorized = new AdminUniversityScheduleClient(
            new HttpClient(new RecordingHandler("{}", HttpStatusCode.Unauthorized)),
            Options.Create(new AdminUniversityScheduleOptions()),
            new HttpContextAccessor { HttpContext = context },
            new MemoryCache(new MemoryCacheOptions()));
        var error = await Assert.ThrowsAsync<UniversityScheduleException>(() =>
            unauthorized.GetTeacherLessonsAsync("Иванов Иван", CancellationToken.None));
        Assert.Contains("авторизац", error.Message);
    }

    private sealed class RecordingHandler(string response, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? LastUri { get; private set; }
        public string? LastAuthorization { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastUri = request.RequestUri?.ToString();
            LastAuthorization = request.Headers.Authorization?.ToString();
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }
}
