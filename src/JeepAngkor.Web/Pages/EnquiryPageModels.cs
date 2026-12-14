using JeepAngkor.Core.Content;
using JeepAngkor.Core.Enquiries;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace JeepAngkor.Web.Pages;

/// <summary>contact-us.aspx. POST: antiforgery (Razor Pages default), validation, store, Post/Redirect/Get.</summary>
public class ContactUsModel(IContentPageService pages, EnquiryService enquiries) : PageModel
{
    public ContactPage PageData { get; private set; } = null!;

    [BindProperty]
    public ContactInput Input { get; set; } = new();

    public async Task OnGetAsync(CancellationToken ct) => PageData = await pages.GetContactAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(Input.Website)) return Sent();   // honeypot: look successful, store nothing
        foreach (var e in EnquiryService.Check(Input)) ModelState.AddModelError($"{nameof(Input)}.{e.Field}", e.Message);
        if (!ModelState.IsValid)
        {
            PageData = await pages.GetContactAsync(ct);
            return Page();
        }
        await enquiries.SubmitAsync(Input, ct);
        return Sent();
    }

    RedirectToPageResult Sent()
    {
        TempData["EnquirySent"] = true;
        return RedirectToPage();
    }
}

/// <summary>booking.aspx (id = Db_Tourlist.ID, tid = Db_Tour.ID; 404 when either is missing, as for tour-detail).</summary>
public class BookingModel(ITourPageService tours, EnquiryService enquiries) : PageModel
{
    public BookingPage PageData { get; private set; } = null!;

    [BindProperty]
    public BookingInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int? id, int? tid, CancellationToken ct) =>
        await LoadAsync(id, tid, ct) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int? id, int? tid, string? title, CancellationToken ct)
    {
        if (!await LoadAsync(id, tid, ct)) return NotFound();
        if (!string.IsNullOrEmpty(Input.Website)) return Sent(id, tid, title);
        foreach (var e in enquiries.Check(Input)) ModelState.AddModelError($"{nameof(Input)}.{e.Field}", e.Message);
        if (!ModelState.IsValid) return Page();
        await enquiries.SubmitAsync(Input, PageData.Tour, ct);
        return Sent(id, tid, title);
    }

    async Task<bool> LoadAsync(int? id, int? tid, CancellationToken ct)
    {
        if (id is not > 0 || tid is not > 0 || await tours.GetBookingAsync(id.Value, tid.Value, ct) is not { } page) return false;
        PageData = page;
        return true;
    }

    RedirectToPageResult Sent(int? id, int? tid, string? title)
    {
        TempData["EnquirySent"] = true;
        return RedirectToPage(new { id, tid, title });
    }
}
