using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.Application.Services.UniversitySchedule;

public sealed class AdminUniversityScheduleOptions
{
    /// <summary>Admin API, через который проксируются запросы к API личного кабинета.</summary>
    public string BaseUrl { get; set; } = "https://admin.pd.dezzzmond.online";
    public string ProxyPath { get; set; } = "/api/proxy";
    /// <summary>API личного кабинета без query-параметров: токен ЛК подставляет Admin API.</summary>
    public string LkApiUrl { get; set; } = "https://old-e.mospolytech.ru/lk_api.php";
    public int TimeoutSeconds { get; set; } = 15;
    /// <summary>Сколько минут хранить полученное расписание: оно меняется редко, а запрос к ЛК небыстрый.</summary>
    public int CacheMinutes { get; set; } = 30;
}

/// <summary>
/// Расписание преподавателя через Admin API: POST {BaseUrl}{ProxyPath} с телом
/// { user_id, method: GET, url: lk_api.php, query: { getScheduleTeacher, fio } } от имени текущего
/// пользователя — его access_token и external_id берутся из кук, как у списка студентов.
/// </summary>
public sealed class AdminUniversityScheduleClient(
    HttpClient httpClient,
    IOptions<AdminUniversityScheduleOptions> options,
    IHttpContextAccessor httpContextAccessor,
    IMemoryCache cache) : IUniversityScheduleClient
{
    private const int MaxResponseBytes = 4 * 1024 * 1024;
    private readonly AdminUniversityScheduleOptions _options = options.Value;

    public async Task<IReadOnlyList<UniversityLesson>> GetTeacherLessonsAsync(
        string fullName,
        CancellationToken cancellationToken)
    {
        var fio = string.Join(' ', (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (fio.Length == 0)
            throw new UniversityScheduleException("У преподавателя не указано ФИО.");

        // Расписание одинаково для всех пользователей, поэтому кешируем по ФИО
        var cacheKey = $"lk-schedule-teacher:{fio.ToLowerInvariant()}";
        if (cache.TryGetValue(cacheKey, out IReadOnlyList<UniversityLesson>? cached) && cached is not null)
            return cached;

        var lessons = UniversityScheduleParser.Parse(await RequestAsync(fio, cancellationToken));
        cache.Set(cacheKey, lessons, TimeSpan.FromMinutes(Math.Clamp(_options.CacheMinutes, 1, 24 * 60)));
        return lessons;
    }

    private async Task<string> RequestAsync(string fio, CancellationToken cancellationToken)
    {
        var cookies = httpContextAccessor.HttpContext?.Request.Cookies;
        var token = cookies?[AdminStudentDirectoryOptions.AccessTokenCookie]?.Trim();
        var userId = AdminStudentDirectoryOptions.ReadExternalId(cookies?[AdminStudentDirectoryOptions.UserDataCookie]);
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(userId))
            throw new UniversityScheduleException("Нет данных авторизации в Admin API. Войдите в систему заново.");
        if (!Uri.TryCreate(_options.BaseUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme is not ("https" or "http") ||
            !_options.ProxyPath.StartsWith('/') || _options.ProxyPath.StartsWith("//", StringComparison.Ordinal) ||
            _options.TimeoutSeconds is < 1 or > 120)
            throw new UniversityScheduleException("Некорректно настроен доступ к расписанию через Admin API.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, _options.ProxyPath))
            {
                Content = JsonContent.Create(new
                {
                    user_id = userId,
                    method = "GET",
                    url = _options.LkApiUrl,
                    query = new Dictionary<string, string> { ["getScheduleTeacher"] = string.Empty, ["fio"] = fio },
                    headers = new Dictionary<string, string>(),
                    body = (object?)null
                })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await httpClient.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
                throw new UniversityScheduleException(
                    response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                        ? "Admin API отклонил авторизацию текущего пользователя. Войдите в систему заново."
                        : $"Admin API вернул HTTP {(int)response.StatusCode} при получении расписания.");
            if (response.Content.Headers.ContentLength > MaxResponseBytes)
                throw new UniversityScheduleException("Ответ с расписанием превышает допустимый размер.");

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > MaxResponseBytes)
                    throw new UniversityScheduleException("Ответ с расписанием превышает допустимый размер.");
                buffer.Write(chunk, 0, read);
            }
            return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UniversityScheduleException(
                $"Получение расписания превысило лимит времени ({_options.TimeoutSeconds} сек.).");
        }
        catch (HttpRequestException exception)
        {
            throw new UniversityScheduleException("Не удалось связаться с Admin API при получении расписания.", exception);
        }
    }
}

/// <summary>
/// Расписание для локальной разработки без Admin API: детерминированные занятия по ФИО,
/// в том числе модульная дисциплина, идущая только часть семестра.
/// </summary>
public sealed class DevelopmentUniversityScheduleClient : IUniversityScheduleClient
{
    public Task<IReadOnlyList<UniversityLesson>> GetTeacherLessonsAsync(string fullName, CancellationToken cancellationToken)
    {
        var seed = fullName.Aggregate(17, (hash, ch) => unchecked(hash * 31 + ch)) & int.MaxValue;
        var times = new (TimeOnly Start, TimeOnly End)[]
        {
            (new(9, 0), new(10, 30)), (new(10, 40), new(12, 10)), (new(12, 20), new(13, 50)),
            (new(14, 30), new(16, 0)), (new(16, 10), new(17, 40)), (new(17, 50), new(19, 20))
        };
        var lessons = new List<UniversityLesson>();
        for (var i = 0; i < 6; i++)
        {
            var day = (DayOfWeek)(1 + (seed / (i + 1) + i * 2) % 6);
            var time = times[(seed / (i + 3) + i) % times.Length];
            var modular = i == 5;
            lessons.Add(new UniversityLesson(
                day, time.Start, time.End,
                modular ? "Модульная дисциплина (Лекция)" : $"Дисциплина {i + 1} (Практика)",
                $"26{i}-36{i}", $"Пр {1400 + i}",
                modular ? "01 Дек - 20 Дек" : "01 Сен - 31 Янв"));
        }
        return Task.FromResult<IReadOnlyList<UniversityLesson>>(lessons);
    }
}
