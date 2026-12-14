using System.Net;
using System.Text.RegularExpressions;
using JeepAngkor.UnitTests;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JeepAngkor.IntegrationTests;

/// <summary>S4: admin sign-in through the real pipeline (cookie auth, antiforgery, policy, redirects) with in-memory accounts.</summary>
public sealed partial class AdminAuthTests : IClassFixture<SiteFactory>
{
    const string Pass = "Angkor Jeep 2024!";
    readonly SiteFactory _factory;

    public AdminAuthTests(SiteFactory factory)
    {
        _factory = factory;
        factory.Admins.Users.Clear();
        factory.Admins.AddLegacy(1, "owner@example.com");
        factory.Admins.AddLegacy(2, "second@example.com");
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenRegex();

    HttpClient Client() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://jeepangkor.com"),
        AllowAutoRedirect = false,
    });

    static Uri U(string path) => new(path, UriKind.Relative);

    static async Task<string> TokenAsync(HttpClient client, string url) =>
        TokenRegex().Match(await client.GetStringAsync(U(url))).Groups[1].Value;

    static FormUrlEncodedContent Form(string token, params (string, string)[] fields) =>
        new([new("__RequestVerificationToken", token), .. fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2))]);

    static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string user, string pass) =>
        await client.PostAsync(U("/admin/login"), Form(await TokenAsync(client, "/admin/login"), ("UserName", user), ("Password", pass)));

    [Fact]
    public async Task Admin_pages_need_sign_in_and_ignore_return_urls()
    {
        var client = Client();
        foreach (var path in new[] { "/admin", "/admin/change-password", "/ADMIN" })
        {
            var res = await client.GetAsync(U(path));
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            Assert.Equal("/admin/login", res.Headers.Location!.OriginalString);
        }
    }

    [Fact]
    public async Task Login_page_renders_and_is_not_cached()
    {
        var res = await Client().GetAsync(U("/admin/login"));
        var html = await res.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("<h1>Administrator login</h1>", html, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"E-mail\"", html, StringComparison.Ordinal);
        Assert.Contains("<link href=\"/admin/admin.css\" rel=\"stylesheet\" />", html, StringComparison.Ordinal);
        Assert.Contains(">Jeep Angkor Siem Reap</a>. All rights reserved.", html, StringComparison.Ordinal);
        Assert.True(res.Headers.CacheControl!.NoStore);
        Assert.Equal("noindex, nofollow", res.Headers.GetValues("X-Robots-Tag").Single());
    }

    [Fact]
    public async Task Login_without_antiforgery_token_is_rejected()
    {
        var res = await Client().PostAsync(U("/admin/login"),
            new FormUrlEncodedContent([new("UserName", "owner@example.com"), new("Password", Pass)]));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(Core.Admin.AdminPasswordFormat.LegacySha1, _factory.Admins.Users[1].Format);   // nothing was checked
    }

    [Fact]
    public async Task Wrong_password_shows_the_legacy_failure_text_and_sets_no_cookie()
    {
        var client = Client();
        var res = await LoginAsync(client, "owner@example.com", "wrong");
        var html = await res.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("Your login attempt was not successful. Please try again.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("JeepAngkor.Admin", string.Join(';', res.Headers.TryGetValues("Set-Cookie", out var c) ? c : []), StringComparison.Ordinal);
        Assert.DoesNotContain("value=\"wrong\"", html, StringComparison.Ordinal);       // the password is never echoed
        Assert.Contains("value=\"owner@example.com\"", html, StringComparison.Ordinal); // the user name is kept, encoded
    }

    [Fact]
    public async Task Correct_password_signs_in_with_a_secure_session_cookie()
    {
        var client = Client();
        var res = await LoginAsync(client, "OWNER@example.com", Pass);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/admin", res.Headers.Location!.OriginalString);

        var cookie = res.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith("__Host-JeepAngkor.Admin=", StringComparison.Ordinal));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires", cookie, StringComparison.OrdinalIgnoreCase);    // ends with the browser, as legacy

        var home = await client.GetAsync(U("/admin"));
        var html = await home.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Contains("Hi. Jeep Angkor Siem Reap. ", html, StringComparison.Ordinal);
        Assert.Contains("Welcome to Administrator", html, StringComparison.Ordinal);
        Assert.Contains("<title>Jeep Angkor - Site title</title>", html, StringComparison.Ordinal);
        Assert.Equal(Core.Admin.AdminPasswordFormat.Pbkdf2, _factory.Admins.Users[1].Format);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        var client = Client();
        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(client, "second@example.com", "wrong " + i);
        }
        var res = await LoginAsync(client, "second@example.com", Pass);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("Your login attempt was not successful. Please try again.", await res.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.NotNull(_factory.Admins.Users[2].LockoutEndUtc);
    }

    [Fact]
    public async Task Sign_out_needs_a_post_with_token()
    {
        var client = Client();
        await LoginAsync(client, "owner@example.com", Pass);

        var get = await client.GetAsync(U("/admin/logout"));
        Assert.Equal("/admin", get.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(U("/admin"))).StatusCode);   // still signed in

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(U("/admin/logout"), new FormUrlEncodedContent([]))).StatusCode);

        var post = await client.PostAsync(U("/admin/logout"), Form(await TokenAsync(client, "/admin")));
        Assert.Equal("/admin/login", post.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(U("/admin"))).StatusCode);
    }

    [Fact]
    public async Task Change_password_validates_like_legacy_and_ends_other_sessions()
    {
        var me = Client();
        var other = Client();
        await LoginAsync(me, "owner@example.com", Pass);
        await LoginAsync(other, "owner@example.com", Pass);

        var mismatch = await me.PostAsync(U("/admin/change-password"), Form(await TokenAsync(me, "/admin/change-password"),
            ("Input.CurrentPassword", Pass), ("Input.NewPassword", "a new long password"), ("Input.ConfirmNewPassword", "something else")));
        var html = await mismatch.Content.ReadAsStringAsync();
        Assert.Contains("The Confirm New Password must match the New Password entry.", html, StringComparison.Ordinal);

        var empty = await me.PostAsync(U("/admin/change-password"), Form(await TokenAsync(me, "/admin/change-password")));
        html = await empty.Content.ReadAsStringAsync();
        Assert.Contains("Password is required.", html, StringComparison.Ordinal);
        Assert.Contains("New Password is required.", html, StringComparison.Ordinal);

        var ok = await me.PostAsync(U("/admin/change-password"), Form(await TokenAsync(me, "/admin/change-password"),
            ("Input.CurrentPassword", Pass), ("Input.NewPassword", "a new long password"), ("Input.ConfirmNewPassword", "a new long password")));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        var done = await me.GetStringAsync(U("/admin/change-password"));
        Assert.Contains("Your password has been changed!", done, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.OK, (await me.GetAsync(U("/admin"))).StatusCode);          // this session got a new cookie
        Assert.Equal(HttpStatusCode.Redirect, (await other.GetAsync(U("/admin"))).StatusCode); // the other one ended
    }

    [Theory]
    [InlineData("/login/Default.aspx", "/admin/login")]
    [InlineData("/login/", "/admin/login")]
    [InlineData("/LOGIN/administrator/default.aspx", "/admin")]
    [InlineData("/login/Administrator/MemberShip_ChangePassword.aspx", "/admin/change-password")]
    public async Task Legacy_admin_urls_redirect_permanently(string from, string to)
    {
        var res = await Client().GetAsync(U(from));
        Assert.Equal(HttpStatusCode.MovedPermanently, res.StatusCode);
        Assert.Equal(to, res.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Legacy_login_post_is_not_redirected()
    {
        var res = await Client().PostAsync(U("/login/Default.aspx"), new FormUrlEncodedContent([]));
        Assert.NotEqual(HttpStatusCode.MovedPermanently, res.StatusCode);
    }
}

/// <summary>The form-post limit applies to the login form but not to signed-in admins.</summary>
public class AdminRateLimitTests(LowLimitSiteFactory factory) : IClassFixture<LowLimitSiteFactory>
{
    [Fact]
    public async Task Signed_in_admin_posts_are_not_limited()
    {
        factory.Admins.Users.Clear();
        factory.Admins.AddLegacy(1, "owner@example.com");
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://jeepangkor.com"), AllowAutoRedirect = false });
        var token = Regex.Match(await client.GetStringAsync(new Uri("/admin/login", UriKind.Relative)),
            "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        var login = await client.PostAsync(new Uri("/admin/login", UriKind.Relative),
            new FormUrlEncodedContent([new("__RequestVerificationToken", token), new("UserName", "owner@example.com"), new("Password", "Angkor Jeep 2024!")]));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        token = Regex.Match(await client.GetStringAsync(new Uri("/admin/change-password", UriKind.Relative)),
            "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        for (var i = 0; i < 5; i++)
        {
            var res = await client.PostAsync(new Uri("/admin/change-password", UriKind.Relative),
                new FormUrlEncodedContent([new("__RequestVerificationToken", token)]));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }
    }
}
