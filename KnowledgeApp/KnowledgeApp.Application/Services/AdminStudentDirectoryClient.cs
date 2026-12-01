using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.Application.Services;

public sealed class AdminStudentDirectoryClient(
    HttpClient httpClient,
    IOptions<AdminStudentDirectoryOptions> options) : IStudentDirectoryClient
{
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly AdminStudentDirectoryOptions _options = options.Value;

    public async Task<IReadOnlyList<string>> GetStudentNamesAsync(
        string groupName,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(groupName))
            throw new ArgumentException("Укажите название учебной группы.", nameof(groupName));

        var (proxyUri, targetUrl) = ValidateOptions();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        var names = new List<string>();

        try
        {
            for (var page = 1; page <= _options.MaxPages; page++)
            {
                var response = await GetPageAsync(
                    proxyUri, targetUrl, groupName.Trim(), page, timeout.Token);
                names.AddRange(response);

                if (response.Count < _options.PageSize)
                    return names;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new StudentDirectoryException(
                $"Получение списка студентов превысило лимит времени ({_options.TimeoutSeconds} сек.).");
        }
        catch (HttpRequestException exception)
        {
            throw new StudentDirectoryException(
                "Не удалось связаться с Admin API при получении списка студентов.", exception);
        }
        catch (JsonException exception)
        {
            throw new StudentDirectoryException(
                "Admin API вернул ответ со списком студентов в неизвестном формате.", exception);
        }

        throw new StudentDirectoryException(
            $"Список студентов превышает настроенный предел ({_options.MaxPages * _options.PageSize} записей).");
    }

    private async Task<IReadOnlyList<string>> GetPageAsync(
        Uri proxyUri,
        string targetUrl,
        string groupName,
        int page,
        CancellationToken cancellationToken)
    {
        var query = new Dictionary<string, string>
        {
            ["getStudents"] = string.Empty,
            ["search"] = string.Empty,
            ["group"] = groupName,
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
            ["perpage"] = _options.PageSize.ToString(CultureInfo.InvariantCulture)
        };
        var payload = new AdminProxyRequest(
            _options.UserId.Trim(),
            "GET",
            targetUrl,
            query,
            new Dictionary<string, string>(),
            null);

        using var request = new HttpRequestMessage(HttpMethod.Post, proxyUri)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(payload, JsonOptions),
                Encoding.UTF8,
                "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AdminToken.Trim());

        using var response = await httpClient.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var message = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? "Admin API отклонил авторизацию. Проверьте ADMIN_STUDENT_DIRECTORY_ADMIN_TOKEN и ADMIN_STUDENT_DIRECTORY_USER_ID."
                : $"Admin API вернул HTTP {(int)response.StatusCode} при получении списка студентов.";
            throw new StudentDirectoryException(message);
        }

        var json = await ReadLimitedResponseAsync(response.Content, cancellationToken);
        using var document = JsonDocument.Parse(json);
        return ParseStudentNames(document.RootElement);
    }

    private (Uri ProxyUri, string TargetUrl) ValidateOptions()
    {
        if (!Guid.TryParse(_options.UserId, out _))
            throw new StudentDirectoryException(
                "Не настроен ADMIN_STUDENT_DIRECTORY_USER_ID: требуется UUID пользователя Admin API.");
        if (string.IsNullOrWhiteSpace(_options.AdminToken))
            throw new StudentDirectoryException(
                "Не настроен ADMIN_STUDENT_DIRECTORY_ADMIN_TOKEN для доступа к Admin API.");
        if (_options.PageSize is < 1 or > 500 || _options.MaxPages is < 1 or > 200
            || _options.TimeoutSeconds is < 1 or > 120)
        {
            throw new StudentDirectoryException("Некорректно настроены параметры AdminStudentDirectory.");
        }
        if (!Uri.TryCreate(_options.BaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp)
            || string.IsNullOrWhiteSpace(_options.ProxyPath)
            || !_options.ProxyPath.StartsWith("/", StringComparison.Ordinal)
            || _options.ProxyPath.StartsWith("//", StringComparison.Ordinal))
        {
            throw new StudentDirectoryException("Некорректно настроен адрес proxy Admin API.");
        }
        if (!Uri.TryCreate(_options.TargetUrl, UriKind.Absolute, out var targetUri)
            || targetUri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(targetUri.Query))
        {
            throw new StudentDirectoryException("Некорректно настроен HTTPS-адрес API личного кабинета.");
        }

        return (new Uri(baseUri, _options.ProxyPath), targetUri.AbsoluteUri);
    }

    private static async Task<byte[]> ReadLimitedResponseAsync(
        HttpContent content,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > MaxResponseBytes)
            throw new StudentDirectoryException("Ответ со списком студентов превышает допустимый размер.");

        await using var source = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await source.ReadAsync(chunk.AsMemory(), cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
                throw new StudentDirectoryException("Ответ со списком студентов превышает допустимый размер.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return buffer.ToArray();
    }

    private static IReadOnlyList<string> ParseStudentNames(JsonElement root)
    {
        var students = FindStudentArray(root);
        var names = new List<string>(students.GetArrayLength());
        foreach (var student in students.EnumerateArray())
        {
            var name = ReadStudentName(student);
            if (string.IsNullOrWhiteSpace(name))
                throw new StudentDirectoryException(
                    "В ответе Admin API есть запись студента без ФИО.");
            names.Add(name.Trim());
        }

        return names;
    }

    private static JsonElement FindStudentArray(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
            return element;

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name.Equals("students", StringComparison.OrdinalIgnoreCase)
                    || property.Name.Equals("data", StringComparison.OrdinalIgnoreCase)
                    || property.Name.Equals("result", StringComparison.OrdinalIgnoreCase)
                    || property.Name.Equals("items", StringComparison.OrdinalIgnoreCase))
                {
                    if (property.Value.ValueKind == JsonValueKind.Array)
                        return property.Value;
                    if (property.Value.ValueKind == JsonValueKind.Object)
                        return FindStudentArray(property.Value);
                }
            }
        }

        throw new StudentDirectoryException(
            "Admin API вернул ответ без ожидаемого массива студентов.");
    }

    private static string? ReadStudentName(JsonElement student)
    {
        if (student.ValueKind == JsonValueKind.String)
            return student.GetString();
        if (student.ValueKind != JsonValueKind.Object)
            return null;

        var name = ReadString(student, "name", "fio", "fullName", "full_name",
            "studentName", "student_name", "ФИО");
        if (!string.IsNullOrWhiteSpace(name))
            return name;

        var surname = ReadString(student, "surname", "lastName", "last_name");
        var firstName = ReadString(student, "firstName", "first_name");
        var patronymic = ReadString(student, "patronymic", "middleName", "middle_name");
        return string.Join(" ", new[] { surname, firstName, patronymic }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    private static string? ReadString(JsonElement element, params string[] names)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (names.Contains(property.Name, StringComparer.OrdinalIgnoreCase)
                && property.Value.ValueKind == JsonValueKind.String)
            {
                return property.Value.GetString();
            }
        }

        return null;
    }

    private sealed record AdminProxyRequest(
        [property: JsonPropertyName("user_id")] string UserId,
        [property: JsonPropertyName("method")] string Method,
        [property: JsonPropertyName("url")] string Url,
        [property: JsonPropertyName("query")] IReadOnlyDictionary<string, string> Query,
        [property: JsonPropertyName("headers")] IReadOnlyDictionary<string, string> Headers,
        [property: JsonPropertyName("body")] object? Body);
}
