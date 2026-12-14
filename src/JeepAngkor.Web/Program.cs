using System.Threading.RateLimiting;
using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Enquiries;
using JeepAngkor.Core.Content;
using JeepAngkor.Core.Html;
using JeepAngkor.Core.Layout;
using JeepAngkor.Data;
using JeepAngkor.Web.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using MySqlConnector;

// A .env file next to the app (or in the folder it is started from) sets environment variables first, so it can also
// choose ASPNETCORE_ENVIRONMENT. Real environment variables (IIS app pool, web.config, shell) always win.
DotEnv.Load(Directory.GetCurrentDirectory(), AppContext.BaseDirectory);

var builder = WebApplication.CreateBuilder(args);

// The connection string comes from ConnectionStrings:JeepAngkor (user-secrets, environment or .env), or is built from
// DB_HOST, DB_PORT, DB_NAME, DB_USER and DB_PASSWORD. It is never stored in appsettings.
var connectionString = builder.Configuration.GetConnectionString("JeepAngkor")
    ?? DotEnv.MySqlConnectionString(k => builder.Configuration[k]);

builder.Services.AddRazorPages(o =>
{
    // Legacy <location path="Administrator"><deny users="?"/>: every page under /admin needs a signed-in admin, except the login page.
    o.Conventions.AuthorizeFolder("/Admin", AdminAuthentication.Policy);
    o.Conventions.AllowAnonymousToPage("/Admin/Login");
    o.Conventions.AllowAnonymousToPage("/Admin/ForgotPassword");
    o.Conventions.AllowAnonymousToPage("/Admin/ResetPassword");
});
// Khmer and other non-Latin text is written as UTF-8, not as &#x...; entities.
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection(SiteOptions.Section));
builder.Services.AddSingleton(_ => new MySqlDataSource(
    connectionString ?? throw new InvalidOperationException(
        "The database connection is not set. Put DB_NAME, DB_USER and DB_PASSWORD (and DB_HOST, DB_PORT) in .env, or set ConnectionStrings:JeepAngkor.")));
builder.Services.AddSingleton<MySqlSiteContentRepository>();
builder.Services.AddSingleton<ISiteContentRepository>(sp => sp.GetRequiredService<MySqlSiteContentRepository>());
builder.Services.AddSingleton<ITourRepository>(sp => sp.GetRequiredService<MySqlSiteContentRepository>());
builder.Services.AddSingleton<ICmsHtmlSanitizer, CmsHtmlSanitizer>();
builder.Services.AddSingleton<ISiteLayoutService, SiteLayoutService>();
builder.Services.AddSingleton<IContentPageService, ContentPageService>();
builder.Services.AddSingleton<ITourPageService, TourPageService>();

// S3 / D3: contact and booking enquiries.
// SMTP: managed on the admin SMTP page (Db_EmailAddress, password encrypted); Enquiries:Smtp:Host in configuration overrides it.
builder.Services.Configure<SmtpOverrideOptions>(builder.Configuration.GetSection(SmtpOverrideOptions.Section));
builder.Services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
builder.Services.AddSingleton<ISmtpSender, SmtpSender>();
builder.Services.AddSingleton<SmtpSettingsService>();
builder.Services.AddSingleton<IEnquiryRepository, MySqlEnquiryRepository>();
builder.Services.AddSingleton<IEnquiryNotifier, SmtpEnquiryNotifier>();
builder.Services.AddSingleton<EnquiryService>();

// S4 / D4: admin sign-in.
builder.Services.Configure<AdminAuthOptions>(builder.Configuration.GetSection(AdminAuthOptions.Section));
builder.Services.AddSingleton<IAdminUserRepository, MySqlAdminUserRepository>();
builder.Services.AddSingleton<AdminAuthService>();
builder.Services.AddSingleton<IAdminAccountRepository, MySqlAdminAccountRepository>();
builder.Services.AddSingleton<AdminAccountService>();
// "Forget Password": signed reset links (Data Protection keys) e-mailed through the Enquiries:Smtp server.
builder.Services.AddSingleton<IAdminResetTokens, DataProtectionResetTokens>();
builder.Services.AddSingleton<IAdminMailer, SmtpAdminMailer>();
builder.Services.AddSingleton<AdminPasswordResetService>();
builder.Services.AddAdminAuthentication();

