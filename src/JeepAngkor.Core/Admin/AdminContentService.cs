using JeepAngkor.Core.Content;
using JeepAngkor.Core.Layout;
using Microsoft.Extensions.Logging;

namespace JeepAngkor.Core.Admin;

/// <summary>An uploaded file as the service sees it (the web layer maps IFormFile to this).</summary>
public sealed record UploadedFile(string? FileName, long Length, Func<Stream> Open);

/// <summary>Configuration section "Uploads".</summary>
public sealed class UploadOptions
{
    public const string Section = "Uploads";
    /// <summary>Folder for admin images. Empty = {web root}/login/images (where the legacy site kept them).</summary>
    public string ImagesPath { get; set; } = "";
    public long MaxImageBytes { get; set; } = 5 * 1024 * 1024;
}

public sealed record UploadResult(string? FileName, string? Error)
{
    public bool Ok => FileName is not null;
}

/// <summary>
/// Saves validated images under generated names in a folder that the site only serves as static files
/// (images are never executed). Files are created with CreateNew, so an existing file is never overwritten.
/// </summary>
public sealed class ImageStore(string directory, long maxBytes)
{
    public string Directory { get; } = directory;

    public async Task<UploadResult> SaveAsync(UploadedFile? file, CancellationToken ct = default)
    {
        if (file is null || file.Length <= 0)
        {
            return new(null, ImageUploadRules.NoFile);
        }
        await using var input = file.Open();
        var head = new byte[8];
        var read = await input.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        var (ext, error) = ImageUploadRules.Check(file.FileName, file.Length, head.AsSpan(0, read), maxBytes);
        if (error is not null)
        {
            return new(null, error);
        }

        System.IO.Directory.CreateDirectory(Directory);
        var name = ImageUploadRules.GenerateName(file.FileName, ext!);
        var path = Path.Combine(Directory, name);
        await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await output.WriteAsync(head.AsMemory(0, read), ct);
            await input.CopyToAsync(output, ct);
            if (output.Length > maxBytes)
            {
                // The declared length was wrong: do not keep the file.
                output.Close();
                File.Delete(path);
                return new(null, ImageUploadRules.TooLarge(maxBytes));
            }
        }
        return new(name, null);
    }
}

