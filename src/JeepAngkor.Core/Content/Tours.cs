using System.Globalization;
using JeepAngkor.Core.Html;
using JeepAngkor.Core.Layout;
using JeepAngkor.Core.Text;

namespace JeepAngkor.Core.Content;

/// <summary>Db_Tourlist row. Legacy column use is odd but real: Tourstart, Tourend, Tourterm and Tourinexclude hold
/// image file names for the tour-detail slider, Tourday holds the "tour code" line, TourTitle the category name.</summary>
public sealed record TourItemRow(
    int Id, int? TourId, string? Title, string? TourTitle, string? FileImage, string? TourPrice, string? Tourday,
    string? Tourdes, string? Tourdetail, string? Tourstart, string? Tourend, string? Tourterm, string? Tourinexclude);

public interface ITourRepository
{
    Task<TourCategoryRow?> GetTourCategoryAsync(int id, CancellationToken ct = default);
    Task<TourItemRow?> GetTourItemAsync(int id, CancellationToken ct = default);
    /// <summary>Db_Tourlist_SelectID: items of one category, random order.</summary>
    Task<IReadOnlyList<TourItemRow>> GetTourItemsByCategoryAsync(int tourId, CancellationToken ct = default);
    /// <summary>Db_Tourlist_SelectAll: <paramref name="count"/> random items.</summary>
    Task<IReadOnlyList<TourItemRow>> GetRandomTourItemsAsync(int count, CancellationToken ct = default);
}

/// <summary>A t_box card (tour.aspx list, and "Related Tours" on tour and tour-detail).</summary>
public sealed record TourCard(
    string DetailUrl, string Title, string ImageUrl, string PriceText, string TourTitle, string TourDay, string DescriptionHtml);

public sealed record TourPage(string PageTitle, string Name, IReadOnlyList<TourCard> Tours, IReadOnlyList<TourCard> Related);

public sealed record TourDetailPage(
    string PageTitle, string Name, string CategoryTitle, string CategoryUrl, IReadOnlyList<string> PhotoUrls,
    string TourCode, string DescriptionHtml, string PriceText, string BookingUrl, string BookingTitle, string DetailHtml,
    IReadOnlyList<TourCard> Related);

/// <summary>booking.aspx: like tour-detail, but the slider starts at Tourstart (no FileImage) and there is no itinerary.</summary>
public sealed record BookingPage(
    string PageTitle, string Name, string CategoryTitle, string CategoryUrl, IReadOnlyList<string> PhotoUrls,
    string TourCode, string DescriptionHtml, string PriceText, IReadOnlyList<TourCard> Related, Enquiries.TourRef Tour);

public interface ITourPageService
{
    /// <summary>booking.aspx (id = Db_Tourlist.ID, tid = Db_Tour.ID). Null when either does not exist.</summary>
    Task<BookingPage?> GetBookingAsync(int id, int tid, CancellationToken ct = default);

    /// <summary>tour.aspx. Null when the category does not exist.</summary>
    Task<TourPage?> GetTourAsync(int id, CancellationToken ct = default);
    /// <summary>tour-detail.aspx (id = Db_Tourlist.ID, tid = Db_Tour.ID). Null when either does not exist.</summary>
    Task<TourDetailPage?> GetTourDetailAsync(int id, int tid, CancellationToken ct = default);
}

public sealed class TourPageService(ITourRepository repo, ISiteLayoutService layout, ICmsHtmlSanitizer html) : ITourPageService
{
    const int RelatedCount = 3;

    public async Task<TourPage?> GetTourAsync(int id, CancellationToken ct = default)
    {
        var category = await repo.GetTourCategoryAsync(id, ct);
        if (category is null) return null;
        var site = await layout.GetAsync(ct);
        var items = await repo.GetTourItemsByCategoryAsync(id, ct);
        var categoryTitle = category.Title ?? string.Empty;
        // tour.aspx list: tid and the first half of the slug come from the page's category, not from the row.
        var cards = items.Select(i => Card(site, i, category.Id, categoryTitle)).ToList();
        return new TourPage($"{categoryTitle} - {site.BrandName}", categoryTitle, cards, await RelatedAsync(site, ct));
    }

