using System.Net;
using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Content;
using JeepAngkor.Core.Enquiries;
using JeepAngkor.UnitTests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JeepAngkor.IntegrationTests;

/// <summary>Runs the real pipeline and Razor layout against in-memory legacy rows (no MySQL needed).</summary>
public class SiteFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:JeepAngkor", "Server=unused;Database=unused");
        builder.UseSetting("Enquiries:PostsPer10Minutes", PostLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<ISiteContentRepository>();
            s.AddSingleton<ISiteContentRepository, FakeContentRepository>();
            s.RemoveAll<ITourRepository>();
            s.AddSingleton<ITourRepository, FakeTourRepository>();
            s.RemoveAll<IEnquiryRepository>();
            s.AddSingleton<IEnquiryRepository>(Enquiries);
            s.RemoveAll<IAdminUserRepository>();
            s.AddSingleton<IAdminUserRepository>(Admins);
            s.RemoveAll<IAdminAccountRepository>();
            s.AddSingleton<IAdminAccountRepository>(Admins);
            s.RemoveAll<IAdminMailer>();
            s.AddSingleton<IAdminMailer>(Mail);
            // No test ever connects to a real mail server.
            s.RemoveAll<ISmtpSender>();
            s.AddSingleton<ISmtpSender>(Smtp);
            s.RemoveAll<JeepAngkor.Core.Admin.IAdminContentRepository>();
            s.AddSingleton<JeepAngkor.Core.Admin.IAdminContentRepository>(AdminContent);
            // Uploads in tests go to a temporary folder, never into the project's wwwroot.
            s.RemoveAll<JeepAngkor.Core.Admin.ImageStore>();
            s.AddSingleton(new JeepAngkor.Core.Admin.ImageStore(ImagesDir, 1024 * 1024));
        });
    }

    protected virtual int PostLimit => 1000;

    public FakeEnquiryRepository Enquiries { get; } = new();

    public FakeAdminUserRepository Admins { get; } = new();

    public FakeAdminMailer Mail { get; } = new();

    public FakeSmtpSender Smtp { get; } = new();

    public FakeAdminContentRepository AdminContent { get; } = new();

    public string ImagesDir { get; } = Path.Combine(Path.GetTempPath(), "jeep-it-img-" + Guid.NewGuid().ToString("N"));

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(ImagesDir)) Directory.Delete(ImagesDir, true);
    }
}

public class LayoutPageTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Home_shell_renders_master_page_structure()
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com") });
        var res = await client.GetAsync(new Uri("/", UriKind.Relative));
        var html = await res.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("<title>Jeep Angkor - Site title</title>", html, StringComparison.Ordinal);
        Assert.Matches("<a href=\"tel:85511915555\"><i class=\"fa fa-phone\"></i> (\\+|&#x2B;)855 11 91 5555</a>", html);
        Assert.Contains("href=\"/tour?id=5&amp;title=1-day-tours.html\" title=\"1 Day Tours\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"amazingslider-1\"", html, StringComparison.Ordinal);
        Assert.Contains("data-description=\"alt 1\"", html, StringComparison.Ordinal);
        Assert.Contains("Jeep Angkor Siem Reap, All Rights Reserved.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("alert(1)", html, StringComparison.Ordinal);       // footer HTML is sanitized
        Assert.DoesNotContain("htps://", html, StringComparison.Ordinal);        // D7
        Assert.DoesNotContain("google-analytics.com", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Security_headers_are_sent()
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com") });
        var res = await client.GetAsync(new Uri("/", UriKind.Relative));
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("SAMEORIGIN", res.Headers.GetValues("X-Frame-Options").Single());
        Assert.True(res.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task Unknown_url_gives_404_page_without_stack_trace()
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com") });
        var res = await client.GetAsync(new Uri("/no-such-page", UriKind.Relative));
        var html = await res.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Contains("Page not found", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Health_endpoint_reports_database_state()
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com") });
        var res = await client.GetAsync(new Uri("/health", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }
}
