using System.Net;

namespace JeepAngkor.IntegrationTests;

public class TourPagesTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    HttpClient Client() => factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com"), AllowAutoRedirect = false });

    async Task<string> Get(string url)
    {
        var res = await Client().GetAsync(new Uri(url, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Tour_page_renders_tour_aspx_markup()
    {
        var html = await Get("/tour?id=58&title=day-jeep-tours-in-siem-reap.html");
        Assert.Contains("<title>Day Jeep Tours in Siem Reap - Jeep Angkor Siem Reap</title>", html, StringComparison.Ordinal);
        Assert.Contains("<h1 align=\"center\">Day Jeep Tours in Siem Reap</h1>", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"t_box\"><a href=\"/tour-detail?id=38&amp;tid=58&amp;title=day-jeep-tours-in-siem-reap-angkor-jeep-tour.html\" title=\"Angkor Jeep Tour\"><img src=\"https://jeepangkor.com/login/images/301224.jpg\" class=\"img-responsive\" alt=\"Angkor Jeep Tour\" /></a>", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"t_price\"><span>From: $80.00</span></div>", html, StringComparison.Ordinal);
        Assert.Contains("<h3 style=\"text-transform:capitalize;\"><a href=", html, StringComparison.Ordinal);
        Assert.Contains("<h2>Related Tours</h2>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(1)</script>", html, StringComparison.Ordinal);
        Assert.Contains("id=\"amazingslider-1\"", html, StringComparison.Ordinal);   // uses the master layout (slideshow)
    }

    [Fact]
    public async Task Tour_detail_renders_its_own_shell()
    {
        var html = await Get("/tour-detail?id=38&tid=58&title=day-jeep-tours-in-siem-reap-angkor-jeep-tour.html");
        Assert.Contains("<title>Angkor Jeep Tour - Day Jeep Tours in Siem Reap</title>", html, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"index, follow\" />", html, StringComparison.Ordinal);
        Assert.Contains("<li><a href=\"/tour?id=58&amp;title=day-jeep-tours-in-siem-reap.html\" title=\"Day Jeep Tours in Siem Reap\">Day Jeep Tours in Siem Reap</a></li>", html, StringComparison.Ordinal);
        Assert.Contains("<li><img src=\"https://jeepangkor.com/login/images/s.jpg\" alt=\"Angkor Jeep Tour\" /></li>", html, StringComparison.Ordinal);
        Assert.Contains("<a class=\"btnorange\" href=\"/booking?id=38&amp;tid=58&amp;title=day-jeep-tours-in-siem-reap-angkor-jeep-tour.html\" title=\"Book - Angkor Jeep Tour - Day Jeep Tours in Siem Reap\">Book Now</a>", html, StringComparison.Ordinal);
        Assert.Contains("<p>Itinerary 38</p>", html, StringComparison.Ordinal);
        Assert.Contains("/slidetour/initslider-1.js", html, StringComparison.Ordinal);
        Assert.Contains("<footer class=\"footer_wrapper\">", html, StringComparison.Ordinal);
        Assert.DoesNotContain("amazingslider-mobile", html, StringComparison.Ordinal);    // no master slideshow
        Assert.DoesNotContain("sharethis", html, StringComparison.OrdinalIgnoreCase);       // D7
    }

    [Theory]
    [InlineData("/tour")]
    [InlineData("/tour?id=abc")]
    [InlineData("/tour?id=999")]
    [InlineData("/tour-detail?id=38")]
    [InlineData("/tour-detail?id=999&tid=58")]
    [InlineData("/tour-detail?id=38&tid=x")]
    public async Task Missing_bad_or_unknown_ids_give_404(string url)
    {
        var res = await Client().GetAsync(new Uri(url, UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
