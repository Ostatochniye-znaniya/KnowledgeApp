using System.Text.Json;
using KnowledgeApp.API.Auth;
using KnowledgeApp.API.Controllers;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace KnowledgeApp.UnitTests.Auth;

public class AdminApiAuthTests
{
    [Fact]
    public void ParseTokenResponse_ReadsExchangedTokens()
    {
        var tokens = AuthController.ParseTokenResponse(
            """{"user_id":"11111111-1111-1111-1111-111111111111","access_token":"jwt-token","refresh_token":"22222222-2222-2222-2222-222222222222"}""");

        Assert.NotNull(tokens);
        Assert.Equal("11111111-1111-1111-1111-111111111111", tokens!.UserId);
        Assert.Equal("jwt-token", tokens.AccessToken);
        Assert.Equal("22222222-2222-2222-2222-222222222222", tokens.RefreshToken);
    }

    [Theory]
    [InlineData("""{"user_id":"u","access_token":"a"}""")]
    [InlineData("""{"user_id":"u","access_token":"","refresh_token":"r"}""")]
    [InlineData("""{"detail":"Auth session not found"}""")]
    [InlineData("""[]""")]
    public void ParseTokenResponse_ReturnsNullWithoutTokens(string json)
    {
        Assert.Null(AuthController.ParseTokenResponse(json));
    }

    [Fact]
    public void UserProfile_UsesPrimaryEmailFromNewAdminApi()
    {
        var profile = JsonSerializer.Deserialize<UserProfileDto>(
            """
            {"id":"u1","kind":"natural","name":"Иван","surname":"Иванов","emails":[
              {"id":"e1","email":"second@example.com","is_primary":false},
              {"id":"e2","email":" main@example.com ","is_primary":true}]}
            """);

        Assert.Equal("main@example.com", profile!.Email);
    }

    [Fact]
    public void UserProfile_PrefersPlainEmailField()
    {
        var profile = JsonSerializer.Deserialize<UserProfileDto>(
            """{"id":"u1","email":"old@example.com","emails":[{"email":"new@example.com","is_primary":true}]}""");

        Assert.Equal("old@example.com", profile!.Email);
    }

    [Fact]
    public void UserProfile_WithoutEmailsHasNoEmail()
    {
        var profile = JsonSerializer.Deserialize<UserProfileDto>("""{"id":"u1","emails":[]}""");

        Assert.Null(profile!.Email);
    }

    [Fact]
    public void AuthCallbackRequest_ReadsAuthSessionId()
    {
        var request = JsonSerializer.Deserialize<AuthCallbackRequest>(
            """{"auth_session_id":"33333333-3333-3333-3333-333333333333"}""");

        Assert.Equal("33333333-3333-3333-3333-333333333333", request!.AuthSessionId);
        Assert.Equal(string.Empty, request.Access);
    }

    [Fact]
    public void Settings_ReadConfigurationAndTrimBaseUrl()
    {
        if (Environment.GetEnvironmentVariable("ADMIN_API_BASE_URL") is not null ||
            Environment.GetEnvironmentVariable("ADMIN_API_SERVICE_NAME") is not null)
            return; // переменные окружения имеют приоритет над конфигурацией

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:AdminApiBaseUrl"] = "https://auth.example/",
                ["Auth:ServiceName"] = " my_service "
            })
            .Build();

        Assert.Equal("https://auth.example", AdminApiAuthSettings.BaseUrl(configuration));
        Assert.Equal("my_service", AdminApiAuthSettings.ServiceName(configuration));
    }

    [Fact]
    public void Settings_DefaultToDevAdminApi()
    {
        if (Environment.GetEnvironmentVariable("ADMIN_API_BASE_URL") is not null ||
            Environment.GetEnvironmentVariable("ADMIN_API_SERVICE_NAME") is not null)
            return;

        var configuration = new ConfigurationBuilder().Build();

        Assert.Equal("https://dev.admin.pd.dezzzmond.online", AdminApiAuthSettings.BaseUrl(configuration));
        Assert.Equal("knwldg_rmbr_app", AdminApiAuthSettings.ServiceName(configuration));
    }
}
