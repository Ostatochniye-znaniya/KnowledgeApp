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
        var value = accessor.HttpContext?.Request.Cookies[CookieName];
        if (string.IsNullOrWhiteSpace(value)) return;
        try
        {
            var json = protection.CreateProtector(Purpose).ToTimeLimitedDataProtector().Unprotect(value);
            var user = JsonSerializer.Deserialize<UserData>(json);
            UserId = Positive(user?.UserId);
            FacultyId = Positive(user?.FacultyId);
            DepartmentId = Positive(user?.DepartmentId);
        }
        catch (CryptographicException) { }
        catch (JsonException) { }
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

    private static int? Positive(int? value) => value > 0 ? value : null;
}
