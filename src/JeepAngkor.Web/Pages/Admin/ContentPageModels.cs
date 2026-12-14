using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Content;
using JeepAngkor.Core.Html;
using JeepAngkor.Core.Layout;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace JeepAngkor.Web.Pages.Admin;

/// <summary>Shared helpers for the S5 admin pages: one-time messages (Post/Redirect/Get) and image URLs.</summary>
public abstract class AdminPageModel(ISiteLayoutService layout) : PageModel
{
    [TempData]
    public string? Message { get; set; }

    public string ImageBase { get; private set; } = "";

    public string ImageUrl(string? file) => ImageBase + "/images/" + file;

    protected async Task LoadLayoutAsync(CancellationToken ct) => ImageBase = (await layout.GetAsync(ct)).ImageBase;

    protected static UploadedFile? ToUpload(IFormFile? file) =>
        file is null ? null : new UploadedFile(file.FileName, file.Length, file.OpenReadStream);

    protected RedirectToPageResult Done(string message, object? routeValues = null)
    {
        Message = message;
        return RedirectToPage(routeValues);
    }
}

/// <summary>The 14 obout-editor pages (Home_Body.aspx, Family_right.aspx …): one page, keyed by an allowlist.</summary>
public class ContentModel(AdminContentService content, ICmsHtmlSanitizer sanitizer, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public ContentBlock Block { get; private set; } = null!;

    [BindProperty]
    public string? Html { get; set; }

    public string? Error { get; private set; }

    public string Preview => sanitizer.Sanitize(Html);

    public string? UploadedUrl { get; private set; }

    public string? UploadError { get; private set; }

    public async Task<IActionResult> OnGetAsync(string key, CancellationToken ct)
    {
        if (await content.GetBlockAsync(key, ct) is not { } found) return NotFound();
        (Block, Html) = found;
        await LoadLayoutAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string key, CancellationToken ct)
    {
        if (ContentBlocks.Find(key) is not { } block) return NotFound();
        Block = block;
        Error = await content.SaveBlockAsync(block, Html, ct);
        if (Error is not null)
        {
            await LoadLayoutAsync(ct);
            return Page();
        }
        return Done(AdminContentService.Saved, new { key });
    }

    /// <summary>Replaces the obout editor's "Upload image" button: stores the image and shows the tag to paste.</summary>
    public async Task<IActionResult> OnPostUploadAsync(string key, IFormFile? image, CancellationToken ct)
    {
        if (ContentBlocks.Find(key) is not { } block) return NotFound();
        Block = block;
        await LoadLayoutAsync(ct);
        var r = await content.UploadEditorImageAsync(ToUpload(image), ct);
        if (r.Ok) UploadedUrl = ImageUrl(r.FileName);
        else UploadError = r.Error;
        return Page();
    }
}

/// <summary>home_top.aspx: logo, favicon, e-mail and phone (Db_Header 1).</summary>
public class HeaderModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public HeaderRow? Header { get; private set; }

    [BindProperty]
    public string? Email { get; set; }

    [BindProperty]
    public string? Phone { get; set; }

    public string? LogoMessage { get; private set; }
    public string? IconMessage { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        Email = Header?.DesTop4;
        Phone = Header?.DesTop2;
    }

    public async Task<IActionResult> OnPostContactAsync(CancellationToken ct)
    {
        await content.SaveHeaderContactAsync(Email, Phone, ct);
        return Done(AdminContentService.SavedImage);
    }

    public async Task<IActionResult> OnPostLogoAsync(IFormFile? image, CancellationToken ct) => await UploadAsync(HeaderImage.Logo, image, ct);

    public async Task<IActionResult> OnPostIconAsync(IFormFile? image, CancellationToken ct) => await UploadAsync(HeaderImage.Favicon, image, ct);

    async Task<IActionResult> UploadAsync(HeaderImage which, IFormFile? image, CancellationToken ct)
    {
        var r = await content.UploadHeaderImageAsync(which, ToUpload(image), ct);
        if (r.Ok) return Done(AdminContentService.SavedImage);
        await LoadAsync(ct);
        Email = Header?.DesTop4;
        Phone = Header?.DesTop2;
        if (which == HeaderImage.Logo) LogoMessage = r.Error; else IconMessage = r.Error;
        return Page();
    }

    async Task LoadAsync(CancellationToken ct)
    {
        Header = await content.GetHeaderAsync(ct);
        await LoadLayoutAsync(ct);
    }
}

/// <summary>Homepageseo.aspx: page title (Tbl_Title 1), keywords (Db_Keyword 1), description (Db_Description 1).</summary>
public class SeoModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    [BindProperty]
    public string? PageTitle { get; set; }

    [BindProperty]
    public string? Keywords { get; set; }

    [BindProperty]
    public string? Description { get; set; }

    public async Task OnGetAsync(CancellationToken ct) => (PageTitle, Keywords, Description) = await content.GetSeoAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await content.SaveSeoAsync(PageTitle, Keywords, Description, ct);
        return Done(AdminContentService.Saved);
    }
}

/// <summary>
/// Homecontact_show.aspx ("MAIN CONTACT"): copyright name (Tbl_Title 2), "login link" = image address (Tbl_Title 3),
/// and the e-mail settings (Db_EmailAddress 1). The SMTP password is never shown; an empty field keeps it.
/// </summary>
public class MainContactModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public const string Required = "*";

    [BindProperty]
    public string? Copyright { get; set; }

    [BindProperty]
    public string? LoginLink { get; set; }

    public string? Message1 { get; private set; }
    public string? Message2 { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        Message1 = TempData["m1"] as string;
        Message2 = TempData["m2"] as string;
    }

    public async Task<IActionResult> OnPostCopyrightAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(Copyright)) return await InvalidAsync(ct, m1: Required);
        await content.SaveTitleAsync(2, Copyright, ct);
        TempData["m1"] = "Your copyright update is successfull";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostLoginLinkAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(LoginLink)) return await InvalidAsync(ct, m2: Required);
        await content.SaveTitleAsync(3, LoginLink, ct);
        TempData["m2"] = "Your login link update is successfull";
        return RedirectToPage();
    }

    async Task<IActionResult> InvalidAsync(CancellationToken ct, string? m1 = null, string? m2 = null)
    {
        var (c, l) = (Copyright, LoginLink);
        await LoadAsync(ct);
        (Copyright, LoginLink) = (c, l);
        (Message1, Message2) = (m1, m2);
        return Page();
    }

    async Task LoadAsync(CancellationToken ct)
    {
        Copyright = await content.GetTitleAsync(2, ct);
        LoginLink = await content.GetTitleAsync(3, ct);
    }
}
