using System.Data.Common;
using JeepAngkor.Core.Content;
using MySqlConnector;

namespace JeepAngkor.Data;

/// <summary>
/// Replaces the legacy Access saved queries (Db_Title_SelectOne, Db_Header_SelectOne, …).
/// Every value from outside is a MySqlParameter; table and column names are constants.
/// </summary>
public sealed class MySqlSiteContentRepository(MySqlDataSource dataSource) : ISiteContentRepository, ITourRepository
{
    const string TourItemColumns =
        "`ID`, `tour_id`, `Title`, `TourTitle`, `FileImage`, `TourPrice`, `Tourday`, `Tourdes`, `Tourdetail`, `Tourstart`, `Tourend`, `Tourterm`, `Tourinexclude`";

    static TourItemRow MapTourItem(DbDataReader r) => new(
        r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), Str(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6),
        Str(r, 7), Str(r, 8), Str(r, 9), Str(r, 10), Str(r, 11), Str(r, 12));

    // Db_tour_SelectOne
    public Task<TourCategoryRow?> GetTourCategoryAsync(int id, CancellationToken ct = default) =>
        QuerySingleAsync("SELECT `ID`, `Title`, `TourTitle`, `Tourdes`, `Tourshow`, `showhome`, `shownumber` FROM `Db_Tour` WHERE `ID` = @id", id,
            r => new TourCategoryRow(r.GetInt32(0), Str(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6)), ct);

    // Db_Tourlist_SelectOne
    public Task<TourItemRow?> GetTourItemAsync(int id, CancellationToken ct = default) =>
        QuerySingleAsync($"SELECT {TourItemColumns} FROM `Db_Tourlist` WHERE `ID` = @id", id, MapTourItem, ct);

    // Db_Tourlist_SelectID: legacy ORDER BY Rnd(...) = random order on every request.
    public Task<IReadOnlyList<TourItemRow>> GetTourItemsByCategoryAsync(int tourId, CancellationToken ct = default) =>
        QueryListAsync($"SELECT {TourItemColumns} FROM `Db_Tourlist` WHERE `tour_id` = @id ORDER BY RAND()", MapTourItem, ct, tourId);

    // Db_Tourlist_SelectAll: SELECT TOP 3 … ORDER BY Rnd(...) = 3 random items from all categories.
    public Task<IReadOnlyList<TourItemRow>> GetRandomTourItemsAsync(int count, CancellationToken ct = default) =>
        QueryListAsync($"SELECT {TourItemColumns} FROM `Db_Tourlist` ORDER BY RAND() LIMIT @id", MapTourItem, ct, count);

    public Task<TitleRow?> GetTitleAsync(int id, CancellationToken ct = default) =>
        QuerySingleAsync("SELECT `ID`, `Title` FROM `Tbl_Title` WHERE `ID` = @id", id,
            r => new TitleRow(r.GetInt32(0), Str(r, 1)), ct);

    public async Task<string?> GetKeywordAsync(int id, CancellationToken ct = default) =>
        await QuerySingleAsync("SELECT `Description` FROM `Db_Keyword` WHERE `ID` = @id", id, r => Str(r, 0), ct);

    public async Task<string?> GetDescriptionAsync(int id, CancellationToken ct = default) =>
        await QuerySingleAsync("SELECT `Description` FROM `Db_Description` WHERE `ID` = @id", id, r => Str(r, 0), ct);

    public Task<HeaderRow?> GetHeaderAsync(int id, CancellationToken ct = default) =>
        QuerySingleAsync(
            "SELECT `ID`, `DesTop`, `DesTop1`, `DesTop2`, `DesTop3`, `DesTop4`, `DesTop5` FROM `Db_Header` WHERE `ID` = @id", id,
            r => new HeaderRow(r.GetInt32(0), Str(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6)), ct);

    public Task<HomeRow?> GetHomeAsync(int id, CancellationToken ct = default) =>
        QuerySingleAsync(
            "SELECT `ID`, `DesTop`, `DesLeft`, `DesBody`, `DesFooter`, `DesTop1`, `DesLeft1`, `DesBody1`, `DesFooter1` FROM `Db_Home` WHERE `ID` = @id", id,
            r => new HomeRow(r.GetInt32(0), Str(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6), Str(r, 7), Str(r, 8)), ct);

    public Task<IReadOnlyList<SlideRow>> GetSlidesAsync(CancellationToken ct = default) =>
        QueryListAsync("SELECT `ID`, `FileImage`, `Title`, `alt` FROM `Db_slideshow` ORDER BY `ID`",
            r => new SlideRow(r.GetInt32(0), Str(r, 1), Str(r, 2), Str(r, 3)), ct);

    public Task<IReadOnlyList<TourCategoryRow>> GetTourCategoriesAsync(CancellationToken ct = default) =>
        QueryListAsync("SELECT `ID`, `Title`, `TourTitle`, `Tourdes`, `Tourshow`, `showhome`, `shownumber` FROM `Db_Tour` ORDER BY `ID`",
            r => new TourCategoryRow(r.GetInt32(0), Str(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6)), ct);

    public Task<IReadOnlyList<PhotoRow>> GetPhotosAsync(CancellationToken ct = default) =>
        QueryListAsync("SELECT `ID`, `FileImage`, `Title` FROM `Db_Photo` ORDER BY `ID`",
            r => new PhotoRow(r.GetInt32(0), Str(r, 1), Str(r, 2)), ct);

    public async Task<bool> CanConnectAsync(CancellationToken ct = default)
    {
        try
        {
            await using var cn = await dataSource.OpenConnectionAsync(ct);
            await using var cmd = new MySqlCommand("SELECT 1", cn);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture) == 1;
        }
        catch (MySqlException)
        {
            return false;
        }
    }

    static string? Str(DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    async Task<T?> QuerySingleAsync<T>(string sql, int id, Func<DbDataReader, T> map, CancellationToken ct)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? map(r) : default;
    }

    async Task<IReadOnlyList<T>> QueryListAsync<T>(string sql, Func<DbDataReader, T> map, CancellationToken ct, int? id = null)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        if (id is { } v) cmd.Parameters.AddWithValue("@id", v);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<T>();
        while (await r.ReadAsync(ct)) list.Add(map(r));
        return list;
    }
}
