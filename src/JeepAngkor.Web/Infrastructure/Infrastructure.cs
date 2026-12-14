using JeepAngkor.Core.Content;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace JeepAngkor.Web.Infrastructure;

/// <summary>Configuration section "Security" (S6).</summary>
public sealed class SecurityOptions
{
    public const string Section = "Security";

    /// <summary>Enforce (default), ReportOnly (browsers only log violations) or Off.</summary>
    public string CspMode { get; set; } = "Enforce";
}

/// <summary>
/// Headers the legacy IIS site never sent, plus the Content Security Policy (S6).
/// The policy is built from what the pages really load: all site scripts are self-hosted; the CMS blocks may
/// contain YouTube / Google Maps / Facebook / TripAdvisor iframes and the TripAdvisor widget scripts (the same
/// hosts the HTML sanitizer allows). Inline scripts and event handlers are not allowed anywhere.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IOptions<SecurityOptions> options)
{
    const string Common =
        "default-src 'self'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com https://static.tacdn.com; " +   // legacy markup and CMS blocks use style="..."
        "font-src 'self' data: https://fonts.gstatic.com; " +
        "img-src 'self' data: https: http:; " +                               // CMS blocks show partner logos from many hosts
        "frame-src https://www.youtube.com https://youtube.com https://www.youtube-nocookie.com https://www.google.com https://maps.google.com https://www.facebook.com https://www.tripadvisor.com; " +
        "connect-src 'self' https://www.tripadvisor.com; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";

    const string Scripts = "script-src 'self' https://www.jscache.com https://www.tripadvisor.com https://static.tacdn.com";

    /// <summary>Every page except the booking form.</summary>
    public static readonly string PublicPolicy = Common + "; " + Scripts;

    /// <summary>The booking date picker (jquery.datetimepicker) builds its date formatters with eval().</summary>
    public static readonly string BookingPolicy = Common + "; " + Scripts + " 'unsafe-eval'";

    readonly string? _header = options.Value.CspMode?.Trim().ToUpperInvariant() switch
    {
        "OFF" => null,
        "REPORTONLY" => "Content-Security-Policy-Report-Only",
        _ => "Content-Security-Policy",
    };

    public static string PolicyFor(PathString path) =>
        path.StartsWithSegments("/booking", StringComparison.OrdinalIgnoreCase) ? BookingPolicy : PublicPolicy;

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var h = context.Response.Headers;
            h.XContentTypeOptions = "nosniff";
            h.XFrameOptions = "SAMEORIGIN";
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            if (_header is not null)
            {
                h[_header] = PolicyFor(context.Request.Path);
            }
            return Task.CompletedTask;
        });
        return next(context);
    }
}

public sealed class DatabaseHealthCheck(ISiteContentRepository repo) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await repo.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("MySQL is not reachable");
}
