using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Layout;
using Microsoft.Extensions.Logging.Abstractions;

namespace JeepAngkor.UnitTests;

sealed class CountingLayout : ISiteLayoutService
{
    public int Invalidations { get; private set; }
    public Task<SiteLayoutModel> GetAsync(CancellationToken ct = default) => throw new NotSupportedException();
    public void Invalidate() => Invalidations++;
}

public static class TestImages
{
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46];
    public static readonly byte[] Gif = "GIF89a\u0001\u0000"u8.ToArray();
    public static readonly byte[] Html = "<html><script>alert(1)</script></html>"u8.ToArray();

    public static UploadedFile File(string name, byte[] bytes) => new(name, bytes.Length, () => new MemoryStream(bytes));
}

public sealed class ImageUploadRulesTests
{
    [Theory]
    [InlineData("a.png", ".png")]
    [InlineData("A.JPG", ".jpg")]
    [InlineData("x.gif", ".gif")]
    public void Real_images_with_matching_extension_pass(string name, string ext)
    {
        var bytes = ext switch { ".png" => TestImages.Png, ".jpg" => TestImages.Jpeg, _ => TestImages.Gif };
        Assert.Equal((ext, (string?)null), ImageUploadRules.Check(name, bytes.Length, bytes, 1000));
    }

    [Theory]
    [InlineData("", 10, ImageUploadRules.NoFile)]
    [InlineData("a.png", 0, ImageUploadRules.NoFile)]
    [InlineData("shell.aspx", 10, ImageUploadRules.WrongType)]
    [InlineData("photo.jpeg", 10, ImageUploadRules.WrongType)]      // legacy allowed .gif/.jpg/.png only
    [InlineData("a.png.svg", 10, ImageUploadRules.WrongType)]
    public void Wrong_names_are_refused_with_the_legacy_text(string name, long length, string error) =>
        Assert.Equal(error, ImageUploadRules.Check(name, length, TestImages.Png, 1000).Error);

    [Fact]
    public void Content_must_match_the_extension()
    {
        Assert.Equal(ImageUploadRules.NotAnImage, ImageUploadRules.Check("x.png", 40, TestImages.Html, 1000).Error);
        Assert.Equal(ImageUploadRules.NotAnImage, ImageUploadRules.Check("x.png", 8, TestImages.Jpeg, 1000).Error);
    }

    [Fact]
    public void Size_limit_is_enforced() =>
        Assert.Equal(ImageUploadRules.TooLarge(2 * 1024 * 1024), ImageUploadRules.Check("x.png", 3 * 1024 * 1024, TestImages.Png, 2 * 1024 * 1024).Error);

    [Theory]
    [InlineData("My Photo (1).JPG", "my-photo-1-")]
    [InlineData("../../web.config.png", "web-config-")]
    [InlineData("ប្រាសាទ.png", "image-")]
    [InlineData(null, "image-")]
    public void Generated_names_are_safe_unique_and_short(string? original, string prefix)
    {
        var a = ImageUploadRules.GenerateName(original, ".png");
        var b = ImageUploadRules.GenerateName(original, ".png");
        Assert.StartsWith(prefix, a, StringComparison.Ordinal);
        Assert.EndsWith(".png", a, StringComparison.Ordinal);
        Assert.Matches("^[a-z0-9-]+\\.png$", a);
        Assert.True(a.Length <= 50);
        Assert.NotEqual(a, b);
    }
}

public sealed class ImageStoreTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "jeep-img-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task Saves_valid_image_under_a_generated_name()
    {
        var r = await new ImageStore(_dir, 1000).SaveAsync(TestImages.File("Logo.png", TestImages.Png));
        Assert.True(r.Ok);
        Assert.Equal(TestImages.Png, await File.ReadAllBytesAsync(Path.Combine(_dir, r.FileName!)));
    }

    [Fact]
    public async Task Refused_upload_writes_nothing()
    {
        var r = await new ImageStore(_dir, 1000).SaveAsync(TestImages.File("evil.png", TestImages.Html));
        Assert.Equal(ImageUploadRules.NotAnImage, r.Error);
        Assert.False(Directory.Exists(_dir) && Directory.EnumerateFiles(_dir).Any());
    }

    [Fact]
    public async Task Wrong_declared_length_is_caught_after_writing()
    {
        var big = TestImages.Png.Concat(new byte[2000]).ToArray();
        var r = await new ImageStore(_dir, 1000).SaveAsync(new UploadedFile("a.png", 10, () => new MemoryStream(big)));
        Assert.False(r.Ok);
        Assert.Empty(Directory.EnumerateFiles(_dir));
    }
}

