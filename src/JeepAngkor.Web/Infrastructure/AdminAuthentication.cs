using System.Globalization;
using System.Security.Claims;
using JeepAngkor.Core.Admin;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace JeepAngkor.Web.Infrastructure;

/// <summary>
/// S4 / D4: cookie sign-in for /admin. Replaces Forms authentication (legacy: login at /login/Default.aspx,
/// non-persistent cookie, 30-minute sliding timeout, every signed-in account may open every admin page).
/// </summary>
public static class AdminAuthentication
{
    public const string Scheme = "Admin";
    public const string Policy = "Admin";
    public const string StampClaim = "jeepangkor:stamp";

    public static IServiceCollection AddAdminAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(Scheme).AddCookie(Scheme, o =>
        {
            o.Cookie.Name = "__Host-JeepAngkor.Admin";
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.Path = "/";
            o.ExpireTimeSpan = TimeSpan.FromMinutes(30);
            o.SlidingExpiration = true;
            o.LoginPath = "/admin/login";
            o.LogoutPath = "/admin/logout";
            o.AccessDeniedPath = "/admin/login";
            // Legacy ignored ReturnUrl and always went to the admin home; keeping that also rules out open redirects.
            o.Events.OnRedirectToLogin = ToLogin;
            o.Events.OnRedirectToAccessDenied = ToLogin;
            o.Events.OnValidatePrincipal = ValidateAsync;
        });
        services.AddAuthorizationBuilder()
            .AddPolicy(Policy, p => p.AddAuthenticationSchemes(Scheme).RequireAuthenticatedUser());
        return services;
    }

    public static ClaimsPrincipal CreatePrincipal(AdminUser user, string securityStamp)
    {
        ArgumentNullException.ThrowIfNull(user);
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(StampClaim, securityStamp),
        ], Scheme);
        return new ClaimsPrincipal(identity);
    }

    /// <summary>
    /// Without <paramref name="remember"/> the cookie ends with the browser (as legacy) or after 30 idle minutes. With
    /// "Remember Me" it is kept for Admin:RememberMeDays (sliding: the cookie handler renews it for the same span).
    /// </summary>
    public static Task SignInAsync(HttpContext context, AdminUser user, string securityStamp, bool remember = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        var props = new AuthenticationProperties { IsPersistent = remember };
        if (remember)
        {
            var days = context.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<AdminAuthOptions>>().Value.RememberMeDays;
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            props.IssuedUtc = now;
            props.ExpiresUtc = now.AddDays(days);
        }
        return context.SignInAsync(Scheme, CreatePrincipal(user, securityStamp), props);
    }

    /// <summary>New cookie after a password change, keeping "Remember Me" if the current sign-in had it.</summary>
    public static async Task RenewSignInAsync(HttpContext context, AdminUser user, string securityStamp)
    {
        ArgumentNullException.ThrowIfNull(context);
        var current = await context.AuthenticateAsync(Scheme);
        await SignInAsync(context, user, securityStamp, current.Properties?.IsPersistent == true);
    }

    public static int? UserId(ClaimsPrincipal user) =>
        int.TryParse(user?.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    static Task ToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.Redirect(context.Request.PathBase + "/admin/login");
        return Task.CompletedTask;
    }

    /// <summary>Every request: the account must still exist and be approved, and its password must not have changed since sign-in.</summary>
    static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var auth = context.HttpContext.RequestServices.GetRequiredService<AdminAuthService>();
        var id = context.Principal is { } p ? UserId(p) : null;
        var stamp = context.Principal?.FindFirstValue(StampClaim);
        if (id is null || !await auth.IsSessionValidAsync(id.Value, stamp, context.HttpContext.RequestAborted))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(Scheme);
        }
    }
}
