using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Services;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.UnitTests.Services;

public class AdminStudentDirectoryClientTests
{
    private const string UserId = "ca7c5e1a-9301-4f71-906b-31574b42817b";

    [Fact]
    public async Task GetStudentNamesAsync_SendsExpectedProxyRequest()
    {
        string? requestBody = null;
        AuthenticationHeaderValue? authorization = null;
        var client = CreateClient((request, _) =>
        {
            requestBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            authorization = request.Headers.Authorization;
            return Task.FromResult(JsonResponse("""{"data":[]}"""));
        });

        var names = await client.GetStudentNamesAsync("251-361", default);

        Assert.Empty(names);
        Assert.Equal("Bearer", authorization?.Scheme);
        Assert.Equal("test-admin-token", authorization?.Parameter);
        using var payload = JsonDocument.Parse(requestBody!);
        var root = payload.RootElement;
        Assert.Equal(UserId, root.GetProperty("user_id").GetString());
        Assert.Equal("GET", root.GetProperty("method").GetString());
        Assert.Equal("https://old-e.mospolytech.ru/lk_api.php", root.GetProperty("url").GetString());
        var query = root.GetProperty("query");
        Assert.Equal("", query.GetProperty("getStudents").GetString());
        Assert.Equal("", query.GetProperty("search").GetString());
        Assert.Equal("251-361", query.GetProperty("group").GetString());
        Assert.Equal("1", query.GetProperty("page").GetString());
        Assert.Equal("50", query.GetProperty("perpage").GetString());
        Assert.Equal(JsonValueKind.Object, root.GetProperty("headers").ValueKind);
        Assert.Empty(root.GetProperty("headers").EnumerateObject());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("body").ValueKind);
    }

    [Fact]
    public async Task GetStudentNamesAsync_LoadsAllPagesAndMapsNames()
    {
        var requests = new List<string>();
        var client = CreateClient((request, _) =>
        {
            var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            using var payload = JsonDocument.Parse(body);
            requests.Add(payload.RootElement.GetProperty("query").GetProperty("page").GetString()!);
            var response = requests.Count == 1
                ? """{"data":[{"fio":"Иванов Иван Иванович"},{"surname":"Петров","first_name":"Пётр"}]}"""
                : """{"result":[{"name":"Сидорова Анна"}]}""";
            return Task.FromResult(JsonResponse(response));
        }, pageSize: 2);

        var names = await client.GetStudentNamesAsync("251-361", default);

        Assert.Equal(["Иванов Иван Иванович", "Петров Пётр", "Сидорова Анна"], names);
        Assert.Equal(["1", "2"], requests);
    }

    [Fact]
    public async Task GetStudentNamesAsync_RejectsUnauthorizedProxyResponse()
    {
        var client = CreateClient((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));

        var error = await Assert.ThrowsAsync<StudentDirectoryException>(
            () => client.GetStudentNamesAsync("251-361", default));

        Assert.Contains("ADMIN_STUDENT_DIRECTORY_ADMIN_TOKEN", error.Message);
    }

    [Fact]
    public async Task GetStudentNamesAsync_RejectsResponseWithoutStudentArray()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse("""{"error":"unavailable"}""")));

        await Assert.ThrowsAsync<StudentDirectoryException>(
            () => client.GetStudentNamesAsync("251-361", default));
    }

    private static AdminStudentDirectoryClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send,
        int pageSize = 50)
    {
        var options = Options.Create(new AdminStudentDirectoryOptions
        {
            BaseUrl = "https://admin.example.test",
            ProxyPath = "/api/proxy",
            TargetUrl = "https://old-e.mospolytech.ru/lk_api.php",
            UserId = UserId,
            AdminToken = "test-admin-token",
            PageSize = pageSize,
            MaxPages = 3,
            TimeoutSeconds = 15
        });
        return new AdminStudentDirectoryClient(new HttpClient(new StubHandler(send)), options);
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
