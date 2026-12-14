using System.Data.Common;
using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Content;
using MySqlConnector;

namespace JeepAngkor.Data;

/// <summary>
/// The admin writes of the legacy saved queries (Db_Home_Update_Body, Db_slideshow_Insert, Db_Tourlist_Updatedetail, …).
/// Values are always parameters; table and column names are constants or come from a fixed allowlist.
/// The web user needs SELECT, INSERT, UPDATE, DELETE on these legacy tables.
/// </summary>
public sealed class MySqlAdminContentRepository(MySqlDataSource dataSource) : IAdminContentRepository
{
    // ---- Db_Home ----

    public Task<HomeRow?> GetHomeAsync(int id, CancellationToken ct = default) =>
        SingleAsync("SELECT `ID`, `DesTop`, `DesLeft`, `DesBody`, `DesFooter`, `DesTop1`, `DesLeft1`, `DesBody1`, `DesFooter1` FROM `Db_Home` WHERE `ID` = @id",
            r => new HomeRow(r.GetInt32(0), S(r, 1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), S(r, 6), S(r, 7), S(r, 8)), ct, ("@id", id));

    public Task SaveHomeColumnAsync(int id, string column, string? html, CancellationToken ct = default)
    {
        if (!ContentBlocks.IsAllowedColumn(column))
        {
            throw new ArgumentOutOfRangeException(nameof(column));
        }
        return ExecAsync($"UPDATE `Db_Home` SET `{column}` = @v WHERE `ID` = @id", ct, ("@id", id), ("@v", html));
    }

    // ---- Db_Header row 1: DesTop = logo, DesTop1 = favicon, DesTop2 = phone, DesTop4 = e-mail ----

    public Task<HeaderRow?> GetHeaderAsync(CancellationToken ct = default) =>
        SingleAsync("SELECT `ID`, `DesTop`, `DesTop1`, `DesTop2`, `DesTop3`, `DesTop4`, `DesTop5` FROM `Db_Header` WHERE `ID` = 1",
            r => new HeaderRow(r.GetInt32(0), S(r, 1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), S(r, 6)), ct);

    public Task SaveHeaderImageAsync(HeaderImage image, string fileName, CancellationToken ct = default) =>
        ExecAsync(image == HeaderImage.Logo
            ? "UPDATE `Db_Header` SET `DesTop` = @v WHERE `ID` = 1"
            : "UPDATE `Db_Header` SET `DesTop1` = @v WHERE `ID` = 1", ct, ("@v", fileName));