public sealed class AdminContentServiceTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "jeep-img-" + Guid.NewGuid().ToString("N"));
    readonly FakeAdminContentRepository _repo = new();
    readonly CountingLayout _layout = new();
    readonly AdminContentService _svc;

    public AdminContentServiceTests() =>
        _svc = new AdminContentService(_repo, new ImageStore(_dir, 1000), _layout, NullLogger<AdminContentService>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Block_keys_map_to_the_legacy_rows_and_columns()
    {
        Assert.Equal(14, ContentBlocks.All.Count);
        Assert.Equal((3, "DesLeft"), (ContentBlocks.Find("video-body")!.HomeId, ContentBlocks.Find("video-body")!.Column));
        Assert.Equal((1, "DesTop1"), (ContentBlocks.Find("FOOTER-VISITOR")!.HomeId, ContentBlocks.Find("footer-visitor")!.Column));
        Assert.Null(ContentBlocks.Find("DesBody; DROP TABLE x"));
        Assert.All(ContentBlocks.All, b => Assert.True(ContentBlocks.IsAllowedColumn(b.Column)));
    }

    [Fact]
    public async Task Saving_a_block_stores_raw_html_and_refreshes_the_cache()
    {
        var block = ContentBlocks.Find("home-body")!;
        Assert.Null(await _svc.SaveBlockAsync(block, "<p>New <b>body</b></p>"));
        Assert.Equal("<p>New <b>body</b></p>", _repo.Home[(1, "DesBody")]);
        Assert.Equal(1, _layout.Invalidations);
        Assert.Equal("<p>New <b>body</b></p>", (await _svc.GetBlockAsync("home-body"))!.Value.Html);
    }

    [Fact]
    public async Task Empty_block_is_refused_with_the_legacy_validator_text()
    {
        Assert.Equal(AdminContentService.EnterText, await _svc.SaveBlockAsync(ContentBlocks.Find("home-body")!, "  "));
        Assert.Equal(0, _layout.Invalidations);
    }

    [Fact]
    public async Task Only_title_rows_2_and_3_can_be_changed_from_main_contact() =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _svc.SaveTitleAsync(1, "x"));

    [Fact]
    public async Task Photo_insert_uses_the_brand_name_as_title()
    {
        var r = await _svc.AddPhotoAsync(TestImages.File("p.jpg", TestImages.Jpeg));
        Assert.True(r.Ok);
        Assert.Equal(("Jeep Angkor Siem Reap", r.FileName), (_repo.Photos[^1].Title, _repo.Photos[^1].FileImage));
    }

    [Fact]
    public async Task Failed_upload_changes_nothing()
    {
        var r = await _svc.ReplaceSlideImageAsync(1, TestImages.File("s.png", TestImages.Html));
        Assert.False(r.Ok);
        Assert.Equal("s1.jpg", _repo.Slides[0].FileImage);
        Assert.Equal(0, _layout.Invalidations);
    }

    [Fact]
    public async Task New_tour_menu_gets_the_legacy_defaults()
    {
        var id = await _svc.AddTourAsync("Sunset Tours");
        var t = _repo.Tours.Single(x => x.Id == id);
        Assert.Equal(("Sunset Tours", "Sunset Tours", "$0.00", "photo.png"), (t.Title, t.TourTitle, t.Tourdes, t.Tourshow));
    }

    [Fact]
    public async Task Tour_menu_with_packages_cannot_be_deleted()
    {
        Assert.Equal(AdminContentService.TourHasPackages, await _svc.DeleteTourAsync(5));
        Assert.Contains(_repo.Tours, t => t.Id == 5);
        Assert.Null(await _svc.DeleteTourAsync(6));
        Assert.DoesNotContain(_repo.Tours, t => t.Id == 6);
    }

    [Fact]
    public async Task New_package_gets_the_legacy_defaults()
    {
        var tour = _repo.Tours[0];
        var id = await _svc.AddPackageAsync(tour, "Sunset jeep");
        var p = _repo.Packages.Single(x => x.Id == id);
        Assert.Equal((5, "Sunset jeep", "1 Day Tours", "t5.jpg", "$0.00", "1 Day Tours"), (p.TourId!.Value, p.Title, p.TourTitle, p.FileImage, p.TourPrice, p.Tourday));
        Assert.Equal(AdminContentService.DefaultPackageHighlights, p.Tourdes);
        Assert.Equal("Default itinerary", p.Tourdetail);
        Assert.Equal("photo.png", p.Tourinexclude);
    }

    [Fact]
    public async Task Package_must_belong_to_the_tour_in_the_url()
    {
        Assert.NotNull(await _svc.GetPackageAsync(5, 10));
        Assert.Null(await _svc.GetPackageAsync(6, 10));
    }

    [Fact]
    public async Task Package_save_resets_tour_title_to_the_menu_title()
    {
        var p = _repo.Packages[0] with { TourTitle = "Old" };
        await _svc.SavePackageAsync(p, "T", "$90", "2 days", "<ul></ul>", "<p>i</p>");
        Assert.Equal(("T", "1 Day Tours", "$90"), (_repo.Packages[0].Title, _repo.Packages[0].TourTitle, _repo.Packages[0].TourPrice));
    }

    [Fact]
    public async Task Package_photos_go_to_the_right_column()
    {
        var r = await _svc.ReplacePackageImageAsync(10, PackageImage.Term, TestImages.File("t.gif", TestImages.Gif));
        Assert.Equal(r.FileName, _repo.Packages[0].Tourterm);
        Assert.Equal("k10.jpg", _repo.Packages[0].FileImage);
    }
}
