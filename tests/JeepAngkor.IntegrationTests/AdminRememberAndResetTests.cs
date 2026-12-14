using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JeepAngkor.IntegrationTests;

/// <summary>"Remember Me" and "Forget Password" (approved 2026-12-14) through the real pipeline, with real Data Protection tokens.</summary>
public sealed partial class AdminRememberAndResetTests : IClassFixture<SiteFactory>
{
    const string Pass = "Angkor Jeep 2024!";
    readonly SiteFactory _factory;

    public AdminRememberAndResetTests(SiteFactory factory)
    {
        _factory = factory;
        if (!factory.Admins.Users.ContainsKey(1)) factory.Admins.AddLegacy(1, "owner@example.com");
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenRegex();

    static Uri U(string path) => new(path, UriKind.Relative);

    HttpClient Anonymous() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://jeepangkor.com"),
        AllowAutoRedirect = false,
    });

    static async Task<string> TokenAsync(HttpClient client, string url) =>
        TokenRegex().Match(await client.GetStringAsync(U(url))).Groups[1].Value;

    static FormUrlEncodedContent Form(string token, params (string, string)[] fields) =>
        new([new("__RequestVerificationToken", token), .. fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2))]);

    [Fact]
    public async Task Remember_me_sets_a_cookie_that_lasts_14_days()
    {
        var client = Anonymous();
        var token = await TokenAsync(client, "/admin/login");
        var res = await client.PostAsync(U("/admin/login"), Form(token, ("UserName", "owner@example.com"), ("Password", Pass), ("Remember", "true")));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var cookie = res.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith("__Host-JeepAngkor.Admin=", StringComparison.Ordinal));
        var expires = DateTimeOffset.Parse(Regex.Match(cookie, "expires=([^;]+)", RegexOptions.IgnoreCase).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(expires - DateTimeOffset.UtcNow, TimeSpan.FromDays(13.9), TimeSpan.FromDays(14.1));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_page_links_to_forget_password_and_has_remember_me()
    {
        var html = await Anonymous().GetStringAsync(U("/admin/login"));
        Assert.Contains("<a href=\"/admin/forgot-password\">Forget Password</a>", html, StringComparison.Ordinal);
        Assert.Contains("name=\"Remember\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forget_password_answers_the_same_for_unknown_emails_and_sends_nothing()
    {
        var client = Anonymous();
        var token = await TokenAsync(client, "/admin/forgot-password");
        _factory.Mail.Sent.Clear();
        var res = await client.PostAsync(U("/admin/forgot-password"), Form(token, ("Email", "nobody@example.com")));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Contains("If this e-mail belongs to an admin account", await client.GetStringAsync(res.Headers.Location), StringComparison.Ordinal);
        Assert.Empty(_factory.Mail.Sent);
    }

    [Fact]
    public async Task Full_reset_flow_changes_the_password_once()
    {
        _factory.Admins.AddLegacy(7, "reset@example.com");
        var client = Anonymous();
        var token = await TokenAsync(client, "/admin/forgot-password");
        _factory.Mail.Sent.Clear();
        await client.PostAsync(U("/admin/forgot-password"), Form(token, ("Email", "reset@example.com")));
        var mail = Assert.Single(_factory.Mail.Sent);
        Assert.Equal("reset@example.com", mail.To);
        Assert.StartsWith("https://jeepangkor.com/admin/reset-password?token=", mail.Link, StringComparison.Ordinal);
        var path = new Uri(mail.Link).PathAndQuery;

        var form = await client.GetStringAsync(U(path));
        Assert.Contains("Choose a new password", form, StringComparison.Ordinal);
        var resetToken = Regex.Match(form, "name=\"Token\" value=\"([^\"]+)\"").Groups[1].Value;
        var csrf = TokenRegex().Match(form).Groups[1].Value;

        var res = await client.PostAsync(U("/admin/reset-password"), Form(csrf, ("Token", WebUtility.HtmlDecode(resetToken)),
            ("Input.NewPassword", "Bayon Temple 77"), ("Input.ConfirmNewPassword", "Bayon Temple 77")));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Contains("Your password has been changed. Please sign in", await client.GetStringAsync(res.Headers.Location), StringComparison.Ordinal);
        Assert.Equal(Core.Admin.AdminPasswordFormat.Pbkdf2, _factory.Admins.Users[7].Format);

        // The same link does not work a second time.
        Assert.Contains("This link is not valid or has expired.", await client.GetStringAsync(U(path)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forged_link_is_refused()
    {
        var html = await Anonymous().GetStringAsync(U("/admin/reset-password?token=not-a-real-token"));
        Assert.Contains("This link is not valid or has expired.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Input.NewPassword", html, StringComparison.Ordinal);
    }
}
