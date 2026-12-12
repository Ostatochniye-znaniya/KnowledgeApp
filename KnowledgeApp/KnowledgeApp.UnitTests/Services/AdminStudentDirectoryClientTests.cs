using System.Net;
using System.Text;
using KnowledgeApp.Application.Exceptions;
using KnowledgeApp.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.UnitTests.Services;

public class AdminStudentDirectoryClientTests
{
    private const string UserId = "ca7c5e1a-9301-4f71-906b-31574b42817b";

    // user_data так, как её пишет фронт: encodeURIComponent(JSON.stringify(...)).
    private const string DefaultCookies =
        $"user_data=%7B%22external_id%22%3A%22{UserId}%22%7D; access_token=test-admin-token";

    [Fact]
    public async Task GetStudentNamesAsync_SendsGetToMplkStudentsWithAccessToken()
    {
        HttpRequestMessage? sent = null;
        var client = CreateClient((request, _) =>
        {
            sent = request;
            return Task.FromResult(JsonResponse("""{"students":[]}"""));
        });

        var names = await client.GetStudentNamesAsync(" 251-361 ", default);

        Assert.Empty(names);
        Assert.Equal(HttpMethod.Get, sent!.Method);
        Assert.Equal("https://admin.example.test/api/v1/mplk/students?group=251-361",
            sent.RequestUri!.AbsoluteUri);
        Assert.Equal("Bearer", sent.Headers.Authorization?.Scheme);
        Assert.Equal("test-admin-token", sent.Headers.Authorization?.Parameter);
        Assert.Null(sent.Content);
    }

    [Fact]
    public async Task GetStudentNamesAsync_EscapesGroupName()
    {
        Uri? uri = null;
        var client = CreateClient((request, _) =>
        {
            uri = request.RequestUri;
            return Task.FromResult(JsonResponse("""{"students":[]}"""));
        });

        await client.GetStudentNamesAsync("ИВТ 1&2", default);

        Assert.Equal("?group=%D0%98%D0%92%D0%A2%201%262", uri!.Query);
    }

    [Fact]
    public async Task GetStudentNamesAsync_MapsNamesFromNestedLkResponse()
    {
        // Admin API заворачивает ответ личного кабинета в {"students": ...}.
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse(
            """{"students":{"token":"t","students":[{"fio":"Иванов Иван Иванович"},{"surname":"Петров","first_name":"Пётр"}]}}""")));

        var names = await client.GetStudentNamesAsync("251-361", default);

        Assert.Equal(["Иванов Иван Иванович", "Петров Пётр"], names);
    }

    [Fact]
    public async Task GetStudentNamesAsync_RejectsUnauthorizedResponse()
    {
        var client = CreateClient((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));

        var error = await Assert.ThrowsAsync<StudentDirectoryException>(
            () => client.GetStudentNamesAsync("251-361", default));

        Assert.Contains("Войдите в систему заново", error.Message);
    }

    [Fact]
    public async Task GetStudentNamesAsync_ReportsNotFoundStatus()
    {
        var client = CreateClient((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));

        var error = await Assert.ThrowsAsync<StudentDirectoryException>(
            () => client.GetStudentNamesAsync("251-361", default));

        Assert.Contains("HTTP 404", error.Message);
    }

    [Fact]
    public async Task GetStudentNamesAsync_RequiresAccessTokenCookie()
    {
        var called = false;
        var client = CreateClient((_, _) =>
        {
            called = true;
            return Task.FromResult(JsonResponse("""{"students":[]}"""));
        }, cookieHeader: null);

        var error = await Assert.ThrowsAsync<StudentDirectoryException>(
            () => client.GetStudentNamesAsync("251-361", default));

        Assert.Contains("access_token", error.Message);
        Assert.False(called);
    }

    [Fact]
    public async Task GetStudentNamesAsync_IgnoresConfiguredCredentials()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse("""{"students":[]}""")),
            cookieHeader: null,
            configure: options =>
            {
                options.UserId = UserId;
                options.AdminToken = "token-from-config";
            });

        await Assert.ThrowsAsync<StudentDirectoryException>(
            () => client.GetStudentNamesAsync("251-361", default));
    }

    [Fact]
    public async Task GetStudentNamesAsync_DoesNotNeedUserDataCookie()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse("""{"students":[]}""")),
            cookieHeader: "access_token=test-admin-token");

        Assert.Empty(await client.GetStudentNamesAsync("251-361", default));
    }

    [Fact]
    public async Task GetStudentNamesAsync_RejectsResponseWithoutStudentArray()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse("""{"error":"unavailable"}""")));

        await Assert.ThrowsAsync<StudentDirectoryException>(
            () => client.GetStudentNamesAsync("251-361", default));
    }

    [Fact]
    public void WithCookies_ReadsUserIdAndAccessToken()
    {
        var options = new AdminStudentDirectoryOptions().WithCookies(Cookies(DefaultCookies));

        Assert.Equal(UserId, options.UserId);
        Assert.Equal("test-admin-token", options.AdminToken);
    }

    [Fact]
    public void WithCookies_ReadsDoubleEncodedUserData()
    {
        // Так куку user_data пишет мок-авторизация бэка: EscapeDataString + экранирование в Append.
        var userData = Uri.EscapeDataString(Uri.EscapeDataString(
            $$"""{"id":"5","external_id":"{{UserId}}","full_name":"Иванов Иван"}"""));

        var options = new AdminStudentDirectoryOptions()
            .WithCookies(Cookies($"user_data={userData}; access_token=test-admin-token"));

        Assert.Equal(UserId, options.UserId);
    }

    private static IRequestCookieCollection Cookies(string cookieHeader)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = cookieHeader;
        return context.Request.Cookies;
    }

    private static AdminStudentDirectoryClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send,
        string? cookieHeader = DefaultCookies,
        Action<AdminStudentDirectoryOptions>? configure = null)
    {
        var settings = new AdminStudentDirectoryOptions
        {
            BaseUrl = "https://admin.example.test",
            StudentsPath = "/api/v1/mplk/students",
            TimeoutSeconds = 15
        };
        configure?.Invoke(settings);

        var context = new DefaultHttpContext();
        if (cookieHeader != null)
            context.Request.Headers.Cookie = cookieHeader;

        return new AdminStudentDirectoryClient(
            new HttpClient(new StubHandler(send)),
            Options.Create(settings),
            new HttpContextAccessor { HttpContext = context });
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
