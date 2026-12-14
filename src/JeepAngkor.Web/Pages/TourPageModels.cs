using JeepAngkor.Core.Content;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace JeepAngkor.Web.Pages;

/// <summary>
/// tour.aspx. Legacy used CInt(Request.QueryString("id")): a missing id became 0 (empty page, HTTP 200) and a
/// non-numeric id threw (error page, HTTP 500). Both, and an unknown id, now return 404. The "title" query value
/// is only decoration, as before, and is ignored.
/// </summary>
public class TourModel(ITourPageService tours) : PageModel
{
    public TourPage PageData { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken ct)
    {
        if (id is not > 0 || await tours.GetTourAsync(id.Value, ct) is not { } page) return NotFound();
        PageData = page;
        return Page();
    }
}

/// <summary>tour-detail.aspx (id = Db_Tourlist.ID, tid = Db_Tour.ID). Same 404 rule as <see cref="TourModel"/>.</summary>
public class TourDetailModel(ITourPageService tours) : PageModel
{
    public TourDetailPage PageData { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int? id, int? tid, CancellationToken ct)
    {
        if (id is not > 0 || tid is not > 0 || await tours.GetTourDetailAsync(id.Value, tid.Value, ct) is not { } page) return NotFound();
        PageData = page;
        return Page();
    }
}
