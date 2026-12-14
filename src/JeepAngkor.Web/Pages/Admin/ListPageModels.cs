using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Content;
using JeepAngkor.Core.Layout;
using Microsoft.AspNetCore.Mvc;

namespace JeepAngkor.Web.Pages.Admin;

// ---------------- Slideshow (Homeslide_*.aspx) ----------------

public class SlidesModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public IReadOnlyList<SlideRow> Slides { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Slides = await content.GetSlidesAsync(ct);
        await LoadLayoutAsync(ct);
    }
}

public class SlideNewModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    [BindProperty]
    public string? SlideTitle { get; set; }

    [BindProperty]
    public string? Alt { get; set; }

    public string? Error { get; private set; }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(IFormFile? image, CancellationToken ct)
    {
        var r = await content.AddSlideAsync(ToUpload(image), SlideTitle, Alt, ct);
        if (!r.Ok)
        {
            Error = r.Error;
            return Page();
        }
        Message = "Your data has been inserted";
        return RedirectToPage("/Admin/Slides");
    }
}

public class SlideEditModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public SlideRow Slide { get; private set; } = null!;

    [BindProperty]
    public string? SlideTitle { get; set; }

    [BindProperty]
    public string? Alt { get; set; }

    public string? ImageError { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        (SlideTitle, Alt) = (Slide.Title, Slide.Alt);
        return Page();
    }

    public async Task<IActionResult> OnPostTextAsync(int id, CancellationToken ct)
    {
        if (await content.GetSlideAsync(id, ct) is null) return NotFound();
        await content.SaveSlideTextAsync(id, SlideTitle, Alt, ct);
        return Done("Your data has been updated", new { id });
    }

    public async Task<IActionResult> OnPostImageAsync(int id, IFormFile? image, CancellationToken ct)
    {
        if (await content.GetSlideAsync(id, ct) is null) return NotFound();
        var r = await content.ReplaceSlideImageAsync(id, ToUpload(image), ct);
        if (r.Ok) return Done("Your Photo has been Updated", new { id });
        await LoadAsync(id, ct);
        (SlideTitle, Alt) = (Slide.Title, Slide.Alt);
        ImageError = r.Error;
        return Page();
    }

    async Task<bool> LoadAsync(int id, CancellationToken ct)
    {
        if (await content.GetSlideAsync(id, ct) is not { } s) return false;
        Slide = s;
        await LoadLayoutAsync(ct);
        return true;
    }
}

public class SlideDeleteModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public SlideRow Slide { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        if (await content.GetSlideAsync(id, ct) is not { } s) return NotFound();
        Slide = s;
        await LoadLayoutAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        if (await content.GetSlideAsync(id, ct) is null) return NotFound();
        await content.DeleteSlideAsync(id, ct);
        return RedirectToPage("/Admin/Slides");
    }
}

// ---------------- Photo gallery (photo_*.aspx) ----------------

public class PhotosModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public IReadOnlyList<PhotoRow> Photos { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Photos = await content.GetPhotosAsync(ct);
        await LoadLayoutAsync(ct);
    }
}

public class PhotoNewModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public string? Error { get; private set; }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(IFormFile? image, CancellationToken ct)
    {
        var r = await content.AddPhotoAsync(ToUpload(image), ct);
        if (!r.Ok)
        {
            Error = r.Error;
            return Page();
        }
        Message = AdminContentService.SavedImage;
        return RedirectToPage("/Admin/Photos");
    }
}

public class PhotoEditModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public PhotoRow Photo { get; private set; } = null!;

    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct) =>
        await LoadAsync(id, ct) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int id, IFormFile? image, CancellationToken ct)
    {
        if (await content.GetPhotoAsync(id, ct) is null) return NotFound();
        var r = await content.ReplacePhotoImageAsync(id, ToUpload(image), ct);
        if (r.Ok) return Done(AdminContentService.SavedImage, new { id });
        await LoadAsync(id, ct);
        Error = r.Error;
        return Page();
    }

    async Task<bool> LoadAsync(int id, CancellationToken ct)
    {
        if (await content.GetPhotoAsync(id, ct) is not { } p) return false;
        Photo = p;
        await LoadLayoutAsync(ct);
        return true;
    }
}

public class PhotoDeleteModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public PhotoRow Photo { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        if (await content.GetPhotoAsync(id, ct) is not { } p) return NotFound();
        Photo = p;
        await LoadLayoutAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        if (await content.GetPhotoAsync(id, ct) is null) return NotFound();
        await content.DeletePhotoAsync(id, ct);
        return RedirectToPage("/Admin/Photos");
    }
}

// ---------------- Tour menu and packages (tour_*.aspx, tours_*.aspx) ----------------

public class ToursModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public IReadOnlyList<(TourCategoryRow Tour, IReadOnlyList<PackageRow> Packages)> Tours { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var list = new List<(TourCategoryRow, IReadOnlyList<PackageRow>)>();
        foreach (var t in await content.GetToursAsync(ct))
        {
            list.Add((t, await content.GetPackagesAsync(t.Id, ct)));
        }
        Tours = list;
        await LoadLayoutAsync(ct);
    }
}

public class TourNewModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    [BindProperty]
    public string? TourName { get; set; }

    public string? Error { get; private set; }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(TourName) || TourName.Length > 255)
        {
            Error = "Please enter the tour menu name (255 characters at most).";
            return Page();
        }
        await content.AddTourAsync(TourName.Trim(), ct);
        return Done("Your data has been inserted");   // legacy: back to the empty insert form
    }
}

