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
    public void MissingCookieLeavesIdentityEmpty()
    {
        var context = new DefaultHttpContext();
        var provider = new TestCurrentUserProvider(
            new HttpContextAccessor { HttpContext = context },
            new EphemeralDataProtectionProvider());
        Assert.Null(provider.UserId);
        Assert.Null(provider.FacultyId);
        Assert.Null(provider.DepartmentId);
    }
}
