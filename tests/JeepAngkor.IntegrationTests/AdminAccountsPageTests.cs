using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JeepAngkor.IntegrationTests;

/// <summary>S4 decision (b): the account page through the real pipeline (in-memory accounts).</summary>
public sealed partial class AdminAccountsPageTests : IClassFixture<SiteFactory>
{
    const string Pass = "Angkor Jeep 2024!";
    readonly SiteFactory _factory;

    public AdminAccountsPageTests(SiteFactory factory)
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

    async Task<HttpClient> SignedInAsync(string name = "owner@example.com", string pass = Pass)
    {
        var client = Anonymous();
        var token = await TokenAsync(client, "/admin/login");
        var res = await client.PostAsync(U("/admin/login"), Form(token, ("UserName", name), ("Password", pass)));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        return client;
    }

    static async Task<string> TokenAsync(HttpClient client, string url) =>
        TokenRegex().Match(await client.GetStringAsync(U(url))).Groups[1].Value;

    static FormUrlEncodedContent Form(string token, params (string, string)[] fields) =>
        new([new("__RequestVerificationToken", token), .. fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2))]);

    [Fact]
    public async Task Page_needs_sign_in()
    {
        var res = await Anonymous().GetAsync(U("/admin/accounts"));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("/admin/login", res.Headers.Location!.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Add_then_remove_an_account_and_its_session_ends()
    {
        var owner = await SignedInAsync();
        var page = await owner.GetStringAsync(U("/admin/accounts"));
        Assert.Matches("owner@example.com\\s*<span class=\"badge\">you</span>", page);
        Assert.DoesNotContain("/admin/accounts/1/delete", page, StringComparison.Ordinal);   // no Remove button for yourself

        var token = await TokenAsync(owner, "/admin/accounts");
        var add = await owner.PostAsync(U("/admin/accounts"), Form(token,
            ("Input.Email", "guide@example.com"), ("Input.Password", "Bayon Temple 77"), ("Input.ConfirmPassword", "Bayon Temple 77")));
        Assert.Equal(HttpStatusCode.Redirect, add.StatusCode);
        Assert.Contains("The account was added.", await owner.GetStringAsync(add.Headers.Location), StringComparison.Ordinal);

        var guideId = _factory.Admins.Users.Values.Single(u => u.UserName == "guide@example.com").Id;
        var guide = await SignedInAsync("guide@example.com", "Bayon Temple 77");
        Assert.Equal(HttpStatusCode.OK, (await guide.GetAsync(U("/admin"))).StatusCode);

        token = await TokenAsync(owner, $"/admin/accounts/{guideId}/delete");
        var remove = await owner.PostAsync(U($"/admin/accounts/{guideId}/delete"), Form(token));
        Assert.Equal(HttpStatusCode.Redirect, remove.StatusCode);
        Assert.False(_factory.Admins.Users.ContainsKey(guideId));

        var after = await guide.GetAsync(U("/admin"));
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);   // removed account is sent back to the login page
    }

    [Fact]
    public async Task Removing_yourself_is_refused_on_the_server()
    {
        var owner = await SignedInAsync();
        var token = await TokenAsync(owner, "/admin/accounts/1/delete");
        var res = await owner.PostAsync(U("/admin/accounts/1/delete"), Form(token));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("You cannot remove the account you are signed in with.", await res.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.True(_factory.Admins.Users.ContainsKey(1));
    }

    [Fact]
    public async Task Mismatched_or_short_password_is_shown_and_nothing_is_added()
    {
        var owner = await SignedInAsync();
        var token = await TokenAsync(owner, "/admin/accounts");
        var res = await owner.PostAsync(U("/admin/accounts"), Form(token,
            ("Input.Email", "x@example.com"), ("Input.Password", "Bayon Temple 77"), ("Input.ConfirmPassword", "other one 1234")));
        Assert.Contains("The Confirm Password must match the Password entry.", await res.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        res = await owner.PostAsync(U("/admin/accounts"), Form(token,
            ("Input.Email", "x@example.com"), ("Input.Password", "short"), ("Input.ConfirmPassword", "short")));
        Assert.Contains("at least 10 characters", await res.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(_factory.Admins.Users.Values, u => u.UserName == "x@example.com");
    }

    [Fact]
    public async Task Post_without_antiforgery_token_is_rejected()
    {
        var owner = await SignedInAsync();
        var res = await owner.PostAsync(U("/admin/accounts"), new FormUrlEncodedContent(
            [new("Input.Email", "y@example.com"), new("Input.Password", "Bayon Temple 77"), new("Input.ConfirmPassword", "Bayon Temple 77")]));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
