using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using JeepAngkor.UnitTests;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JeepAngkor.IntegrationTests;

/// <summary>S5: the admin content pages through the real pipeline, with in-memory data and a temporary image folder.</summary>
public sealed partial class AdminContentPagesTests : IClassFixture<SiteFactory>
{
    const string Pass = "Angkor Jeep 2024!";
    readonly SiteFactory _factory;

    public AdminContentPagesTests(SiteFactory factory)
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

    async Task<HttpClient> SignedInAsync()
    {
        var client = Anonymous();
        var token = await TokenAsync(client, "/admin/login");
        var res = await client.PostAsync(U("/admin/login"), Form(token, ("UserName", "owner@example.com"), ("Password", Pass)));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        return client;
    }

    static async Task<string> TokenAsync(HttpClient client, string url) =>
        TokenRegex().Match(await client.GetStringAsync(U(url))).Groups[1].Value;

    static FormUrlEncodedContent Form(string token, params (string, string)[] fields) =>
        new([new("__RequestVerificationToken", token), .. fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2))]);

    static MultipartFormDataContent Upload(string token, string fileName, byte[] bytes, params (string, string)[] fields)
    {
        var content = new MultipartFormDataContent { { new StringContent(token), "__RequestVerificationToken" } };
        foreach (var (k, v) in fields) content.Add(new StringContent(v), k);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(file, "image", fileName);
        return content;
    }

    public static TheoryData<string> AdminPages =>
    [
        "/admin/header", "/admin/slides", "/admin/slides/new", "/admin/slides/1/edit", "/admin/slides/1/delete",
        "/admin/photos", "/admin/photos/new", "/admin/photos/1/edit", "/admin/photos/1/delete",
        "/admin/tours", "/admin/tours/new", "/admin/tours/5/edit", "/admin/tours/5/delete",
        "/admin/tours/5/packages/new", "/admin/tours/5/packages/10/edit", "/admin/tours/5/packages/10/photos", "/admin/tours/5/packages/10/delete",
        "/admin/content/home-body", "/admin/content/contact-map", "/admin/seo", "/admin/main-contact", "/admin/smtp",
    ];

    [Theory]
    [MemberData(nameof(AdminPages))]
    public async Task Every_page_needs_sign_in(string path)
    {
        var res = await Anonymous().GetAsync(U(path));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/admin/login", res.Headers.Location!.OriginalString);
    }

    [Theory]
    [MemberData(nameof(AdminPages))]
    public async Task Every_page_renders_when_signed_in(string path)
    {
        var res = await (await SignedInAsync()).GetAsync(U(path));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(res.Headers.CacheControl!.NoStore);
    }

    [Theory]
    [InlineData("/admin/content/unknown")]
    [InlineData("/admin/slides/999/edit")]
    [InlineData("/admin/tours/6/packages/10/edit")]     // package 10 belongs to tour 5
    [InlineData("/admin/tours/6/packages/10/delete")]
    public async Task Unknown_or_mismatched_ids_are_404(string path) =>
        Assert.Equal(HttpStatusCode.NotFound, (await (await SignedInAsync()).GetAsync(U(path))).StatusCode);

    [Fact]
    public async Task Menu_links_point_to_the_new_pages()
    {
        var html = await (await SignedInAsync()).GetStringAsync(U("/admin"));
        Assert.Contains("<a href=\"/admin/content/home-body\">Home body</a>", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"/admin/tours\">Tour menus &amp; packages</a>", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"/admin\" class=\"active\">Dashboard</a>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Available after slice S5", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Html_block_saves_raw_and_previews_sanitized()
    {
        var client = await SignedInAsync();
        var token = await TokenAsync(client, "/admin/content/footer-award");
        var res = await client.PostAsync(U("/admin/content/footer-award"), Form(token, ("Html", "<p>Award</p><script>alert(1)</script>")));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("<p>Award</p><script>alert(1)</script>", _factory.AdminContent.Home[(1, "DesFooter1")]);

        var html = await client.GetStringAsync(res.Headers.Location);
        Assert.Contains("Your update is successfull", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"preview\"><p>Award</p></div>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(1)</script>", html, StringComparison.Ordinal);   // only encoded inside the textarea
    }

    [Fact]
    public async Task Post_without_antiforgery_token_is_rejected()
    {
        var client = await SignedInAsync();
        var res = await client.PostAsync(U("/admin/seo"), new FormUrlEncodedContent([new("PageTitle", "hacked")]));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.NotEqual("hacked", _factory.AdminContent.Titles[1]);
    }

    [Fact]
    public async Task Slide_upload_stores_a_generated_name_and_refuses_fake_images()
    {
        var client = await SignedInAsync();
        var token = await TokenAsync(client, "/admin/slides/new");
        var bad = await client.PostAsync(U("/admin/slides/new"), Upload(token, "shell.png", TestImages.Html, ("SlideTitle", "x"), ("Alt", "y")));
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
        Assert.Contains("The file is not a valid GIF, JPG or PNG image.", await bad.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var count = _factory.AdminContent.Slides.Count;
        var ok = await client.PostAsync(U("/admin/slides/new"), Upload(token, "My Slide.png", TestImages.Png, ("SlideTitle", "New"), ("Alt", "Alt")));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        var slide = _factory.AdminContent.Slides[^1];
        Assert.Equal(count + 1, _factory.AdminContent.Slides.Count);
        Assert.Matches("^my-slide-[0-9a-f]{8}\\.png$", slide.FileImage);
        Assert.True(File.Exists(Path.Combine(_factory.ImagesDir, slide.FileImage!)));

        // The uploaded file is served as a static image.
        var img = await Anonymous().GetAsync(U("/login/images/" + slide.FileImage));
        Assert.Equal(HttpStatusCode.OK, img.StatusCode);
        Assert.Equal("image/png", img.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Smtp_page_never_sends_the_password_and_stores_a_new_one_encrypted()
    {
        var client = await SignedInAsync();
        _factory.AdminContent.Password = "stored-secret";
        var html = await client.GetStringAsync(U("/admin/smtp"));
        Assert.DoesNotContain("stored-secret", html, StringComparison.Ordinal);
        Assert.Contains("(saved; leave empty to keep it)", html, StringComparison.Ordinal);

        var before = _factory.AdminContent.Email;
        var token = TokenRegex().Match(html).Groups[1].Value;
        (string, string)[] fields = [("Form.Server", "mail.example.com"), ("Form.Port", "587"), ("Form.Ssl", "true"),
            ("Form.Address", "sender@example.com"), ("Form.Customer", before.EmailCustomer!), ("Form.Cc", before.EmailCustomers!), ("Form.Bcc", before.Emailinfo!)];
        var res = await client.PostAsync(U("/admin/smtp"), Form(token, [.. fields, ("Form.NewPassword", "")]));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("stored-secret", _factory.AdminContent.Password);
        Assert.Equal((before.Emailinfo, before.EmailCustomers), (_factory.AdminContent.Email.Emailinfo, _factory.AdminContent.Email.EmailCustomers));

        res = await client.PostAsync(U("/admin/smtp"), Form(token, [.. fields, ("Form.NewPassword", "n3w-secret")]));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("dp1:", _factory.AdminContent.Password, StringComparison.Ordinal);
        Assert.DoesNotContain("n3w-secret", _factory.AdminContent.Password, StringComparison.Ordinal);

        // The test e-mail goes to the signed-in admin with the saved (decrypted) settings.
        _factory.Smtp.Sent.Clear();
        res = await client.PostAsync(U("/admin/smtp?handler=Test"), Form(token));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var sent = Assert.Single(_factory.Smtp.Sent);
        Assert.Equal("owner@example.com", sent.To);
        Assert.Equal(("mail.example.com", "n3w-secret"), (sent.Settings.Host, sent.Settings.Password));
    }

    [Fact]
    public async Task Smtp_page_rejects_bad_values()
    {
        var client = await SignedInAsync();
        var token = await TokenAsync(client, "/admin/smtp");
        var res = await client.PostAsync(U("/admin/smtp"), Form(token, ("Form.Server", "bad host/x"), ("Form.Port", "99999"),
            ("Form.Address", "not-an-email"), ("Form.Customer", "book@example.com")));
        var html = await res.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("Enter a host name such as mail.example.com.", html, StringComparison.Ordinal);
        Assert.Contains("The port must be a number from 1 to 65535.", html, StringComparison.Ordinal);
        Assert.Contains("Please enter a valid sender e-mail.", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/login/Administrator/Home_Body.aspx", "/admin/content/home-body")]
    [InlineData("/login/administrator/tour_show.aspx", "/admin/tours")]
    [InlineData("/login/Administrator/Homeslide_Update.aspx?id=3", "/admin/slides/3/edit")]
    [InlineData("/login/Administrator/tours_Update_photo.aspx?id=5&tourid=10", "/admin/tours/5/packages/10/photos")]
    public async Task Legacy_admin_urls_redirect_permanently(string from, string to)
    {
        var res = await Anonymous().GetAsync(U(from));
        Assert.Equal(HttpStatusCode.MovedPermanently, res.StatusCode);
        Assert.Equal(to, res.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("/login/Administrator/Homeslide_Update.aspx?id=abc")]
    [InlineData("/login/Administrator/tours_Update.aspx?id=5")]
    [InlineData("/login/Administrator/photo_Delete.aspx?id=-1")]
    public async Task Legacy_admin_urls_with_bad_ids_are_not_redirected(string from) =>
        Assert.Equal(HttpStatusCode.NotFound, (await Anonymous().GetAsync(U(from))).StatusCode);
}
