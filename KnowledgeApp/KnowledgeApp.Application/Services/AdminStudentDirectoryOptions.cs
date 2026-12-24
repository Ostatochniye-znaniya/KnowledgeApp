using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace KnowledgeApp.Application.Services;

public sealed class AdminStudentDirectoryOptions
{
    public const string UserDataCookie = "user_data";
    public const string AccessTokenCookie = "access_token";

    public string BaseUrl { get; set; } = "https://dev.admin.pd.dezzzmond.online";
    /// <summary>Маршрут Admin API со студентами группы: GET {StudentsPath}?group=...</summary>
    public string StudentsPath { get; set; } = "/api/v1/mplk/students";

    /// <summary>
    /// UUID пользователя Admin API: берётся из external_id в куки user_data.
    /// /mplk/students определяет пользователя по токену, поэтому в запрос не передаётся.
    /// </summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>Access-токен Admin API: берётся из куки access_token.</summary>
    public string AdminToken { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// Копия настроек, в которой UserId и AdminToken прочитаны из кук запроса.
    /// Копия, а не изменение текущего экземпляра: настройки общие для всех запросов,
    /// и токен одного пользователя не должен достаться другому.
    /// </summary>
    public AdminStudentDirectoryOptions WithCookies(IRequestCookieCollection? cookies) => new()
    {
        BaseUrl = BaseUrl,
        StudentsPath = StudentsPath,
        UserId = ReadExternalId(cookies?[UserDataCookie]) ?? string.Empty,
        AdminToken = cookies?[AccessTokenCookie]?.Trim() ?? string.Empty,
        TimeoutSeconds = TimeoutSeconds
    };

    /// <summary>
    /// user_data — JSON, закодированный для куки: фронт кодирует его один раз,
    /// мок-авторизация бэка — дважды. Раскодируем, пока не получится JSON.
    /// </summary>
    internal static string? ReadExternalId(string? cookieValue)
    {
        var json = cookieValue?.Trim();
        for (var attempt = 0; attempt < 3 && !string.IsNullOrEmpty(json); attempt++)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                return root.ValueKind == JsonValueKind.Object
                       && root.TryGetProperty("external_id", out var externalId)
                       && externalId.ValueKind == JsonValueKind.String
                    ? externalId.GetString()?.Trim()
                    : null;
            }
            catch (JsonException)
            {
                var decoded = Uri.UnescapeDataString(json);
                if (decoded == json)
                    return null;
                json = decoded;
            }
        }

        return null;
    }
}
