using JeepAngkor.Core.Html;
using JeepAngkor.Core.Layout;
using JeepAngkor.Core.Text;

namespace JeepAngkor.Core.Content;

/// <summary>A category card on the home page (Default.Display_tours).</summary>
/// <remarks>Legacy column use is odd but real: Db_Tour.tourshow holds the card image file, Db_Tour.tourdes the "From" price text.</remarks>
public sealed record HomeTourCard(int Id, string Title, string TitleUpper, string Slug, string ImageUrl, string PriceText);

public sealed record HomePage(string BrandName, string BodyHtml, string TripAdvisorHtml, string LeftHtml, IReadOnlyList<HomeTourCard> Tours);
public sealed record FamilyPage(string PageTitle, string BodyHtml, string TripAdvisorHtml, string LeftHtml);
public sealed record VideoPage(string PageTitle, string BodyHtml, string LeftVideoHtml, string RightVideoHtml);
public sealed record GalleryPhoto(string ImageUrl);
public sealed record ContactPage(string PageTitle, string BodyHtml, string MapHtml);
public sealed record GalleryPage(string PageTitle, string BrandName, IReadOnlyList<GalleryPhoto> Photos);

public interface IContentPageService
{
    Task<HomePage> GetHomeAsync(CancellationToken ct = default);
    Task<FamilyPage> GetFamilyAsync(CancellationToken ct = default);
    Task<VideoPage> GetVideoAsync(CancellationToken ct = default);
    Task<GalleryPage> GetGalleryAsync(CancellationToken ct = default);
    Task<ContactPage> GetContactAsync(CancellationToken ct = default);
}

/// <summary>Page_Init logic of Default, our-family, video and photo-gallery, without the string concatenation.</summary>
public sealed class ContentPageService(ISiteContentRepository repo, ISiteLayoutService layout, ICmsHtmlSanitizer html) : IContentPageService
{
    public async Task<HomePage> GetHomeAsync(CancellationToken ct = default)
    {
        var site = await layout.GetAsync(ct);
        var home = await repo.GetHomeAsync(LegacyRows.HomeMain, ct);
        var tours = await repo.GetTourCategoriesAsync(ct);
        return new HomePage(
            site.BrandName,
            html.Sanitize(home?.DesBody),
            html.Sanitize(home?.DesLeft),
            html.Sanitize(home?.DesLeft1),
            [.. tours.Select(t => new HomeTourCard(
                t.Id,
                t.Title ?? string.Empty,
                (t.Title ?? string.Empty).ToUpperInvariant(),   // VB UCase
                LegacySlug.ForMenu(t.Title),
                site.ImageUrl(t.Tourshow),
                t.Tourdes ?? string.Empty))]);
    }

    public async Task<FamilyPage> GetFamilyAsync(CancellationToken ct = default)
    {
        var site = await layout.GetAsync(ct);
        var main = await repo.GetHomeAsync(LegacyRows.HomeMain, ct);
        var family = await repo.GetHomeAsync(LegacyRows.HomeFamily, ct);
        return new FamilyPage(
            "Our Family - " + site.BrandName,
            html.Sanitize(family?.DesBody),
            html.Sanitize(main?.DesLeft),
            html.Sanitize(family?.DesLeft));
    }

    public async Task<VideoPage> GetVideoAsync(CancellationToken ct = default)
    {
        var site = await layout.GetAsync(ct);
        var video = await repo.GetHomeAsync(LegacyRows.HomeVideo, ct);
        return new VideoPage(
            "Video - " + site.BrandName,
            html.Sanitize(video?.DesLeft),
            html.Sanitize(video?.DesBody),
            html.Sanitize(video?.DesBody1));
    }

    public async Task<GalleryPage> GetGalleryAsync(CancellationToken ct = default)
    {
        var site = await layout.GetAsync(ct);
        var photos = await repo.GetPhotosAsync(ct);
        return new GalleryPage(
            "Photo Gallery - " + site.BrandName,
            site.BrandName,
            [.. photos.Select(p => new GalleryPhoto(site.ImageUrl(p.FileImage)))]);
    }

    public async Task<ContactPage> GetContactAsync(CancellationToken ct = default)
    {
        var site = await layout.GetAsync(ct);
        var contact = await repo.GetHomeAsync(LegacyRows.HomeContact, ct);
        return new ContactPage("Contact Us - " + site.BrandName, html.Sanitize(contact?.DesBody), html.Sanitize(contact?.DesBody1));
    }
}
