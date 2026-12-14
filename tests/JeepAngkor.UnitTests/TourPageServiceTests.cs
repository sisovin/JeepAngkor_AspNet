using JeepAngkor.Core.Content;
using JeepAngkor.Core.Html;
using JeepAngkor.Core.Layout;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace JeepAngkor.UnitTests;

/// <summary>URL, title and column rules of tour.aspx and tour-detail.aspx (see docs/S2-report.md).</summary>
public class TourPageServiceTests
{
    static TourPageService Create()
    {
        var sanitizer = new CmsHtmlSanitizer();
        var layout = new SiteLayoutService(new FakeContentRepository(), sanitizer, new MemoryCache(new MemoryCacheOptions()), Options.Create(new SiteOptions()));
        return new TourPageService(new FakeTourRepository(), layout, sanitizer);
    }

    [Fact]
    public async Task Tour_page_lists_category_items_with_legacy_links()
    {
        var p = (await Create().GetTourAsync(58))!;
        Assert.Equal("Day Jeep Tours in Siem Reap - Jeep Angkor Siem Reap", p.PageTitle);
        Assert.Equal(2, p.Tours.Count);
        var c = p.Tours[1];
        // "&" becomes "-", then "--" is removed: "floating-village-&-sunset" → "floating-village---sunset" → "floating-village-sunset"
        Assert.Equal("/tour-detail?id=41&tid=58&title=day-jeep-tours-in-siem-reap-floating-village-sunset-boat.html", c.DetailUrl);
        Assert.Equal("https://jeepangkor.com/login/images/f.jpg", c.ImageUrl);
        Assert.Equal("$80-120$", c.PriceText);
        Assert.Equal("5 hours", c.TourDay);
    }

    [Fact]
    public async Task Tour_description_is_sanitized()
    {
        var p = (await Create().GetTourAsync(58))!;
        Assert.Equal("<ul><li>Angkor Wat</li></ul>", p.Tours[0].DescriptionHtml);
    }

    [Fact]
    public async Task Related_cards_use_each_rows_own_category()
    {
        var p = (await Create().GetTourAsync(58))!;
        Assert.Equal(3, p.Related.Count);
        Assert.Equal("/tour-detail?id=43&tid=59&title=jeep-rental-rent-a-vintage-jeep.html", p.Related[0].DetailUrl);
    }

    [Fact]
    public async Task Unknown_category_returns_null()
    {
        Assert.Null(await Create().GetTourAsync(999));
    }

    [Fact]
    public async Task Detail_page_maps_legacy_columns()
    {
        var d = (await Create().GetTourDetailAsync(38, 58))!;
        Assert.Equal("Angkor Jeep Tour - Day Jeep Tours in Siem Reap", d.PageTitle);   // item - category (no brand)
        Assert.Equal("/tour?id=58&title=day-jeep-tours-in-siem-reap.html", d.CategoryUrl);
        Assert.Equal(
            ["301224.jpg", "s.jpg", "e.jpg", "t.jpg", "i.jpg"],
            d.PhotoUrls.Select(u => u.Replace("https://jeepangkor.com/login/images/", "", StringComparison.Ordinal)));
        Assert.Equal("9 hours from $80", d.TourCode);
        Assert.Equal("$80.00", d.PriceText);
        Assert.Equal("/booking?id=38&tid=58&title=day-jeep-tours-in-siem-reap-angkor-jeep-tour.html", d.BookingUrl);
        Assert.Equal("Book - Angkor Jeep Tour - Day Jeep Tours in Siem Reap", d.BookingTitle);
        Assert.Equal("<p>Itinerary 38</p>", d.DetailHtml);
    }

    [Theory]
    [InlineData(999, 58)]
    [InlineData(38, 999)]
    public async Task Detail_with_unknown_item_or_category_returns_null(int id, int tid)
    {
        Assert.Null(await Create().GetTourDetailAsync(id, tid));
    }
}
