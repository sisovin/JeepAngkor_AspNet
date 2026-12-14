using JeepAngkor.Core.Admin;
using JeepAngkor.Data;
using MySqlConnector;

namespace JeepAngkor.IntegrationTests;

/// <summary>
/// S5 writes against the real legacy tables. Every changed value is put back and every inserted row is removed,
/// so the throwaway database still reconciles with Access afterwards.
/// </summary>
// All tests that use the shared MySQL database run one after another (one inserts rows another one counts).
[Collection("MySql")]
public class MySqlAdminContentTests
{
    static MySqlDataSource Ds() => new(Environment.GetEnvironmentVariable("JEEPANGKOR_TEST_CS")!);

    static async Task<string?> ScalarAsync(MySqlDataSource ds, string sql)
    {
        await using var cn = await ds.OpenConnectionAsync();
        await using var cmd = new MySqlCommand(sql, cn);
        var v = await cmd.ExecuteScalarAsync();
        return v is null or DBNull ? null : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
    }

    [MySqlFact]
    public async Task Single_row_updates_round_trip_and_keep_the_smtp_password()
    {
        await using var ds = Ds();
        var repo = new MySqlAdminContentRepository(ds);

        var home = (await repo.GetHomeAsync(1))!;
        var header = (await repo.GetHeaderAsync())!;
        var title2 = await repo.GetTitleAsync(2);
        var email = (await repo.GetEmailSettingsAsync())!;
        var pwHash = await ScalarAsync(ds, "SELECT SHA2(`PasswordPort`, 256) FROM `Db_EmailAddress` WHERE `ID` = 1");
        // The mail sender reads the same stored value (compared by hash; the secret is never printed).
        var stored = await repo.GetEmailPasswordAsync();
        Assert.Equal(pwHash?.ToString(), stored is null ? null : Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stored))));
        try
        {
            await repo.SaveHomeColumnAsync(1, "DesFooter1", "<p>ពានរង្វាន់ award</p>");
            Assert.Equal("<p>ពានរង្វាន់ award</p>", (await repo.GetHomeAsync(1))!.DesFooter1);
            Assert.Equal(home.DesBody, (await repo.GetHomeAsync(1))!.DesBody);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repo.SaveHomeColumnAsync(1, "ID", "1"));

            await repo.SaveHeaderContactAsync("test@example.invalid", "012 345 678");
            var h = (await repo.GetHeaderAsync())!;
            Assert.Equal(("test@example.invalid", "012 345 678", header.DesTop), (h.DesTop4, h.DesTop2, h.DesTop));

            await repo.SaveTitleAsync(2, "Brand ខ្មែរ");
            Assert.Equal("Brand ខ្មែរ", await repo.GetTitleAsync(2));

            await repo.SaveEmailSettingsAsync(email with { MailServer = "smtp.example.invalid" }, null);
            Assert.Equal("smtp.example.invalid", (await repo.GetEmailSettingsAsync())!.MailServer);
            Assert.Equal(pwHash, await ScalarAsync(ds, "SELECT SHA2(`PasswordPort`, 256) FROM `Db_EmailAddress` WHERE `ID` = 1"));
        }
        finally
        {
            await repo.SaveHomeColumnAsync(1, "DesFooter1", home.DesFooter1);
            await repo.SaveHeaderContactAsync(header.DesTop4, header.DesTop2);
            await repo.SaveTitleAsync(2, title2);
            await repo.SaveEmailSettingsAsync(email, null);
        }
    }

    [MySqlFact]
    public async Task Slides_photos_tours_and_packages_insert_update_delete()
    {
        await using var ds = Ds();
        var repo = new MySqlAdminContentRepository(ds);
        int? slide = null, photo = null, tour = null, package = null;
        try
        {
            slide = await repo.AddSlideAsync("s5-test-0000aaaa.png", "Slide ខ្មែរ", "alt");
            await repo.SaveSlideTextAsync(slide.Value, "T2", "A2");
            await repo.SaveSlideImageAsync(slide.Value, "s5-test-0000bbbb.png");
            Assert.Equal(new Core.Content.SlideRow(slide.Value, "s5-test-0000bbbb.png", "T2", "A2"), await repo.GetSlideAsync(slide.Value));

            photo = await repo.AddPhotoAsync("s5-test-0000cccc.jpg", "Brand");
            await repo.SavePhotoImageAsync(photo.Value, "s5-test-0000dddd.jpg");
            Assert.Equal("s5-test-0000dddd.jpg", (await repo.GetPhotoAsync(photo.Value))!.FileImage);

            tour = await repo.AddTourAsync("S5 Test Tours");
            var t = (await repo.GetTourAsync(tour.Value))!;
            Assert.Equal(("S5 Test Tours", "S5 Test Tours", "$0.00", "photo.png", "a", "a"), (t.Title, t.TourTitle, t.Tourdes, t.Tourshow, t.ShowHome, t.ShowNumber));
            await repo.SaveTourAsync(tour.Value, "S5 Renamed", "$10");
            await repo.SaveTourImageAsync(tour.Value, "s5-test-0000eeee.png");
            t = (await repo.GetTourAsync(tour.Value))!;
            Assert.Equal(("S5 Renamed", "S5 Renamed", "$10", "s5-test-0000eeee.png"), (t.Title, t.TourTitle, t.Tourdes, t.Tourshow));

            package = await repo.AddPackageAsync(new PackageRow(0, tour, "Pkg", "S5 Renamed", "x.png", "$0.00", "S5 Renamed",
                "<ul><li>a</li></ul>", "<p>d</p>", "photo.png", "photo.png", "photo.png", "photo.png"));
            await repo.SavePackageDetailAsync(package.Value, "Pkg 2", "S5 Renamed", "$99", "2 days", "<ul></ul>", "<p>ថ្ងៃ</p>");
            await repo.SavePackageImageAsync(package.Value, PackageImage.InExclude, "s5-test-0000ffff.png");
            var p = (await repo.GetPackageAsync(package.Value))!;
            Assert.Equal((tour, "Pkg 2", "$99", "2 days", "<p>ថ្ងៃ</p>", "s5-test-0000ffff.png", "photo.png"),
                (p.TourId, p.Title, p.TourPrice, p.Tourday, p.Tourdetail, p.Tourinexclude, p.Tourstart));
            Assert.Equal("a", await ScalarAsync(ds, $"SELECT `Tourshow` FROM `Db_Tourlist` WHERE `ID` = {package.Value}"));
            Assert.Single(await repo.GetPackagesAsync(tour.Value));
        }
        finally
        {
            if (package is { } pk) await repo.DeletePackageAsync(pk);
            if (tour is { } tr) await repo.DeleteTourAsync(tr);
            if (photo is { } ph) await repo.DeletePhotoAsync(ph);
            if (slide is { } sl) await repo.DeleteSlideAsync(sl);
        }
        Assert.Null(await repo.GetSlideAsync(slide!.Value));
        Assert.Null(await repo.GetTourAsync(tour!.Value));
    }
}
