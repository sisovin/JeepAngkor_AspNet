using System.Net;

namespace JeepAngkor.IntegrationTests;

public class ContentPagesTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    HttpClient Client() => factory.CreateClient(new() { BaseAddress = new Uri("https://jeepangkor.com"), AllowAutoRedirect = false });

    async Task<string> Get(string url)
    {
        var res = await Client().GetAsync(new Uri(url, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Home_renders_Default_aspx_markup()
    {
        var html = await Get("/");
        Assert.Contains("<title>Jeep Angkor - Site title</title>", html, StringComparison.Ordinal);
        Assert.Contains("<h1>Welcome to Jeep Angkor Siem Reap</h1>", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"tour_box\"><a href=\"/tour?id=5&amp;title=1-day-tours.html\" title=\"1 Day Tours\"><img src=\"https://jeepangkor.com/login/images/1-day-tour.jpg\" alt=\"1 Day Tours\" class=\"img-responsive\" />", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"tour_price\"><span>From $95</span></div>", html, StringComparison.Ordinal);
        Assert.Contains(">1 DAY TOURS</a></h3>", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"tripadvisor_widget\">", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Our_family_video_and_gallery_render()
    {
        var family = await Get("/our-family");
        Assert.Contains("<title>Our Family - Jeep Angkor Siem Reap</title>", family, StringComparison.Ordinal);
        Assert.Contains("<p>body 2</p>", family, StringComparison.Ordinal);

        var video = await Get("/video");
        Assert.Contains("<h1 align=\"center\">Travel Videos</h1>", video, StringComparison.Ordinal);
        Assert.Contains("<p>body1 3</p>", video, StringComparison.Ordinal);

        var gallery = await Get("/photo-gallery");
        Assert.Contains("<a class=\"vlightbox1\" href=\"https://jeepangkor.com/login/images/g1.jpg\" title=\"Jeep Angkor Siem Reap\"><img class=\"img-responsive\" src=\"https://jeepangkor.com/login/images/g1.jpg\" alt=\"Jeep Angkor Siem Reap\" /></a>", gallery, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/Default.aspx", "/")]
    [InlineData("/our-family.aspx", "/our-family")]
    [InlineData("/VIDEO.ASPX", "/video")]                                   // IIS ignored case
    [InlineData("/photo-gallery.aspx", "/photo-gallery")]
    [InlineData("/tour.aspx?id=58&title=1-day-tours.html", "/tour?id=58&title=1-day-tours.html")]
    [InlineData("/tour-detail.aspx?id=38&tid=58&title=a-b.html", "/tour-detail?id=38&tid=58&title=a-b.html")]
    public async Task Old_aspx_urls_301_to_new_urls_with_query(string from, string to)
    {
        var res = await Client().GetAsync(new Uri(from, UriKind.Relative));
        Assert.Equal(HttpStatusCode.MovedPermanently, res.StatusCode);
        Assert.Equal(to, res.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Post_to_old_url_is_not_redirected()
    {
        var res = await Client().PostAsync(new Uri("/contact-us.aspx", UriKind.Relative), new StringContent(""));
        Assert.NotEqual(HttpStatusCode.MovedPermanently, res.StatusCode);
    }
}