    public Task SaveHeaderContactAsync(string? email, string? phone, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Db_Header` SET `DesTop4` = @e, `DesTop2` = @p WHERE `ID` = 1", ct, ("@e", email), ("@p", phone));

    // ---- Tbl_Title, Db_Keyword, Db_Description ----

    public Task<string?> GetTitleAsync(int id, CancellationToken ct = default) =>
        SingleAsync("SELECT `Title` FROM `Tbl_Title` WHERE `ID` = @id", r => S(r, 0), ct, ("@id", id));

    public Task SaveTitleAsync(int id, string? title, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Tbl_Title` SET `Title` = @v WHERE `ID` = @id", ct, ("@id", id), ("@v", title));

    public Task<string?> GetKeywordAsync(CancellationToken ct = default) =>
        SingleAsync("SELECT `Description` FROM `Db_Keyword` WHERE `ID` = 1", r => S(r, 0), ct);

    public Task SaveKeywordAsync(string? keywords, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Db_Keyword` SET `Description` = @v WHERE `ID` = 1", ct, ("@v", keywords));

    public Task<string?> GetDescriptionAsync(CancellationToken ct = default) =>
        SingleAsync("SELECT `Description` FROM `Db_Description` WHERE `ID` = 1", r => S(r, 0), ct);

    public Task SaveDescriptionAsync(string? description, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Db_Description` SET `Description` = @v WHERE `ID` = 1", ct, ("@v", description));

    // ---- Db_EmailAddress row 1 (the password is never sent to a page; only the mail sender reads it) ----

    public Task<EmailSettings?> GetEmailSettingsAsync(CancellationToken ct = default) =>
        SingleAsync("""
            SELECT `EmailAddressPort`, `MailServer`, `Emailnumber`, `Emailssl`, `EmailCustomer`, `Emailinfo`, `EmailCustomers`,
                   (`PasswordPort` IS NOT NULL AND `PasswordPort` <> '')
              FROM `Db_EmailAddress` WHERE `ID` = 1
            """, r => new EmailSettings(S(r, 0), S(r, 1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), S(r, 6), r.GetInt64(7) == 1), ct);

    public Task<string?> GetEmailPasswordAsync(CancellationToken ct = default) =>
        SingleAsync("SELECT `PasswordPort` FROM `Db_EmailAddress` WHERE `ID` = 1", r => S(r, 0), ct);

    public Task SaveEmailSettingsAsync(EmailSettings settings, string? password, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ExecAsync("""
            UPDATE `Db_EmailAddress`
               SET `EmailAddressPort` = @a, `MailServer` = @s, `Emailnumber` = @n, `Emailssl` = @ssl,
                   `EmailCustomer` = @c, `Emailinfo` = @info, `EmailCustomers` = @customers,
                   `PasswordPort` = COALESCE(@pw, `PasswordPort`)
             WHERE `ID` = 1
            """, ct, ("@a", settings.EmailAddressPort), ("@s", settings.MailServer), ("@n", settings.Emailnumber), ("@ssl", settings.Emailssl),
            ("@c", settings.EmailCustomer), ("@info", settings.Emailinfo), ("@customers", settings.EmailCustomers), ("@pw", password));
    }

    // ---- Db_slideshow ----

    static SlideRow MapSlide(DbDataReader r) => new(r.GetInt32(0), S(r, 1), S(r, 2), S(r, 3));

    public Task<IReadOnlyList<SlideRow>> GetSlidesAsync(CancellationToken ct = default) =>
        ListAsync("SELECT `ID`, `FileImage`, `Title`, `alt` FROM `Db_slideshow` ORDER BY `ID`", MapSlide, ct);

    public Task<SlideRow?> GetSlideAsync(int id, CancellationToken ct = default) =>
        SingleAsync("SELECT `ID`, `FileImage`, `Title`, `alt` FROM `Db_slideshow` WHERE `ID` = @id", MapSlide, ct, ("@id", id));

    public Task<int> AddSlideAsync(string fileImage, string? title, string? alt, CancellationToken ct = default) =>
        InsertAsync("INSERT INTO `Db_slideshow` (`FileImage`, `Title`, `alt`) VALUES (@f, @t, @a)", ct, ("@f", fileImage), ("@t", title), ("@a", alt));

    public Task SaveSlideTextAsync(int id, string? title, string? alt, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Db_slideshow` SET `Title` = @t, `alt` = @a WHERE `ID` = @id", ct, ("@id", id), ("@t", title), ("@a", alt));

    public Task SaveSlideImageAsync(int id, string fileImage, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Db_slideshow` SET `FileImage` = @f WHERE `ID` = @id", ct, ("@id", id), ("@f", fileImage));

    public Task DeleteSlideAsync(int id, CancellationToken ct = default) =>
        ExecAsync("DELETE FROM `Db_slideshow` WHERE `ID` = @id", ct, ("@id", id));

    // ---- Db_Photo ----

    static PhotoRow MapPhoto(DbDataReader r) => new(r.GetInt32(0), S(r, 1), S(r, 2));

    public Task<IReadOnlyList<PhotoRow>> GetPhotosAsync(CancellationToken ct = default) =>
        ListAsync("SELECT `ID`, `FileImage`, `Title` FROM `Db_Photo` ORDER BY `ID`", MapPhoto, ct);

    public Task<PhotoRow?> GetPhotoAsync(int id, CancellationToken ct = default) =>
        SingleAsync("SELECT `ID`, `FileImage`, `Title` FROM `Db_Photo` WHERE `ID` = @id", MapPhoto, ct, ("@id", id));

    public Task<int> AddPhotoAsync(string fileImage, string? title, CancellationToken ct = default) =>
        InsertAsync("INSERT INTO `Db_Photo` (`FileImage`, `Title`) VALUES (@f, @t)", ct, ("@f", fileImage), ("@t", title));

    public Task SavePhotoImageAsync(int id, string fileImage, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Db_Photo` SET `FileImage` = @f WHERE `ID` = @id", ct, ("@id", id), ("@f", fileImage));

    public Task DeletePhotoAsync(int id, CancellationToken ct = default) =>
        ExecAsync("DELETE FROM `Db_Photo` WHERE `ID` = @id", ct, ("@id", id));

    // ---- Db_Tour ----

    const string TourColumns = "`ID`, `Title`, `TourTitle`, `Tourdes`, `Tourshow`, `showhome`, `shownumber`";

    static TourCategoryRow MapTour(DbDataReader r) => new(r.GetInt32(0), S(r, 1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), S(r, 6));

    public Task<IReadOnlyList<TourCategoryRow>> GetToursAsync(CancellationToken ct = default) =>
        ListAsync($"SELECT {TourColumns} FROM `Db_Tour` ORDER BY `ID`", MapTour, ct);

    public Task<TourCategoryRow?> GetTourAsync(int id, CancellationToken ct = default) =>
        SingleAsync($"SELECT {TourColumns} FROM `Db_Tour` WHERE `ID` = @id", MapTour, ct, ("@id", id));

    public Task<int> AddTourAsync(string title, CancellationToken ct = default) =>
        InsertAsync("""
            INSERT INTO `Db_Tour` (`Title`, `TourTitle`, `Tourdes`, `Tourshow`, `showhome`, `shownumber`)
            VALUES (@t, @t, '$0.00', 'photo.png', 'a', 'a')
            """, ct, ("@t", title));

    public Task SaveTourAsync(int id, string title, string? tourdes, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Db_Tour` SET `Title` = @t, `TourTitle` = @t, `Tourdes` = @d WHERE `ID` = @id", ct, ("@id", id), ("@t", title), ("@d", tourdes));

    public Task SaveTourImageAsync(int id, string fileImage, CancellationToken ct = default) =>
        ExecAsync("UPDATE `Db_Tour` SET `Tourshow` = @f WHERE `ID` = @id", ct, ("@id", id), ("@f", fileImage));

    public Task DeleteTourAsync(int id, CancellationToken ct = default) =>
        ExecAsync("DELETE FROM `Db_Tour` WHERE `ID` = @id", ct, ("@id", id));

    // ---- Db_Tourlist ----

    const string PackageColumns =
        "`ID`, `tour_id`, `Title`, `TourTitle`, `FileImage`, `TourPrice`, `Tourday`, `Tourdes`, `Tourdetail`, `Tourstart`, `Tourend`, `Tourterm`, `Tourinexclude`";

    static PackageRow MapPackage(DbDataReader r) => new(
        r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), S(r, 6),
        S(r, 7), S(r, 8), S(r, 9), S(r, 10), S(r, 11), S(r, 12));

    // Db_Tourlist_SelectIDupdate (no ORDER BY in Access; ID order is what Access returned in practice).
    public Task<IReadOnlyList<PackageRow>> GetPackagesAsync(int tourId, CancellationToken ct = default) =>
        ListAsync($"SELECT {PackageColumns} FROM `Db_Tourlist` WHERE `tour_id` = @id ORDER BY `ID`", MapPackage, ct, ("@id", tourId));

    public Task<PackageRow?> GetPackageAsync(int id, CancellationToken ct = default) =>
        SingleAsync($"SELECT {PackageColumns} FROM `Db_Tourlist` WHERE `ID` = @id", MapPackage, ct, ("@id", id));

    public Task<int> AddPackageAsync(PackageRow package, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        var p = package;
        return InsertAsync("""
            INSERT INTO `Db_Tourlist` (`tour_id`, `Title`, `TourTitle`, `FileImage`, `TourPrice`, `Tourday`, `Tourdes`, `Tourdetail`,
              `Tourstart`, `Tourend`, `Tourterm`, `Tourinexclude`, `Tourshow`)
            VALUES (@tour, @title, @tourTitle, @file, @price, @day, @des, @detail, @start, @end, @term, @inex, 'a')
            """, ct, ("@tour", p.TourId), ("@title", p.Title), ("@tourTitle", p.TourTitle), ("@file", p.FileImage), ("@price", p.TourPrice),
            ("@day", p.Tourday), ("@des", p.Tourdes), ("@detail", p.Tourdetail), ("@start", p.Tourstart), ("@end", p.Tourend),
            ("@term", p.Tourterm), ("@inex", p.Tourinexclude));
    }

    public Task SavePackageDetailAsync(int id, string? title, string? tourTitle, string? price, string? tourday, string? tourdes, string? tourdetail, CancellationToken ct = default) =>
        ExecAsync("""
            UPDATE `Db_Tourlist` SET `Title` = @title, `TourTitle` = @tourTitle, `TourPrice` = @price, `Tourday` = @day,
                   `Tourdes` = @des, `Tourdetail` = @detail
             WHERE `ID` = @id
            """, ct, ("@id", id), ("@title", title), ("@tourTitle", tourTitle), ("@price", price), ("@day", tourday), ("@des", tourdes), ("@detail", tourdetail));

    public Task SavePackageImageAsync(int id, PackageImage image, string fileImage, CancellationToken ct = default)
    {
        var column = image switch
        {
            PackageImage.Main => "FileImage",
            PackageImage.Start => "Tourstart",
            PackageImage.End => "Tourend",
            PackageImage.Term => "Tourterm",
            PackageImage.InExclude => "Tourinexclude",
            _ => throw new ArgumentOutOfRangeException(nameof(image)),
        };
        return ExecAsync($"UPDATE `Db_Tourlist` SET `{column}` = @f WHERE `ID` = @id", ct, ("@id", id), ("@f", fileImage));
    }

    public Task DeletePackageAsync(int id, CancellationToken ct = default) =>
        ExecAsync("DELETE FROM `Db_Tourlist` WHERE `ID` = @id", ct, ("@id", id));

    // ---- helpers ----

    static string? S(DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    static void Add(MySqlCommand cmd, (string Name, object? Value)[] ps)
    {
        foreach (var (name, value) in ps)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
    }

    async Task<T?> SingleAsync<T>(string sql, Func<DbDataReader, T> map, CancellationToken ct, params (string, object?)[] ps)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        Add(cmd, ps);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? map(r) : default;
    }

    async Task<IReadOnlyList<T>> ListAsync<T>(string sql, Func<DbDataReader, T> map, CancellationToken ct, params (string, object?)[] ps)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        Add(cmd, ps);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<T>();
        while (await r.ReadAsync(ct))
        {
            list.Add(map(r));
        }
        return list;
    }

    async Task ExecAsync(string sql, CancellationToken ct, params (string, object?)[] ps)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        Add(cmd, ps);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    async Task<int> InsertAsync(string sql, CancellationToken ct, params (string, object?)[] ps)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        Add(cmd, ps);
        await cmd.ExecuteNonQueryAsync(ct);
        return checked((int)cmd.LastInsertedId);
    }
}
