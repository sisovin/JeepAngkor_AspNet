using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Content;

namespace JeepAngkor.UnitTests;

/// <summary>In-memory IAdminContentRepository for service and page tests.</summary>
public sealed class FakeAdminContentRepository : IAdminContentRepository
{
    public Dictionary<(int Id, string Column), string?> Home { get; } = [];
    public HeaderRow Header { get; set; } = new(1, "logo.png", "favicon.png", "+855 11 91 5555", null, "info@example.com", null);
    public Dictionary<int, string?> Titles { get; } = new() { [1] = "Site title", [2] = "Jeep Angkor Siem Reap", [3] = "/login" };
    public string? Keywords { get; set; } = "jeep, angkor";
    public string? Description { get; set; } = "Default itinerary";
    public EmailSettings Email { get; set; } = new("from@example.com", "smtp.example.com", "587", "true", "to@example.com", "info@example.com", "customers@example.com", true);
    public string? Password { get; set; } = "stored-secret";
    public List<SlideRow> Slides { get; } = [new(1, "s1.jpg", "Slide 1", "alt 1")];
    public List<PhotoRow> Photos { get; } = [new(1, "p1.jpg", "Jeep Angkor Siem Reap")];
    public List<TourCategoryRow> Tours { get; } = [new(5, "1 Day Tours", "1 Day Tours", "$0.00", "t5.jpg", "a", "a"), new(6, "Empty", "Empty", "$0.00", "photo.png", "a", "a")];
    public List<PackageRow> Packages { get; } = [new(10, 5, "Sunrise tour", "1 Day Tours", "k10.jpg", "$80", "1 Day Tours", "<ul><li>x</li></ul>", "<p>day</p>", "a.jpg", "b.jpg", "c.jpg", "d.jpg")];

    int _next = 100;

    public Task<HomeRow?> GetHomeAsync(int id, CancellationToken ct = default)
    {
        string? C(string c) => Home.GetValueOrDefault((id, c));
        return Task.FromResult<HomeRow?>(new HomeRow(id, C("DesTop"), C("DesLeft"), C("DesBody"), C("DesFooter"), C("DesTop1"), C("DesLeft1"), C("DesBody1"), C("DesFooter1")));
    }

    public Task SaveHomeColumnAsync(int id, string column, string? html, CancellationToken ct = default)
    {
        if (!ContentBlocks.IsAllowedColumn(column)) throw new ArgumentOutOfRangeException(nameof(column));
        Home[(id, column)] = html;
        return Task.CompletedTask;
    }

    public Task<HeaderRow?> GetHeaderAsync(CancellationToken ct = default) => Task.FromResult<HeaderRow?>(Header);

    public Task SaveHeaderImageAsync(HeaderImage image, string fileName, CancellationToken ct = default)
    {
        Header = image == HeaderImage.Logo ? Header with { DesTop = fileName } : Header with { DesTop1 = fileName };
        return Task.CompletedTask;
    }

    public Task SaveHeaderContactAsync(string? email, string? phone, CancellationToken ct = default)
    {
        Header = Header with { DesTop4 = email, DesTop2 = phone };
        return Task.CompletedTask;
    }

    public Task<string?> GetTitleAsync(int id, CancellationToken ct = default) => Task.FromResult(Titles.GetValueOrDefault(id));
    public Task SaveTitleAsync(int id, string? title, CancellationToken ct = default) { Titles[id] = title; return Task.CompletedTask; }
    public Task<string?> GetKeywordAsync(CancellationToken ct = default) => Task.FromResult(Keywords);
    public Task SaveKeywordAsync(string? keywords, CancellationToken ct = default) { Keywords = keywords; return Task.CompletedTask; }
    public Task<string?> GetDescriptionAsync(CancellationToken ct = default) => Task.FromResult(Description);
    public Task SaveDescriptionAsync(string? description, CancellationToken ct = default) { Description = description; return Task.CompletedTask; }

    public Task<EmailSettings?> GetEmailSettingsAsync(CancellationToken ct = default) =>
        Task.FromResult<EmailSettings?>(Email with { HasPassword = !string.IsNullOrEmpty(Password) });

    public Task<string?> GetEmailPasswordAsync(CancellationToken ct = default) => Task.FromResult(Password);

