using System.Net;
using System.Text.RegularExpressions;
using JeepAngkor.Core.Enquiries;

namespace JeepAngkor.IntegrationTests;

public sealed partial class EnquiryFormsTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenRegex();

    HttpClient Client() => factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com"), AllowAutoRedirect = false });

    static async Task<string> TokenAsync(HttpClient client, string url)
    {
        var html = await client.GetStringAsync(new Uri(url, UriKind.Relative));
        return TokenRegex().Match(html).Groups[1].Value;
    }

    static FormUrlEncodedContent Form(string token, params (string, string)[] fields) =>
        new([new("__RequestVerificationToken", token), .. fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2))]);

    static readonly (string, string)[] ValidContact =
    [
        ("Input.Title", "Mrs."), ("Input.FullName", "Jane Doe"), ("Input.Email", "jane@example.com"),
        ("Input.Country", "Cambodia"), ("Input.Subject", "Sunrise tour"), ("Input.Comment", "<script>x</script> Hello"),
    ];

    [Fact]
    public async Task Contact_page_renders_legacy_markup()
    {
        var html = await Client().GetStringAsync(new Uri("/contact-us", UriKind.Relative));
        Assert.Contains("<title>Contact Us - Jeep Angkor Siem Reap</title>", html, StringComparison.Ordinal);
        Assert.Contains("<p>body 4</p>", html, StringComparison.Ordinal);               // Db_Home 4 DesBody
        Assert.Contains("<p>body1 4</p>", html, StringComparison.Ordinal);              // Db_Home 4 DesBody1 (map)
        Assert.Contains("<div class=\"contact-form\">", html, StringComparison.Ordinal);
        Assert.Contains("<option value=\"Cambodia\">Cambodia</option>", html, StringComparison.Ordinal);
        Assert.Contains("__RequestVerificationToken", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Valid_contact_post_is_stored_and_redirects()
    {
        var client = Client();
        var before = factory.Enquiries.Saved.Count;
        var res = await client.PostAsync(new Uri("/contact-us", UriKind.Relative), Form(await TokenAsync(client, "/contact-us"), ValidContact));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/contact-us", res.Headers.Location!.OriginalString);
        Assert.Equal(before + 1, factory.Enquiries.Saved.Count);
        var after = await client.GetStringAsync(new Uri("/contact-us", UriKind.Relative));
        Assert.Contains("class=\"message_box\"", after, StringComparison.Ordinal);      // shown once after the redirect
    }

    [Fact]
    public async Task Post_without_antiforgery_token_is_rejected()
    {
        var before = factory.Enquiries.Saved.Count;
        var res = await Client().PostAsync(new Uri("/contact-us", UriKind.Relative), new FormUrlEncodedContent(
            ValidContact.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2))));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(before, factory.Enquiries.Saved.Count);
    }

    [Fact]
    public async Task Invalid_contact_post_shows_messages_and_keeps_values()
    {
        var client = Client();
        var res = await client.PostAsync(new Uri("/contact-us", UriKind.Relative), Form(await TokenAsync(client, "/contact-us"),
            ("Input.Title", "Mrs."), ("Input.FullName", "Jane <b>Doe</b>"), ("Input.Email", "not-an-email"), ("Input.Country", "Atlantis")));
        var html = await res.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("Please enter a valid email address.", html, StringComparison.Ordinal);
        Assert.Contains("Please select your nationality.", html, StringComparison.Ordinal);
        Assert.Contains("Please enter a subject.", html, StringComparison.Ordinal);
        Assert.Contains("value=\"Jane &lt;b&gt;Doe&lt;/b&gt;\"", html, StringComparison.Ordinal);   // re-shown encoded
    }

    [Fact]
    public async Task Honeypot_post_looks_successful_but_stores_nothing()
    {
        var client = Client();
        var before = factory.Enquiries.Saved.Count;
        var res = await client.PostAsync(new Uri("/contact-us", UriKind.Relative),
            Form(await TokenAsync(client, "/contact-us"), [.. ValidContact, ("Input.Website", "http://spam.example")]));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(before, factory.Enquiries.Saved.Count);
    }

    [Fact]
    public async Task Booking_uses_tour_from_database_not_from_the_browser()
    {
        var client = Client();
        const string url = "/booking?id=38&tid=58&title=day-jeep-tours-in-siem-reap-angkor-jeep-tour.html";
        var page = await client.GetStringAsync(new Uri(url, UriKind.Relative));
        Assert.Contains("<title>Angkor Jeep Tour - Day Jeep Tours in Siem Reap</title>", page, StringComparison.Ordinal);
        Assert.Contains("<h1>Booking: Angkor Jeep Tour</h1>", page, StringComparison.Ordinal);
        Assert.Contains("<li><img src=\"https://jeepangkor.com/login/images/s.jpg\" alt=\"Angkor Jeep Tour\" /></li>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("login/images/301224.jpg\" alt", page, StringComparison.Ordinal);   // booking slider skips FileImage
        Assert.Contains("/js/jquery.datetimepicker.js", page, StringComparison.Ordinal);
        Assert.DoesNotContain("e_tourprice", page, StringComparison.Ordinal);

        var before = factory.Enquiries.Saved.Count;
        var res = await client.PostAsync(new Uri(url, UriKind.Relative), Form(TokenRegex().Match(page).Groups[1].Value,
            ("Input.Title", "Mr."), ("Input.FullName", "Sok"), ("Input.Email", "sok@example.com"), ("Input.Country", "Cambodia"),
            ("Input.City", "Siem Reap"), ("Input.ArrivalDate", "20/01/2030"), ("Input.DepartureDate", "21/01/2030"),
            ("Input.Persons", "3"), ("e_tourname", "Free tour"), ("e_tourprice", "$0.00")));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/booking?id=38&tid=58&title=day-jeep-tours-in-siem-reap-angkor-jeep-tour.html", res.Headers.Location!.OriginalString);
        Assert.Equal(before + 1, factory.Enquiries.Saved.Count);
        var saved = factory.Enquiries.Saved.Last();
        Assert.Equal(EnquiryKind.Booking, saved.Kind);
        Assert.Equal("Angkor Jeep Tour", saved.TourName);
        Assert.Equal("$80.00", saved.TourPrice);
        Assert.Equal(38, saved.TourItemId);
    }

    [Theory]
    [InlineData("/booking")]
    [InlineData("/booking?id=999&tid=58")]
    [InlineData("/booking?id=38&tid=abc")]
    public async Task Booking_with_bad_ids_gives_404(string url)
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync(new Uri(url, UriKind.Relative))).StatusCode);
    }
}

public sealed class LowLimitSiteFactory : SiteFactory
{
    protected override int PostLimit => 2;
}

public class EnquiryRateLimitTests(LowLimitSiteFactory factory) : IClassFixture<LowLimitSiteFactory>
{
    [Fact]
    public async Task Third_post_in_the_window_gets_429_but_get_still_works()
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com"), AllowAutoRedirect = false });
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
            statuses.Add((await client.PostAsync(new Uri("/contact-us", UriKind.Relative), new StringContent(""))).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, statuses[1]);
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[2]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/contact-us", UriKind.Relative))).StatusCode);
    }
}