    public async Task<TourDetailPage?> GetTourDetailAsync(int id, int tid, CancellationToken ct = default)
    {
        var item = await repo.GetTourItemAsync(id, ct);
        var category = await repo.GetTourCategoryAsync(tid, ct);
        if (item is null || category is null) return null;
        var site = await layout.GetAsync(ct);
        var name = item.Title ?? string.Empty;
        var categoryTitle = category.Title ?? string.Empty;
        var slug = $"{LegacySlug.ForPackage(categoryTitle)}-{LegacySlug.ForPackage(name)}";
        var c = CultureInfo.InvariantCulture;
        return new TourDetailPage(
            PageTitle: $"{name} - {categoryTitle}",
            Name: name,
            CategoryTitle: categoryTitle,
            CategoryUrl: string.Create(c, $"/tour?id={category.Id}&title={LegacySlug.ForPackage(categoryTitle)}.html"),
            PhotoUrls: [.. new[] { item.FileImage, item.Tourstart, item.Tourend, item.Tourterm, item.Tourinexclude }.Select(site.ImageUrl)],
            TourCode: item.Tourday ?? string.Empty,
            DescriptionHtml: html.Sanitize(item.Tourdes),
            PriceText: item.TourPrice ?? string.Empty,
            BookingUrl: string.Create(c, $"/booking?id={item.Id}&tid={category.Id}&title={slug}.html"),
            BookingTitle: $"Book - {name} - {categoryTitle}",
            DetailHtml: html.Sanitize(item.Tourdetail),
            Related: await RelatedAsync(site, ct));
    }

    public async Task<BookingPage?> GetBookingAsync(int id, int tid, CancellationToken ct = default)
    {
        var item = await repo.GetTourItemAsync(id, ct);
        var category = await repo.GetTourCategoryAsync(tid, ct);
        if (item is null || category is null) return null;
        var site = await layout.GetAsync(ct);
        var name = item.Title ?? string.Empty;
        var categoryTitle = category.Title ?? string.Empty;
        return new BookingPage(
            PageTitle: $"{name} - {categoryTitle}",
            Name: name,
            CategoryTitle: categoryTitle,
            CategoryUrl: string.Create(CultureInfo.InvariantCulture, $"/tour?id={category.Id}&title={LegacySlug.ForPackage(categoryTitle)}.html"),
            PhotoUrls: [.. new[] { item.Tourstart, item.Tourend, item.Tourterm, item.Tourinexclude }.Select(site.ImageUrl)],
            TourCode: item.Tourday ?? string.Empty,
            DescriptionHtml: html.Sanitize(item.Tourdes),
            PriceText: item.TourPrice ?? string.Empty,
            Related: await RelatedAsync(site, ct),
            // D3: name and price come from the database, not from the legacy hidden fields.
            Tour: new Enquiries.TourRef(item.Id, category.Id, name, item.TourPrice ?? string.Empty));
    }

    async Task<IReadOnlyList<TourCard>> RelatedAsync(SiteLayoutModel site, CancellationToken ct)
    {
        // Related cards use the row's own tour_id and TourTitle.
        var related = await repo.GetRandomTourItemsAsync(RelatedCount, ct);
        return [.. related.Select(i => Card(site, i, i.TourId ?? 0, i.TourTitle ?? string.Empty))];
    }

    TourCard Card(SiteLayoutModel site, TourItemRow i, int tid, string categoryTitle)
    {
        var title = i.Title ?? string.Empty;
        var url = string.Create(CultureInfo.InvariantCulture,
            $"/tour-detail?id={i.Id}&tid={tid}&title={LegacySlug.ForPackage(categoryTitle)}-{LegacySlug.ForPackage(title)}.html");
        return new TourCard(url, title, site.ImageUrl(i.FileImage), i.TourPrice ?? string.Empty,
            i.TourTitle ?? string.Empty, i.Tourday ?? string.Empty, html.Sanitize(i.Tourdes));
    }
}