    public Task SaveEmailSettingsAsync(EmailSettings settings, string? password, CancellationToken ct = default)
    {
        Email = settings;
        Password = password ?? Password;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SlideRow>> GetSlidesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SlideRow>>([.. Slides]);
    public Task<SlideRow?> GetSlideAsync(int id, CancellationToken ct = default) => Task.FromResult(Slides.FirstOrDefault(s => s.Id == id));
    public Task<int> AddSlideAsync(string fileImage, string? title, string? alt, CancellationToken ct = default) { var id = _next++; Slides.Add(new(id, fileImage, title, alt)); return Task.FromResult(id); }
    public Task SaveSlideTextAsync(int id, string? title, string? alt, CancellationToken ct = default) => Replace(Slides, id, s => s with { Title = title, Alt = alt });
    public Task SaveSlideImageAsync(int id, string fileImage, CancellationToken ct = default) => Replace(Slides, id, s => s with { FileImage = fileImage });
    public Task DeleteSlideAsync(int id, CancellationToken ct = default) { Slides.RemoveAll(s => s.Id == id); return Task.CompletedTask; }

    public Task<IReadOnlyList<PhotoRow>> GetPhotosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PhotoRow>>([.. Photos]);
    public Task<PhotoRow?> GetPhotoAsync(int id, CancellationToken ct = default) => Task.FromResult(Photos.FirstOrDefault(p => p.Id == id));
    public Task<int> AddPhotoAsync(string fileImage, string? title, CancellationToken ct = default) { var id = _next++; Photos.Add(new(id, fileImage, title)); return Task.FromResult(id); }
    public Task SavePhotoImageAsync(int id, string fileImage, CancellationToken ct = default) => Replace(Photos, id, p => p with { FileImage = fileImage });
    public Task DeletePhotoAsync(int id, CancellationToken ct = default) { Photos.RemoveAll(p => p.Id == id); return Task.CompletedTask; }

    public Task<IReadOnlyList<TourCategoryRow>> GetToursAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TourCategoryRow>>([.. Tours]);
    public Task<TourCategoryRow?> GetTourAsync(int id, CancellationToken ct = default) => Task.FromResult(Tours.FirstOrDefault(t => t.Id == id));
    public Task<int> AddTourAsync(string title, CancellationToken ct = default) { var id = _next++; Tours.Add(new(id, title, title, "$0.00", "photo.png", "a", "a")); return Task.FromResult(id); }
    public Task SaveTourAsync(int id, string title, string? tourdes, CancellationToken ct = default) => Replace(Tours, id, t => t with { Title = title, TourTitle = title, Tourdes = tourdes });
    public Task SaveTourImageAsync(int id, string fileImage, CancellationToken ct = default) => Replace(Tours, id, t => t with { Tourshow = fileImage });
    public Task DeleteTourAsync(int id, CancellationToken ct = default) { Tours.RemoveAll(t => t.Id == id); return Task.CompletedTask; }

    public Task<IReadOnlyList<PackageRow>> GetPackagesAsync(int tourId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PackageRow>>([.. Packages.Where(p => p.TourId == tourId)]);
    public Task<PackageRow?> GetPackageAsync(int id, CancellationToken ct = default) => Task.FromResult(Packages.FirstOrDefault(p => p.Id == id));
    public Task<int> AddPackageAsync(PackageRow package, CancellationToken ct = default) { var id = _next++; Packages.Add(package with { Id = id }); return Task.FromResult(id); }

    public Task SavePackageDetailAsync(int id, string? title, string? tourTitle, string? price, string? tourday, string? tourdes, string? tourdetail, CancellationToken ct = default) =>
        Replace(Packages, id, p => p with { Title = title, TourTitle = tourTitle, TourPrice = price, Tourday = tourday, Tourdes = tourdes, Tourdetail = tourdetail });

    public Task SavePackageImageAsync(int id, PackageImage image, string fileImage, CancellationToken ct = default) =>
        Replace(Packages, id, p => image switch
        {
            PackageImage.Main => p with { FileImage = fileImage },
            PackageImage.Start => p with { Tourstart = fileImage },
            PackageImage.End => p with { Tourend = fileImage },
            PackageImage.Term => p with { Tourterm = fileImage },
            _ => p with { Tourinexclude = fileImage },
        });

    public Task DeletePackageAsync(int id, CancellationToken ct = default) { Packages.RemoveAll(p => p.Id == id); return Task.CompletedTask; }

    static Task Replace<T>(List<T> list, int id, Func<T, T> change) where T : class
    {
        var i = list.FindIndex(x => (int)x.GetType().GetProperty("Id")!.GetValue(x)! == id);
        if (i >= 0) list[i] = change(list[i]);
        return Task.CompletedTask;
    }
}