public class TourEditModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public TourCategoryRow Tour { get; private set; } = null!;

    [BindProperty]
    public string? TourName { get; set; }

    [BindProperty]
    public string? Tourdes { get; set; }

    public string? Error { get; private set; }
    public string? ImageError { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        (TourName, Tourdes) = (Tour.Title, Tour.Tourdes);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        if (string.IsNullOrWhiteSpace(TourName) || TourName.Length > 255)
        {
            Error = "Please enter the tour menu name (255 characters at most).";
            return Page();
        }
        await content.SaveTourAsync(id, TourName.Trim(), Tourdes, ct);
        return Done("Your data has been updated", new { id });
    }

    public async Task<IActionResult> OnPostImageAsync(int id, IFormFile? image, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        var r = await content.ReplaceTourImageAsync(id, ToUpload(image), ct);
        if (r.Ok) return Done(AdminContentService.SavedImage, new { id });
        (TourName, Tourdes) = (Tour.Title, Tour.Tourdes);
        ImageError = r.Error;
        return Page();
    }

    async Task<bool> LoadAsync(int id, CancellationToken ct)
    {
        if (await content.GetTourAsync(id, ct) is not { } t) return false;
        Tour = t;
        await LoadLayoutAsync(ct);
        return true;
    }
}

public class TourDeleteModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public TourCategoryRow Tour { get; private set; } = null!;

    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct) => await LoadAsync(id, ct) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        Error = await content.DeleteTourAsync(id, ct);
        return Error is null ? RedirectToPage("/Admin/Tours") : Page();
    }

    async Task<bool> LoadAsync(int id, CancellationToken ct)
    {
        if (await content.GetTourAsync(id, ct) is not { } t) return false;
        Tour = t;
        await LoadLayoutAsync(ct);
        return true;
    }
}

/// <summary>Package pages: id = Db_Tour.ID (menu), tourid = Db_Tourlist.ID (package), as in the legacy URLs.</summary>
public abstract class PackagePageModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    protected AdminContentService Admin { get; } = content;

    public TourCategoryRow Tour { get; private set; } = null!;
    public PackageRow Package { get; private set; } = null!;

    protected async Task<bool> LoadAsync(int id, int tourid, CancellationToken ct)
    {
        if (await Admin.GetTourAsync(id, ct) is not { } t || await Admin.GetPackageAsync(id, tourid, ct) is not { } p) return false;
        (Tour, Package) = (t, p);
        await LoadLayoutAsync(ct);
        return true;
    }
}

public class PackageNewModel(AdminContentService content, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public TourCategoryRow Tour { get; private set; } = null!;

    [BindProperty]
    public string? PackageTitle { get; set; }

    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct) => await LoadAsync(id, ct) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        if (!await LoadAsync(id, ct)) return NotFound();
        if (string.IsNullOrWhiteSpace(PackageTitle) || PackageTitle.Length > 255)
        {
            Error = "Please enter the package title (255 characters at most).";
            return Page();
        }
        await content.AddPackageAsync(Tour, PackageTitle.Trim(), ct);
        return Done("Your data has been inserted", new { id });
    }

    async Task<bool> LoadAsync(int id, CancellationToken ct)
    {
        if (await content.GetTourAsync(id, ct) is not { } t) return false;
        Tour = t;
        await LoadLayoutAsync(ct);
        return true;
    }
}

public class PackageEditModel(AdminContentService content, ISiteLayoutService layout) : PackagePageModel(content, layout)
{
    [BindProperty] public string? PackageTitle { get; set; }
    [BindProperty] public string? Price { get; set; }
    [BindProperty] public string? Tourday { get; set; }
    [BindProperty] public string? Highlights { get; set; }
    [BindProperty] public string? Itinerary { get; set; }

    public async Task<IActionResult> OnGetAsync(int id, int tourid, CancellationToken ct)
    {
        if (!await LoadAsync(id, tourid, ct)) return NotFound();
        (PackageTitle, Price, Tourday, Highlights, Itinerary) = (Package.Title, Package.TourPrice, Package.Tourday, Package.Tourdes, Package.Tourdetail);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, int tourid, CancellationToken ct)
    {
        if (!await LoadAsync(id, tourid, ct)) return NotFound();
        await Admin.SavePackageAsync(Package, PackageTitle, Price, Tourday, Highlights, Itinerary, ct);
        return Done("Your data has been updated", new { id, tourid });
    }
}

public class PackagePhotosModel(AdminContentService content, ISiteLayoutService layout) : PackagePageModel(content, layout)
{
    public PackageImage? FailedImage { get; private set; }
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, int tourid, CancellationToken ct) =>
        await LoadAsync(id, tourid, ct) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int id, int tourid, PackageImage which, IFormFile? image, CancellationToken ct)
    {
        if (!Enum.IsDefined(which) || !await LoadAsync(id, tourid, ct)) return NotFound();
        var r = await Admin.ReplacePackageImageAsync(tourid, which, ToUpload(image), ct);
        if (r.Ok) return Done(AdminContentService.SavedImage, new { id, tourid });
        (FailedImage, Error) = (which, r.Error);
        return Page();
    }
}

public class PackageDeleteModel(AdminContentService content, ISiteLayoutService layout) : PackagePageModel(content, layout)
{
    public async Task<IActionResult> OnGetAsync(int id, int tourid, CancellationToken ct) =>
        await LoadAsync(id, tourid, ct) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int id, int tourid, CancellationToken ct)
    {
        if (!await LoadAsync(id, tourid, ct)) return NotFound();
        await Admin.DeletePackageAsync(tourid, ct);
        return RedirectToPage("/Admin/Tours");
    }
}
