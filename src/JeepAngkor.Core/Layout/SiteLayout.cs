using JeepAngkor.Core.Content;
using JeepAngkor.Core.Html;
using JeepAngkor.Core.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace JeepAngkor.Core.Layout;

public sealed class SiteOptions
{
    public const string Section = "Site";

    /// <summary>
    /// Overrides Tbl_Title row 3 (the legacy image base, "https://jeepangkor.com/login") without changing data,
    /// so development and new hosts serve their own copy of login/images. Empty = use the database value.
    /// </summary>
    public string? ImageBaseUrl { get; set; }

    /// <summary>How long the site-wide layout data stays cached. Admin saves invalidate it immediately.</summary>
    public TimeSpan LayoutCacheDuration { get; set; } = TimeSpan.FromMinutes(5);
}

public sealed record MenuItem(int Id, string Title, string Slug);
public sealed record Slide(string ImageUrl, string Title, string Alt);

/// <summary>Everything MasterPage.Page_Init loaded, prepared for the Razor layout. Same for every visitor.</summary>
public sealed record SiteLayoutModel
{
    public required string DefaultPageTitle { get; init; }     // Tbl_Title 1
    public required string BrandName { get; init; }            // Tbl_Title 2
    public required string ImageBase { get; init; }            // Tbl_Title 3 or SiteOptions.ImageBaseUrl
    public required string Keywords { get; init; }             // Db_Keyword 1
    public required string Description { get; init; }          // Db_Description 1
    public required string LogoUrl { get; init; }
    public required string FaviconUrl { get; init; }
    public required string Phone { get; init; }
    public required string PhoneDial { get; init; }
    public required string Email { get; init; }
    public required string VisitorHtml { get; init; }          // Db_Home 1 DesTop1, sanitized
    public required string SocialHtml { get; init; }           // Db_Home 1 DesBody1
    public required string FooterHtml { get; init; }           // Db_Home 1 DesFooter
    public required string AwardHtml { get; init; }            // Db_Home 1 DesFooter1
    public required IReadOnlyList<Slide> Slides { get; init; }
    public required IReadOnlyList<MenuItem> TourMenu { get; init; }

    public string ImageUrl(string? file) => ImageBase + "/images/" + file;
    public string Copyright(int year) => $"Copyright © {year} {BrandName}, All Rights Reserved.";
}

public interface ISiteLayoutService
{
    Task<SiteLayoutModel> GetAsync(CancellationToken ct = default);
    void Invalidate();
}

public sealed class SiteLayoutService(
    ISiteContentRepository repo,
    ICmsHtmlSanitizer sanitizer,
    IMemoryCache cache,
    IOptions<SiteOptions> options) : ISiteLayoutService
{
    const string CacheKey = "site-layout";

    public async Task<SiteLayoutModel> GetAsync(CancellationToken ct = default) =>
        (await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = options.Value.LayoutCacheDuration;
            return await BuildAsync(ct);
        }))!;

    public void Invalidate() => cache.Remove(CacheKey);

    async Task<SiteLayoutModel> BuildAsync(CancellationToken ct)
    {
        var site = await repo.GetTitleAsync(LegacyRows.TitleSite, ct);
        var brand = await repo.GetTitleAsync(LegacyRows.TitleBrand, ct);
        var imageRow = await repo.GetTitleAsync(LegacyRows.TitleImageBase, ct);
        var header = await repo.GetHeaderAsync(LegacyRows.HeaderMain, ct);
        var home = await repo.GetHomeAsync(LegacyRows.HomeMain, ct);
        var slides = await repo.GetSlidesAsync(ct);
        var tours = await repo.GetTourCategoriesAsync(ct);

        var imageBase = !string.IsNullOrEmpty(options.Value.ImageBaseUrl)
            ? options.Value.ImageBaseUrl.TrimEnd('/')
            : imageRow?.Title ?? string.Empty;
        string Img(string? f) => imageBase + "/images/" + f;
        var phone = header?.DesTop2 ?? string.Empty;

        return new SiteLayoutModel
        {
            DefaultPageTitle = site?.Title ?? string.Empty,
            BrandName = brand?.Title ?? string.Empty,
            ImageBase = imageBase,
            Keywords = await repo.GetKeywordAsync(LegacyRows.KeywordHome, ct) ?? string.Empty,
            Description = await repo.GetDescriptionAsync(LegacyRows.DescriptionHome, ct) ?? string.Empty,
            LogoUrl = Img(header?.DesTop),
            FaviconUrl = Img(header?.DesTop1),
            Phone = phone,
            PhoneDial = PhoneDial(phone),
            Email = header?.DesTop4 ?? string.Empty,
            VisitorHtml = sanitizer.Sanitize(home?.DesTop1),
            SocialHtml = sanitizer.Sanitize(home?.DesBody1),
            FooterHtml = sanitizer.Sanitize(home?.DesFooter),
            AwardHtml = sanitizer.Sanitize(home?.DesFooter1),
            Slides = [.. slides.Select(s => new Slide(Img(s.FileImage), s.Title ?? string.Empty, s.Alt ?? string.Empty))],
            TourMenu = [.. tours.Select(t => new MenuItem(t.Id, t.Title ?? string.Empty, LegacySlug.ForMenu(t.Title)))],
        };
    }

    /// <summary>Legacy: <c>DesTop2.Replace(" ", "").Replace("+", "")</c> for the tel: link.</summary>
    public static string PhoneDial(string? phone) =>
        (phone ?? string.Empty).Replace(" ", "", StringComparison.Ordinal).Replace("+", "", StringComparison.Ordinal);
}
