using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using KnowledgeApp.Application.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace KnowledgeApp.API.Auth;

public class TestCurrentUserProvider : ICurrentUserProvider
{
    public const string CookieName = "current_user";
    private const string Purpose = "KnowledgeApp.CurrentUser.v1";
    public int? UserId { get; }
    public int? FacultyId { get; }
    public int? DepartmentId { get; }

    public record UserData(int? UserId, int? FacultyId, int? DepartmentId);

    public TestCurrentUserProvider(IHttpContextAccessor accessor, IDataProtectionProvider protection)
    {
        var context = accessor.HttpContext;
        if (context is null) return;

        var fromCookie = ReadCookie(context, protection);
        if (fromCookie is not null)
        {
            UserId = Positive(fromCookie.UserId);
            FacultyId = Positive(fromCookie.FacultyId);
            DepartmentId = Positive(fromCookie.DepartmentId);
            return;
        }

        // Cookie ещё нет (MOCK без /auth/me, тесты без cookies) — берём org-контекст из claims.
        var user = context.User;
        if (user?.Identity?.IsAuthenticated != true) return;

        UserId = ReadClaim(user, "user_id") ?? ReadClaim(user, ClaimTypes.NameIdentifier);
        FacultyId = ReadClaim(user, "faculty_id");
        DepartmentId = ReadClaim(user, "department_id");
    }

    public static void WriteCookie(HttpContext context, IDataProtectionProvider protection, UserData user)
    {
        var value = protection.CreateProtector(Purpose).ToTimeLimitedDataProtector()
            .Protect(JsonSerializer.Serialize(user), TimeSpan.FromDays(7));
        context.Response.Cookies.Append(CookieName, value, new CookieOptions
        {
            HttpOnly = true, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Lax,
            Path = "/", MaxAge = TimeSpan.FromDays(7)
        });
    }

    private static UserData? ReadCookie(HttpContext context, IDataProtectionProvider protection)
    {
        var value = context.Request.Cookies[CookieName];
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            var json = protection.CreateProtector(Purpose).ToTimeLimitedDataProtector().Unprotect(value);
            return JsonSerializer.Deserialize<UserData>(json);
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static int? ReadClaim(ClaimsPrincipal user, string type) =>
        Positive(int.TryParse(user.FindFirstValue(type), out var value) ? value : null);

    private static int? Positive(int? value) => value > 0 ? value : null;
}