// S5 / D5: admin content and image uploads.
builder.Services.Configure<UploadOptions>(builder.Configuration.GetSection(UploadOptions.Section));
builder.Services.AddSingleton<IAdminContentRepository, MySqlAdminContentRepository>();
builder.Services.AddSingleton(sp =>
{
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<UploadOptions>>().Value;
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    // Default: {web root}/login/images, the folder the legacy admin wrote to (served at /login/images/...).
    var dir = string.IsNullOrWhiteSpace(o.ImagesPath) ? Path.Combine(env.WebRootPath, "login", "images") : o.ImagesPath;
    return new ImageStore(dir, o.MaxImageBytes);
});
builder.Services.AddSingleton<AdminContentService>();
// Uploads larger than the image limit are refused before the body is read.
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = 8 * 1024 * 1024);
// At most Enquiries:PostsPer10Minutes (default 5) form posts per client IP per 10 minutes; GET is never limited. Behind a reverse proxy this needs
// the forwarded-headers setup from S6, or every visitor shares the proxy's IP.
var postLimit = builder.Configuration.GetValue("Enquiries:PostsPer10Minutes", 5);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        // Error-page re-executions (status code pages, exception handler) are not counted a second time.
        // Signed-in admins are not limited (they post many edits); the admin login form is.
        HttpMethods.IsPost(ctx.Request.Method)
            && ctx.User.Identity?.IsAuthenticated != true
            && ctx.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodeReExecuteFeature>() is null
            && ctx.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>() is null
            ? RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = postLimit, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 })
            : RateLimitPartition.GetNoLimiter("get"));
});
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

// S6: security headers and CSP (Security:CspMode = Enforce | ReportOnly | Off).
builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection(SecurityOptions.Section));
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

// S6: behind a reverse proxy (nginx, a load balancer) the client IP and scheme come from X-Forwarded-For/-Proto.
// Only proxies listed in ForwardedHeaders:KnownProxies (IP addresses) or ForwardedHeaders:KnownNetworks (CIDR) are
// trusted, plus loopback. IIS (in-process or out-of-process) does not need this: its module passes them itself.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    foreach (var ip in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
    {
        o.KnownProxies.Add(System.Net.IPAddress.Parse(ip));
    }
    foreach (var net in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
    {
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(net));
    }
});

// S6: the keys that protect the admin sign-in cookie and the antiforgery tokens. Without a fixed folder they live in the
// user profile (or only in memory), so a restart or a second server signs admins out and breaks open forms.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("JeepAngkor");
if (!string.IsNullOrWhiteSpace(keysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}
builder.Services.AddHsts(o => { o.MaxAge = TimeSpan.FromDays(365); o.IncludeSubDomains = false; });

var app = builder.Build();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    // Legacy showed stack traces to visitors (customErrors Off, debug=true). Now: generic page, details in the log.
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/Error", "?code={0}");
app.UseHttpsRedirection();
// Admin uploads are written at run time, so they are served from disk (MapStaticAssets only knows build-time files).
// Only known image content types are served; nothing in this folder is ever executed.
var imageStore = app.Services.GetRequiredService<ImageStore>();
Directory.CreateDirectory(imageStore.Directory);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(imageStore.Directory),
    RequestPath = "/login/images",
    ServeUnknownFileTypes = false,
});
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<LegacyRedirectMiddleware>();

app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.Use((ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase))
    {
        // Admin pages are never cached by browsers or proxies and never indexed.
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
    return next(ctx);
});

app.MapStaticAssets();
app.MapHealthChecks("/health");
app.MapRazorPages().WithStaticAssets();

app.Run();

/// <summary>Entry point marker for WebApplicationFactory in the integration tests.</summary>
public partial class Program;
