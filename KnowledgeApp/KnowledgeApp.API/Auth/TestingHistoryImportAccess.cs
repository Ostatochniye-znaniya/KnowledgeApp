using System.Net.Http.Headers;
using System.Text.Json;
using KnowledgeApp.API.Controllers;
using KnowledgeApp.Application.DTOs.MockAuth;
using KnowledgeApp.Application.Services;
using KnowledgeApp.Application.Services.MockAuth;
using KnowledgeApp.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeApp.API.Auth;

// Проверка доступа только для импорта. Основной вход и провайдер пользователя не меняются.
public sealed class TestingHistoryImportAccess(
    IMockAuthService mockAuth, KnowledgeTestDbContext db,
    IHttpClientFactory clients, IConfiguration config, ILogger<TestingHistoryImportAccess> logger)
{
    public async Task<bool> IsAllowed(HttpContext context, CancellationToken ct)
    {
        if (mockAuth.IsEnabled)
            return context.User.IsInRole(MockRoleType.LprSlug) || context.User.IsInRole(MockRoleType.AdminSlug);

        var access = context.Request.Cookies["access_token"];
        if (string.IsNullOrWhiteSpace(access) &&
            AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var header)
            && header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase))
            access = header.Parameter;
        if (string.IsNullOrWhiteSpace(access)) return false;

        var baseUrl = Environment.GetEnvironmentVariable("ADMIN_API_BASE_URL")
            ?? config["Auth:AdminApiBaseUrl"] ?? "https://admin.kd.mospolytech.ru";
        using var client = clients.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(15);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl.TrimEnd('/')}/api/v1/users/me");
        UserProfileDto? profile;
        try
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return false;
            profile = await response.Content.ReadFromJsonAsync<UserProfileDto>(ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested &&
            e is HttpRequestException or OperationCanceledException or JsonException or FormatException or NotSupportedException)
        {
            logger.LogWarning("Не удалось проверить право импорта истории: {ErrorType}", e.GetType().Name);
            return false;
        }

        if (string.IsNullOrWhiteSpace(profile?.Email)) return false;
        var user = await db.Users.AsNoTracking().Where(u => u.Email == profile.Email)
            .Select(u => new
            {
                Status = u.Status != null ? u.Status.StatusName : null,
                Roles = u.UserRoles.Where(r => r.Role != null).Select(r => r.Role!.RoleName).ToList()
            }).SingleOrDefaultAsync(ct);
        return user is not null && AdminUserStatus.CodeOf(user.Status) != AdminUserStatus.Blocked
            && user.Roles.Any(role => role?.Trim().ToLowerInvariant() is "lpr" or "лпр"
                or "лицо, принимающее решения" or "лицо, принимающее решения (лпр)");
    }
}
