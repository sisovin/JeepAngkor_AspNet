using JeepAngkor.Core.Content;
using JeepAngkor.Core.Html;
using JeepAngkor.Core.Layout;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace JeepAngkor.UnitTests;

/// <summary>Row and column mapping of each legacy Page_Init (see docs/S1-report.md for the evidence).</summary>
public class ContentPageServiceTests
{
    static ContentPageService Create()
    {
        var repo = new FakeContentRepository();
        var sanitizer = new CmsHtmlSanitizer();
        var layout = new SiteLayoutService(repo, sanitizer, new MemoryCache(new MemoryCacheOptions()), Options.Create(new SiteOptions()));
        return new ContentPageService(repo, layout, sanitizer);
    }

    [Fact]
    public async Task Home_uses_Db_Home_1_and_tour_categories()
    {
        var p = await Create().GetHomeAsync();
        Assert.Equal("Jeep Angkor Siem Reap", p.BrandName);
        Assert.Equal("<p>body 1</p>", p.BodyHtml);          // DesBody
        Assert.Equal("<p>left 1</p>", p.TripAdvisorHtml);   // DesLeft
        Assert.Equal("<p>left1 1</p>", p.LeftHtml);         // DesLeft1
        var card = p.Tours[0];
        Assert.Equal("1 DAY TOURS", card.TitleUpper);        // UCase in the h3
        Assert.Equal("1-day-tours", card.Slug);
        Assert.Equal("https://jeepangkor.com/login/images/1-day-tour.jpg", card.ImageUrl); // from Tourshow
        Assert.Equal("$95", card.PriceText);                // from Tourdes
    }

    [Fact]
    public async Task Our_family_mixes_rows_1_and_2_like_the_legacy_page()
    {
        var p = await Create().GetFamilyAsync();
        Assert.Equal("Our Family - Jeep Angkor Siem Reap", p.PageTitle);
        Assert.Equal("<p>body 2</p>", p.BodyHtml);          // Db_Home 2 DesBody
        Assert.Equal("<p>left 1</p>", p.TripAdvisorHtml);   // Db_Home 1 DesLeft
        Assert.Equal("<p>left 2</p>", p.LeftHtml);          // Db_Home 2 DesLeft
    }

    [Fact]
    public async Task Video_uses_Db_Home_3()
    {
        var p = await Create().GetVideoAsync();
        Assert.Equal("Video - Jeep Angkor Siem Reap", p.PageTitle);
        Assert.Equal("<p>left 3</p>", p.BodyHtml);          // DesLeft
        Assert.Equal("<p>body 3</p>", p.LeftVideoHtml);     // DesBody
        Assert.Equal("<p>body1 3</p>", p.RightVideoHtml);   // DesBody1
    }

    [Fact]
    public async Task Gallery_lists_photos_in_id_order_with_brand_as_title()
    {
        var p = await Create().GetGalleryAsync();
        Assert.Equal("Photo Gallery - Jeep Angkor Siem Reap", p.PageTitle);
        Assert.Equal(["https://jeepangkor.com/login/images/g1.jpg", "https://jeepangkor.com/login/images/g2.jpg"], p.Photos.Select(x => x.ImageUrl));
        Assert.Equal("Jeep Angkor Siem Reap", p.BrandName);
    }
}
