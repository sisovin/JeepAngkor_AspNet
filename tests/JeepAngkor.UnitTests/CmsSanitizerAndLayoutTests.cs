using JeepAngkor.Core.Content;
using JeepAngkor.Core.Html;
using JeepAngkor.Core.Layout;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace JeepAngkor.UnitTests;

public class CmsSanitizerTests
{
    readonly CmsHtmlSanitizer _s = new();

    [Fact]
    public void Keeps_youtube_and_google_maps_iframes()
    {
        var yt = _s.Sanitize("<iframe width=\"100%\" height=\"500\" src=\"https://www.youtube.com/embed/AqTUvIbcP9w\" allowfullscreen></iframe>");
        var map = _s.Sanitize("<iframe src=\"https://www.google.com/maps/embed?pb=x\" style=\"border:0\"></iframe>");
        Assert.Contains("youtube.com/embed/AqTUvIbcP9w", yt, StringComparison.Ordinal);
        Assert.Contains("google.com/maps/embed", map, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_tripadvisor_widget_scripts()
    {
        var html = "<div id=\"TA_selfserveprop717\" class=\"TA_selfserveprop\"></div>" +
                   "<script async src=\"https://www.jscache.com/wejs?wtype=selfserveprop&amp;uniq=717\"></script>";
        Assert.Contains("www.jscache.com/wejs", _s.Sanitize(html), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<script src=\"https://evil.example/x.js\"></script>")]
    [InlineData("<iframe src=\"https://evil.example/\"></iframe>")]
    [InlineData("<script src=\"http://www.jscache.com/wejs\"></script>")] // https only
    public void Removes_scripts_and_frames_from_other_hosts(string html) =>
        Assert.DoesNotContain("<script", _s.Sanitize(html).Replace("<iframe", "<script", StringComparison.Ordinal), StringComparison.Ordinal);

    [Fact]
    public void Removes_event_handlers_and_javascript_urls()
    {
        var clean = _s.Sanitize("<img src=\"x.jpg\" onerror=\"alert(1)\"><a href=\"javascript:alert(1)\">x</a>");
        Assert.DoesNotContain("onerror", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("javascript:", clean, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_tel_and_mailto_links_and_inline_style()
    {
        var clean = _s.Sanitize("<a style=\"font-weight:bold\" href=\"mailto:a@b.c\">m</a><a href=\"tel:85512\">t</a>");
        Assert.Contains("mailto:a@b.c", clean, StringComparison.Ordinal);
        Assert.Contains("tel:85512", clean, StringComparison.Ordinal);
        Assert.Contains("font-weight", clean, StringComparison.Ordinal);
    }
}

public class SiteLayoutServiceTests
{
    internal static FakeContentRepository SampleRepo() => new();

    static SiteLayoutService Create(FakeContentRepository repo, string? imageBase = null) =>
        new(repo, new CmsHtmlSanitizer(), new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new SiteOptions { ImageBaseUrl = imageBase }));

    [Fact]
    public async Task Builds_master_page_values_like_the_legacy_code()
    {
        var m = await Create(SampleRepo()).GetAsync();
        Assert.Equal("Jeep Angkor - Site title", m.DefaultPageTitle);
        Assert.Equal("https://jeepangkor.com/login/images/logo.jpg", m.LogoUrl);
        Assert.Equal("https://jeepangkor.com/login/images/fav.jpg", m.FaviconUrl);
        Assert.Equal("85511915555", m.PhoneDial);
        Assert.Equal("Copyright © 2026 Jeep Angkor Siem Reap, All Rights Reserved.", m.Copyright(2026));
        Assert.Equal(["1-day-tours", "bike-adventure"], m.TourMenu.Select(t => t.Slug));
        Assert.Equal(2, m.Slides.Count);
        Assert.DoesNotContain("<script>", m.FooterHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Image_base_override_does_not_need_a_data_change()
    {
        var m = await Create(SampleRepo(), "/login/").GetAsync();
        Assert.Equal("/login/images/logo.jpg", m.LogoUrl);
    }

    [Fact]
    public async Task Layout_is_cached_until_invalidated()
    {
        var repo = SampleRepo();
        var svc = Create(repo);
        await svc.GetAsync();
        await svc.GetAsync();
        Assert.Equal(1, repo.HeaderReads);
        svc.Invalidate();
        await svc.GetAsync();
        Assert.Equal(2, repo.HeaderReads);
    }
}

/// <summary>In-memory stand-in for the legacy rows (values shaped like the real Access data).</summary>
public sealed class FakeContentRepository : ISiteContentRepository
{
    public int HeaderReads { get; private set; }

    public Task<TitleRow?> GetTitleAsync(int id, CancellationToken ct = default) => Task.FromResult<TitleRow?>(id switch
    {
        1 => new TitleRow(1, "Jeep Angkor - Site title"),
        2 => new TitleRow(2, "Jeep Angkor Siem Reap"),
        3 => new TitleRow(3, "https://jeepangkor.com/login"),
        _ => null,
    });

    public Task<string?> GetKeywordAsync(int id, CancellationToken ct = default) => Task.FromResult<string?>("jeep, angkor");
    public Task<string?> GetDescriptionAsync(int id, CancellationToken ct = default) => Task.FromResult<string?>("Jeep tours in Siem Reap");

    public Task<HeaderRow?> GetHeaderAsync(int id, CancellationToken ct = default)
    {
        HeaderReads++;
        return Task.FromResult<HeaderRow?>(new HeaderRow(1, "logo.jpg", "fav.jpg", "+855 11 91 5555", null, "info@example.com", null));
    }

    public Task<HomeRow?> GetHomeAsync(int id, CancellationToken ct = default) => Task.FromResult<HomeRow?>(
        new HomeRow(id, "-", $"<p>left {id}</p>", $"<p>body {id}</p>", "<p>Address</p><script>alert(1)</script>",
            "<p>visitors</p>", $"<p>left1 {id}</p>", $"<p>body1 {id}</p>", "<p>award</p>"));

    public Task<IReadOnlyList<SlideRow>> GetSlidesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SlideRow>>(
        [new SlideRow(1, "s1.jpg", "Slide 1", "alt 1"), new SlideRow(2, "s2.jpg", "Slide 2", null)]);

    // Legacy column use: Tourdes = "From" price text, Tourshow = card image file.
    public Task<IReadOnlyList<TourCategoryRow>> GetTourCategoriesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TourCategoryRow>>(
        [new TourCategoryRow(5, "1 Day Tours", null, "$95", "1-day-tour.jpg", null, null),
         new TourCategoryRow(6, "Bike Adventure", null, "$45", "bike-tours.jpg", null, null)]);

    public Task<IReadOnlyList<PhotoRow>> GetPhotosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PhotoRow>>(
        [new PhotoRow(1, "g1.jpg", "ignored"), new PhotoRow(2, "g2.jpg", null)]);

    public Task<bool> CanConnectAsync(CancellationToken ct = default) => Task.FromResult(true);
}