/// <summary>
/// D5: the admin pages of the legacy menu. Every write is followed by a cache refresh so the public pages show
/// the change at once (legacy had no cache). HTML is stored as typed (as legacy) and sanitized when shown.
/// </summary>
public sealed partial class AdminContentService(
    IAdminContentRepository repo,
    ImageStore images,
    ISiteLayoutService layout,
    ILogger<AdminContentService> logger)
{
    public const string Saved = "Your update is successfull";          // legacy spelling
    public const string SavedImage = "Your update is successful!";
    public const string EnterText = "Please Enter Valid Text";
    public const string TourHasPackages = "This tour menu still has packages. Delete its packages first.";

    // ---- HTML blocks (Db_Home) ----

    public async Task<(ContentBlock Block, string? Html)?> GetBlockAsync(string? key, CancellationToken ct = default)
    {
        if (ContentBlocks.Find(key) is not { } block)
        {
            return null;
        }
        var row = await repo.GetHomeAsync(block.HomeId, ct);
        return (block, row is null ? null : ContentBlocks.Read(row, block.Column));
    }

    public async Task<string?> SaveBlockAsync(ContentBlock block, string? html, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (string.IsNullOrWhiteSpace(html))
        {
            return EnterText;
        }
        await repo.SaveHomeColumnAsync(block.HomeId, block.Column, html, ct);
        Changed(block.Key);
        return null;
    }

    /// <summary>Image for use inside an HTML block (the obout editor's upload button). Nothing in the database changes.</summary>
    public async Task<UploadResult> UploadEditorImageAsync(UploadedFile? file, CancellationToken ct = default)
    {
        var r = await images.SaveAsync(file, ct);
        if (r.Ok)
        {
            LogChanged(logger, "editor-image " + r.FileName);
        }
        return r;
    }

    // ---- Header (home_top.aspx) ----

    public Task<HeaderRow?> GetHeaderAsync(CancellationToken ct = default) => repo.GetHeaderAsync(ct);

    public async Task<UploadResult> UploadHeaderImageAsync(HeaderImage image, UploadedFile? file, CancellationToken ct = default)
    {
        var r = await images.SaveAsync(file, ct);
        if (r.Ok)
        {
            await repo.SaveHeaderImageAsync(image, r.FileName!, ct);
            Changed("header-" + image);
        }
        return r;
    }

    public async Task SaveHeaderContactAsync(string? email, string? phone, CancellationToken ct = default)
    {
        await repo.SaveHeaderContactAsync(email, phone, ct);
        Changed("header-contact");
    }

    // ---- SEO (Homepageseo.aspx) ----

    public async Task<(string? Title, string? Keywords, string? Description)> GetSeoAsync(CancellationToken ct = default) =>
        (await repo.GetTitleAsync(1, ct), await repo.GetKeywordAsync(ct), await repo.GetDescriptionAsync(ct));

    public async Task SaveSeoAsync(string? title, string? keywords, string? description, CancellationToken ct = default)
    {
        await repo.SaveTitleAsync(1, title, ct);
        await repo.SaveKeywordAsync(keywords, ct);
        await repo.SaveDescriptionAsync(description, ct);
        Changed("seo");
    }

    // ---- Main contact (Homecontact_show.aspx) ----

    public Task<string?> GetTitleAsync(int id, CancellationToken ct = default) => repo.GetTitleAsync(id, ct);

    /// <summary>Only Tbl_Title 2 (copyright / brand name) and 3 (image base, "login link") are editable here.</summary>
    public async Task SaveTitleAsync(int id, string? title, CancellationToken ct = default)
    {
        if (id is not (2 or 3))
        {
            throw new ArgumentOutOfRangeException(nameof(id));
        }
        await repo.SaveTitleAsync(id, title, ct);
        Changed("title-" + id);
    }

    public Task<EmailSettings?> GetEmailSettingsAsync(CancellationToken ct = default) => repo.GetEmailSettingsAsync(ct);

    // E-mail settings are saved by SmtpSettingsService (the SMTP page), which encrypts the password.

    // ---- Slideshow ----

    public Task<IReadOnlyList<SlideRow>> GetSlidesAsync(CancellationToken ct = default) => repo.GetSlidesAsync(ct);
    public Task<SlideRow?> GetSlideAsync(int id, CancellationToken ct = default) => repo.GetSlideAsync(id, ct);

    public async Task<UploadResult> AddSlideAsync(UploadedFile? file, string? title, string? alt, CancellationToken ct = default)
    {
        var r = await images.SaveAsync(file, ct);
        if (r.Ok)
        {
            await repo.AddSlideAsync(r.FileName!, title, alt, ct);
            Changed("slide-add");
        }
        return r;
    }

    public async Task SaveSlideTextAsync(int id, string? title, string? alt, CancellationToken ct = default)
    {
        await repo.SaveSlideTextAsync(id, title, alt, ct);
        Changed("slide-text");
    }

    public async Task<UploadResult> ReplaceSlideImageAsync(int id, UploadedFile? file, CancellationToken ct = default)
    {
        var r = await images.SaveAsync(file, ct);
        if (r.Ok)
        {
            await repo.SaveSlideImageAsync(id, r.FileName!, ct);
            Changed("slide-image");
        }
        return r;
    }

    public async Task DeleteSlideAsync(int id, CancellationToken ct = default)
    {
        await repo.DeleteSlideAsync(id, ct);
        Changed("slide-delete");
    }

    // ---- Photo gallery ----

    public Task<IReadOnlyList<PhotoRow>> GetPhotosAsync(CancellationToken ct = default) => repo.GetPhotosAsync(ct);
    public Task<PhotoRow?> GetPhotoAsync(int id, CancellationToken ct = default) => repo.GetPhotoAsync(id, ct);

    /// <summary>Legacy photo_insert: the photo's title is Tbl_Title 2 (the brand name).</summary>
    public async Task<UploadResult> AddPhotoAsync(UploadedFile? file, CancellationToken ct = default)
    {
        var r = await images.SaveAsync(file, ct);
        if (r.Ok)
        {
            await repo.AddPhotoAsync(r.FileName!, await repo.GetTitleAsync(2, ct), ct);
            Changed("photo-add");
        }
        return r;
    }

    public async Task<UploadResult> ReplacePhotoImageAsync(int id, UploadedFile? file, CancellationToken ct = default)
    {
        var r = await images.SaveAsync(file, ct);
        if (r.Ok)
        {
            await repo.SavePhotoImageAsync(id, r.FileName!, ct);
            Changed("photo-image");
        }
        return r;
    }

    public async Task DeletePhotoAsync(int id, CancellationToken ct = default)
    {
        await repo.DeletePhotoAsync(id, ct);
        Changed("photo-delete");
    }

    // ---- Tour menu (Db_Tour) ----

    public Task<IReadOnlyList<TourCategoryRow>> GetToursAsync(CancellationToken ct = default) => repo.GetToursAsync(ct);
    public Task<TourCategoryRow?> GetTourAsync(int id, CancellationToken ct = default) => repo.GetTourAsync(id, ct);
    public Task<IReadOnlyList<PackageRow>> GetPackagesAsync(int tourId, CancellationToken ct = default) => repo.GetPackagesAsync(tourId, ct);

    /// <summary>Legacy tour_insert: Title = TourTitle = the typed name; price text "$0.00", photo "photo.png".</summary>
    public async Task<int> AddTourAsync(string title, CancellationToken ct = default)
    {
        var id = await repo.AddTourAsync(title, ct);
        Changed("tour-add");
        return id;
    }

    public async Task SaveTourAsync(int id, string title, string? tourdes, CancellationToken ct = default)
    {
        await repo.SaveTourAsync(id, title, tourdes, ct);
        Changed("tour-save");
    }

    public async Task<UploadResult> ReplaceTourImageAsync(int id, UploadedFile? file, CancellationToken ct = default)
    {
        var r = await images.SaveAsync(file, ct);
        if (r.Ok)
        {
            await repo.SaveTourImageAsync(id, r.FileName!, ct);
            Changed("tour-image");
        }
        return r;
    }

    /// <summary>Legacy deleted the menu entry and left its packages without a menu. Now refused while packages exist.</summary>
    public async Task<string?> DeleteTourAsync(int id, CancellationToken ct = default)
    {
        if ((await repo.GetPackagesAsync(id, ct)).Count > 0)
        {
            return TourHasPackages;
        }
        await repo.DeleteTourAsync(id, ct);
        Changed("tour-delete");
        return null;
    }

    // ---- Packages (Db_Tourlist) ----

    /// <summary>The package, only when it belongs to the tour menu in the URL (legacy never checked this).</summary>
    public async Task<PackageRow?> GetPackageAsync(int tourId, int packageId, CancellationToken ct = default) =>
        await repo.GetPackageAsync(packageId, ct) is { } p && p.TourId == tourId ? p : null;

    public const string DefaultPackageHighlights =
        "<ul><li>Sunrise at Angkor Wat</li><li>Ta Phrom Tomb Raider</li><li>Angkor Thom complex</li><li>Angkor Wat temple</li><li>Banteay Srei temple</li></ul>";

    /// <summary>Legacy tours_insert defaults: price "$0.00", the menu's photo, a sample highlight list, the site description as itinerary.</summary>
    public async Task<int> AddPackageAsync(TourCategoryRow tour, string title, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tour);
        var description = await repo.GetDescriptionAsync(ct);
        var id = await repo.AddPackageAsync(new PackageRow(0, tour.Id, title, tour.Title, tour.Tourshow, "$0.00", tour.Title,
            DefaultPackageHighlights, description, "photo.png", "photo.png", "photo.png", "photo.png"), ct);
        Changed("package-add");
        return id;
    }

    public async Task SavePackageAsync(PackageRow package, string? title, string? price, string? tourday, string? tourdes, string? tourdetail, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        var tour = package.TourId is { } t ? await repo.GetTourAsync(t, ct) : null;
        // Legacy: TourTitle is always set to the menu's title on save.
        await repo.SavePackageDetailAsync(package.Id, title, tour?.Title ?? package.TourTitle, price, tourday, tourdes, tourdetail, ct);
        Changed("package-save");
    }

    public async Task<UploadResult> ReplacePackageImageAsync(int packageId, PackageImage image, UploadedFile? file, CancellationToken ct = default)
    {
        var r = await images.SaveAsync(file, ct);
        if (r.Ok)
        {
            await repo.SavePackageImageAsync(packageId, image, r.FileName!, ct);
            Changed("package-image");
        }
        return r;
    }

    public async Task DeletePackageAsync(int packageId, CancellationToken ct = default)
    {
        await repo.DeletePackageAsync(packageId, ct);
        Changed("package-delete");
    }

    void Changed(string what)
    {
        layout.Invalidate();
        LogChanged(logger, what);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin content changed: {What}")]
    static partial void LogChanged(ILogger logger, string what);
}
