using JeepAngkor.Core.Content;

namespace JeepAngkor.Core.Admin;

/// <summary>
/// One HTML block that a legacy admin page edited with the obout editor (Db_Home row + column).
/// The list below is the allowlist: table and column names never come from the request.
/// </summary>
public sealed record ContentBlock(string Key, string Heading, int HomeId, string Column, string LegacyPage);

public static class ContentBlocks
{
    // Heading = the legacy page's Label1 text. Note the legacy column choices are kept exactly
    // (for example VIDEO BODY edits DesLeft and VIDEO LEFT edits DesBody).
    public static readonly IReadOnlyList<ContentBlock> All =
    [
        new("home-body", "Update Home Body", 1, "DesBody", "Home_Body.aspx"),
        new("home-tripadvisor", "Update Right Tripadvisor", 1, "DesLeft", "Home_right1.aspx"),
        new("home-description", "Update Right Description", 1, "DesLeft1", "Home_right2.aspx"),
        new("footer-visitor", "Update Visitor", 1, "DesTop1", "Home_right3.aspx"),
        new("footer-get-touch", "Update Tuch", 1, "DesBody1", "Home_Tuch.aspx"),
        new("footer-contact", "Update footer Contact", 1, "DesFooter", "home_contact.aspx"),
        new("footer-award", "Update Award", 1, "DesFooter1", "Home_Award.aspx"),
        new("family-body", "Update Body", 2, "DesBody", "Family_Body.aspx"),
        new("family-right", "Update Right", 2, "DesLeft", "Family_right.aspx"),
        new("video-body", "Update Body", 3, "DesLeft", "Video_Body.aspx"),
        new("video-left", "Update Left", 3, "DesBody", "Video_left.aspx"),
        new("video-right", "Update Right", 3, "DesBody1", "Video_right.aspx"),
        new("contact-body", "Update Contact Body", 4, "DesBody", "Contact_Body.aspx"),
        new("contact-map", "Update Contact Left", 4, "DesBody1", "Contact_left.aspx"),
    ];

    static readonly HashSet<string> Columns = ["DesTop", "DesLeft", "DesBody", "DesFooter", "DesTop1", "DesLeft1", "DesBody1", "DesFooter1"];

    public static ContentBlock? Find(string? key) =>
        All.FirstOrDefault(b => string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase));

    public static bool IsAllowedColumn(string column) => Columns.Contains(column);

    public static string? Read(HomeRow row, string column)
    {
        ArgumentNullException.ThrowIfNull(row);
        return column switch
        {
            "DesTop" => row.DesTop,
            "DesLeft" => row.DesLeft,
            "DesBody" => row.DesBody,
            "DesFooter" => row.DesFooter,
            "DesTop1" => row.DesTop1,
            "DesLeft1" => row.DesLeft1,
            "DesBody1" => row.DesBody1,
            "DesFooter1" => row.DesFooter1,
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };
    }
}

/// <summary>Db_EmailAddress row 1 (Homecontact_show.aspx). The new site does not send mail with these values (S3 uses configuration).</summary>
public sealed record EmailSettings(
    string? EmailAddressPort, string? MailServer, string? Emailnumber, string? Emailssl,
    string? EmailCustomer, string? Emailinfo, string? EmailCustomers, bool HasPassword);

/// <summary>Db_Tourlist row as the package admin pages use it.</summary>
public sealed record PackageRow(
    int Id, int? TourId, string? Title, string? TourTitle, string? FileImage, string? TourPrice, string? Tourday,
    string? Tourdes, string? Tourdetail, string? Tourstart, string? Tourend, string? Tourterm, string? Tourinexclude);

/// <summary>Image columns of a package (tours_Update_photo.aspx): main photo and the 4 slider photos.</summary>
public enum PackageImage { Main, Start, End, Term, InExclude }

/// <summary>Image columns of the header (home_top.aspx).</summary>
public enum HeaderImage { Logo, Favicon }

/// <summary>Every write the legacy admin made, as parameterized statements on fixed tables and columns.</summary>
public interface IAdminContentRepository
{
    Task<HomeRow?> GetHomeAsync(int id, CancellationToken ct = default);
    Task SaveHomeColumnAsync(int id, string column, string? html, CancellationToken ct = default);

    Task<HeaderRow?> GetHeaderAsync(CancellationToken ct = default);
    Task SaveHeaderImageAsync(HeaderImage image, string fileName, CancellationToken ct = default);
    Task SaveHeaderContactAsync(string? email, string? phone, CancellationToken ct = default);

    Task<string?> GetTitleAsync(int id, CancellationToken ct = default);
    Task SaveTitleAsync(int id, string? title, CancellationToken ct = default);
    Task<string?> GetKeywordAsync(CancellationToken ct = default);
    Task SaveKeywordAsync(string? keywords, CancellationToken ct = default);
    Task<string?> GetDescriptionAsync(CancellationToken ct = default);
    Task SaveDescriptionAsync(string? description, CancellationToken ct = default);

    Task<EmailSettings?> GetEmailSettingsAsync(CancellationToken ct = default);
    /// <summary>The stored SMTP password (encrypted "dp1:..." or a legacy plain value). Only the mail sender reads it.</summary>
    Task<string?> GetEmailPasswordAsync(CancellationToken ct = default);
    /// <summary>A null <paramref name="password"/> keeps the stored one.</summary>
    Task SaveEmailSettingsAsync(EmailSettings settings, string? password, CancellationToken ct = default);

    Task<IReadOnlyList<SlideRow>> GetSlidesAsync(CancellationToken ct = default);
    Task<SlideRow?> GetSlideAsync(int id, CancellationToken ct = default);
    Task<int> AddSlideAsync(string fileImage, string? title, string? alt, CancellationToken ct = default);
    Task SaveSlideTextAsync(int id, string? title, string? alt, CancellationToken ct = default);
    Task SaveSlideImageAsync(int id, string fileImage, CancellationToken ct = default);
    Task DeleteSlideAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<PhotoRow>> GetPhotosAsync(CancellationToken ct = default);
    Task<PhotoRow?> GetPhotoAsync(int id, CancellationToken ct = default);
    Task<int> AddPhotoAsync(string fileImage, string? title, CancellationToken ct = default);
    Task SavePhotoImageAsync(int id, string fileImage, CancellationToken ct = default);
    Task DeletePhotoAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<TourCategoryRow>> GetToursAsync(CancellationToken ct = default);
    Task<TourCategoryRow?> GetTourAsync(int id, CancellationToken ct = default);
    Task<int> AddTourAsync(string title, CancellationToken ct = default);
    Task SaveTourAsync(int id, string title, string? tourdes, CancellationToken ct = default);
    Task SaveTourImageAsync(int id, string fileImage, CancellationToken ct = default);
    Task DeleteTourAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<PackageRow>> GetPackagesAsync(int tourId, CancellationToken ct = default);
    Task<PackageRow?> GetPackageAsync(int id, CancellationToken ct = default);
    Task<int> AddPackageAsync(PackageRow package, CancellationToken ct = default);
    Task SavePackageDetailAsync(int id, string? title, string? tourTitle, string? price, string? tourday, string? tourdes, string? tourdetail, CancellationToken ct = default);
    Task SavePackageImageAsync(int id, PackageImage image, string fileImage, CancellationToken ct = default);
    Task DeletePackageAsync(int id, CancellationToken ct = default);
}
