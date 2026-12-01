using System.Security.Claims;
using KnowledgeApp.API.Auth;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace KnowledgeApp.Tests;

public class CurrentUserProviderTests
{
    [Fact]
    public void SignedCookieRoundTripsIdentity()
    {
        var protection = new EphemeralDataProtectionProvider();
        var response = new DefaultHttpContext();
        TestCurrentUserProvider.WriteCookie(response, protection, new(42, 3, 7));
        var cookie = response.Response.Headers.SetCookie.ToString().Split(';')[0];
        var request = new DefaultHttpContext();
        request.Request.Headers.Cookie = cookie;
        var provider = new TestCurrentUserProvider(new HttpContextAccessor { HttpContext = request }, protection);
        Assert.Equal(42, provider.UserId);
        Assert.Equal(3, provider.FacultyId);
        Assert.Equal(7, provider.DepartmentId);
    }

    [Fact]
    public void UntrustedCookieCannotImpersonateUser()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = "user_data=%7B%22id%22%3A42%7D; current_user=invalid";
        var provider = new TestCurrentUserProvider(new HttpContextAccessor { HttpContext = context }, new EphemeralDataProtectionProvider());
        Assert.Null(provider.UserId);
        Assert.Null(provider.FacultyId);
        Assert.Null(provider.DepartmentId);
    }

    [Fact]
    public void AuthenticatedClaimsFillIdentityWhenCookieMissing()
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("user_id", "4"),
                new Claim("faculty_id", "1"),
                new Claim("department_id", "2")
            ], authenticationType: "MockAuth"))
        };

        var provider = new TestCurrentUserProvider(
            new HttpContextAccessor { HttpContext = context },
            new EphemeralDataProtectionProvider());

        Assert.Equal(4, provider.UserId);
        Assert.Equal(1, provider.FacultyId);
        Assert.Equal(2, provider.DepartmentId);
    }

    [Fact]
    public void CookieWinsOverClaims()
    {
        var protection = new EphemeralDataProtectionProvider();
        var response = new DefaultHttpContext();
        TestCurrentUserProvider.WriteCookie(response, protection, new(42, 3, 7));
        var cookie = response.Response.Headers.SetCookie.ToString().Split(';')[0];

        var request = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("user_id", "4"),
                new Claim("faculty_id", "1"),
                new Claim("department_id", "2")
            ], authenticationType: "MockAuth"))
        };
        request.Request.Headers.Cookie = cookie;

        var provider = new TestCurrentUserProvider(new HttpContextAccessor { HttpContext = request }, protection);

        Assert.Equal(42, provider.UserId);
        Assert.Equal(3, provider.FacultyId);
        Assert.Equal(7, provider.DepartmentId);
    }
}
