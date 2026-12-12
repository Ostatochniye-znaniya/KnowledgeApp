using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.Application.Services;

public sealed class AdminStudentDirectoryClient(
    HttpClient httpClient,
    IOptions<AdminStudentDirectoryOptions> options,
    IHttpContextAccessor httpContextAccessor) : IStudentDirectoryClient
{
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly AdminStudentDirectoryOptions _options =
        options.Value.WithCookies(httpContextAccessor.HttpContext?.Request.Cookies);

    public async Task<IReadOnlyList<string>> GetStudentNamesAsync(
        string groupName,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(groupName))
            throw new ArgumentException("Укажите название учебной группы.", nameof(groupName));

        var studentsUri = BuildStudentsUri(groupName.Trim());
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, studentsUri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AdminToken);

            using var response = await httpClient.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var message = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? "Admin API отклонил авторизацию текущего пользователя. Войдите в систему заново."
                    : $"Admin API вернул HTTP {(int)response.StatusCode} при получении списка студентов.";
                throw new StudentDirectoryException(message);
            }

            var json = await ReadLimitedResponseAsync(response.Content, timeout.Token);
            using var document = JsonDocument.Parse(json);
            return ParseStudentNames(document.RootElement);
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
    }

    /// <summary>
    /// GET {BaseUrl}{StudentsPath}?group=... — Admin API сам определяет пользователя по access-токену
    /// и подставляет его токен личного кабинета.
    /// </summary>
    private Uri BuildStudentsUri(string groupName)
    {
        if (string.IsNullOrWhiteSpace(_options.AdminToken))
            throw new StudentDirectoryException(
                "В куки нет access_token для доступа к Admin API. Войдите в систему заново.");
        if (_options.TimeoutSeconds is < 1 or > 120)
            throw new StudentDirectoryException("Некорректно настроены параметры AdminStudentDirectory.");
        if (!Uri.TryCreate(_options.BaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp)
            || string.IsNullOrWhiteSpace(_options.StudentsPath)
            || !_options.StudentsPath.StartsWith("/", StringComparison.Ordinal)
            || _options.StudentsPath.StartsWith("//", StringComparison.Ordinal)
            || _options.StudentsPath.Contains('?'))
        {
            throw new StudentDirectoryException("Некорректно настроен адрес списка студентов в Admin API.");
        }

        return new UriBuilder(new Uri(baseUri, _options.StudentsPath))
        {
            Query = "group=" + Uri.EscapeDataString(groupName)
        }.Uri;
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
}
