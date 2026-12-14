using System.Net;
using System.Text.RegularExpressions;
using JeepAngkor.Web.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JeepAngkor.IntegrationTests;

public class ReportOnlyCspFactory : SiteFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Security:CspMode", "ReportOnly");
    }
}

/// <summary>S6: security headers and the Content Security Policy.</summary>
public sealed partial class SecurityHeadersTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    static Uri U(string path) => new(path, UriKind.Relative);

    HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://jeepangkor.com"),
        AllowAutoRedirect = false,
    });

    [Theory]
    [InlineData("/")]
    [InlineData("/contact-us")]
    [InlineData("/admin/login")]
    [InlineData("/no-such-page")]
    public async Task Pages_send_the_csp_and_basic_headers(string path)
    {
        var res = await Client().GetAsync(U(path));
        var csp = res.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Equal(SecurityHeadersMiddleware.PublicPolicy, csp);
        Assert.Contains("script-src 'self' https://www.jscache.com", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("'unsafe-inline' https://www.jscache.com", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", csp, StringComparison.Ordinal);
        Assert.Contains("object-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'self'", csp, StringComparison.Ordinal);
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("SAMEORIGIN", res.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public void Only_the_booking_page_allows_eval_for_its_date_picker()
    {
        Assert.Equal(SecurityHeadersMiddleware.BookingPolicy, SecurityHeadersMiddleware.PolicyFor("/booking"));
        Assert.Equal(SecurityHeadersMiddleware.PublicPolicy, SecurityHeadersMiddleware.PolicyFor("/booking-other"));
        Assert.Equal(SecurityHeadersMiddleware.PublicPolicy, SecurityHeadersMiddleware.PolicyFor("/tour-detail"));
        Assert.EndsWith("'unsafe-eval'", SecurityHeadersMiddleware.BookingPolicy, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\son[a-z]+\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex InlineHandler();

    [GeneratedRegex(@"<script(?![^>]*\ssrc=)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex InlineScript();

    [Theory]
    [InlineData("/")]
    [InlineData("/contact-us")]
    [InlineData("/booking?id=1&tid=5")]
    [InlineData("/admin/login")]
    public async Task Rendered_pages_have_no_inline_scripts_or_handlers(string path)
    {
        var html = await (await Client().GetAsync(U(path))).Content.ReadAsStringAsync();
        Assert.DoesNotMatch(InlineHandler(), html);
        Assert.DoesNotMatch(InlineScript(), html);
    }

    [Fact]
    public async Task Admin_page_sources_have_no_inline_handlers()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "JeepAngkor.Web", "Pages");
        var files = Directory.EnumerateFiles(Path.GetFullPath(dir), "*.cshtml", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(files);
        foreach (var f in files)
        {
            var text = await File.ReadAllTextAsync(f);
            Assert.False(InlineHandler().IsMatch(text), $"Inline event handler in {Path.GetFileName(f)}");
            Assert.False(InlineScript().IsMatch(text), $"Inline script in {Path.GetFileName(f)}");
        }
    }
}

public sealed class ReportOnlyCspTests(ReportOnlyCspFactory factory) : IClassFixture<ReportOnlyCspFactory>
{
    [Fact]
    public async Task Report_only_mode_uses_the_report_only_header()
    {
        var res = await factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com") }).GetAsync(new Uri("/", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.False(res.Headers.Contains("Content-Security-Policy"));
        Assert.Equal(SecurityHeadersMiddleware.PublicPolicy, res.Headers.GetValues("Content-Security-Policy-Report-Only").Single());
    }
}
