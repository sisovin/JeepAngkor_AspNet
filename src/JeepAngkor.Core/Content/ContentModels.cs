namespace JeepAngkor.Core.Content;

// Rows of the legacy tables, with the legacy column names. Every text column is nullable
// in the source database, so every string here is nullable too.

/// <summary>Tbl_Title. Row 1 = site page title, 2 = brand name, 3 = image base URL.</summary>
public sealed record TitleRow(int Id, string? Title);

/// <summary>Db_Header. DesTop = logo file, DesTop1 = favicon file, DesTop2 = phone, DesTop4 = e-mail.</summary>
public sealed record HeaderRow(int Id, string? DesTop, string? DesTop1, string? DesTop2, string? DesTop3, string? DesTop4, string? DesTop5);

/// <summary>Db_Home: admin-edited HTML blocks. Row 1 = home + footer, 2 = Our Family, 3 = Video, 4 = Contact.</summary>
public sealed record HomeRow(int Id, string? DesTop, string? DesLeft, string? DesBody, string? DesFooter,
    string? DesTop1, string? DesLeft1, string? DesBody1, string? DesFooter1);

/// <summary>Db_slideshow.</summary>
public sealed record SlideRow(int Id, string? FileImage, string? Title, string? Alt);

/// <summary>Db_Tour: a tour category ("Jeep package" menu entry).</summary>
public sealed record TourCategoryRow(int Id, string? Title, string? TourTitle, string? Tourdes, string? Tourshow, string? ShowHome, string? ShowNumber);

/// <summary>Db_Photo: photo gallery image (Title is not shown by the legacy page).</summary>
public sealed record PhotoRow(int Id, string? FileImage, string? Title);

/// <summary>Well-known row ids used by the legacy code (Db_Title.GetTitle(n), Db_Home.GetHomeOne(n)).</summary>
public static class LegacyRows
{
    public const int TitleSite = 1;
    public const int TitleBrand = 2;
    public const int TitleImageBase = 3;
    public const int HeaderMain = 1;
    public const int KeywordHome = 1;
    public const int DescriptionHome = 1;
    public const int HomeMain = 1;
    public const int HomeFamily = 2;
    public const int HomeVideo = 3;
    public const int HomeContact = 4;
}

public interface ISiteContentRepository
{
    Task<TitleRow?> GetTitleAsync(int id, CancellationToken ct = default);
    Task<string?> GetKeywordAsync(int id, CancellationToken ct = default);
    Task<string?> GetDescriptionAsync(int id, CancellationToken ct = default);
    Task<HeaderRow?> GetHeaderAsync(int id, CancellationToken ct = default);
    Task<HomeRow?> GetHomeAsync(int id, CancellationToken ct = default);
    /// <summary>Db_slideshow_SelectAll: every row, no ORDER BY in the legacy query; we order by ID (Access returns key order).</summary>
    Task<IReadOnlyList<SlideRow>> GetSlidesAsync(CancellationToken ct = default);
    /// <summary>Db_tour_SelectAll: every category, key order.</summary>
    Task<IReadOnlyList<TourCategoryRow>> GetTourCategoriesAsync(CancellationToken ct = default);
    /// <summary>Db_Photo_SelectAll: ORDER BY ID.</summary>
    Task<IReadOnlyList<PhotoRow>> GetPhotosAsync(CancellationToken ct = default);
    Task<bool> CanConnectAsync(CancellationToken ct = default);
}
