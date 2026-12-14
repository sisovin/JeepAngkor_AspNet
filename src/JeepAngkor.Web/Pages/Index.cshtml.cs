using JeepAngkor.Core.Content;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace JeepAngkor.Web.Pages;

public class IndexModel(IContentPageService pages) : PageModel
{
    public HomePage PageData { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct) => PageData = await pages.GetHomeAsync(ct);
}
