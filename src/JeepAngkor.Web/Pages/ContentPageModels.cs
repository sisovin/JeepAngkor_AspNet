using JeepAngkor.Core.Content;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace JeepAngkor.Web.Pages;

public class OurFamilyModel(IContentPageService pages) : PageModel
{
    public FamilyPage PageData { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => PageData = await pages.GetFamilyAsync(ct);
}

public class VideoModel(IContentPageService pages) : PageModel
{
    public VideoPage PageData { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => PageData = await pages.GetVideoAsync(ct);
}

public class PhotoGalleryModel(IContentPageService pages) : PageModel
{
    public GalleryPage PageData { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => PageData = await pages.GetGalleryAsync(ct);
}
