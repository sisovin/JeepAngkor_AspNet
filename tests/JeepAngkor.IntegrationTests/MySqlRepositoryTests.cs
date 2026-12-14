using JeepAngkor.Data;
using MySqlConnector;

namespace JeepAngkor.IntegrationTests;

/// <summary>Skipped unless JEEPANGKOR_TEST_CS points at a MySQL database loaded from database/*.sql.</summary>
public sealed class MySqlFactAttribute : FactAttribute
{
    public MySqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("JEEPANGKOR_TEST_CS")))
            Skip = "JEEPANGKOR_TEST_CS is not set (no MySQL test database).";
    }
}

// All tests that use the shared MySQL database run one after another (one inserts rows another one counts).
[Collection("MySql")]
public class MySqlRepositoryTests
{
    static MySqlSiteContentRepository Repo() =>
        new(new MySqlDataSource(Environment.GetEnvironmentVariable("JEEPANGKOR_TEST_CS")!));

    [MySqlFact]
    public async Task Reads_legacy_rows_used_by_the_master_page()
    {
        var repo = Repo();
        Assert.True(await repo.CanConnectAsync());
        Assert.Equal("Jeep Angkor Siem Reap", (await repo.GetTitleAsync(2))?.Title);
        Assert.Equal("https://jeepangkor.com/login", (await repo.GetTitleAsync(3))?.Title);
        Assert.NotNull(await repo.GetHeaderAsync(1));
        Assert.NotNull(await repo.GetHomeAsync(1));
        Assert.Equal(20, (await repo.GetSlidesAsync()).Count);
        Assert.Equal(5, (await repo.GetTourCategoriesAsync()).Count);
    }

    [MySqlFact]
    public async Task Missing_row_returns_null_instead_of_throwing()
    {
        Assert.Null(await Repo().GetHeaderAsync(int.MaxValue));
    }

    [MySqlFact]
    public async Task Reads_tour_rows_like_the_legacy_queries()
    {
        var repo = Repo();
        Assert.Equal("Day Jeep Tours in Siem Reap", (await repo.GetTourCategoryAsync(58))?.Title);
        var items = await repo.GetTourItemsByCategoryAsync(58);
        Assert.Equal([38, 39, 40, 41, 42], items.Select(i => i.Id).Order());
        Assert.All(items, i => Assert.Equal(58, i.TourId));
        var item = (await repo.GetTourItemAsync(38))!;
        Assert.Equal("Angkor Jeep Tour", item.Title);
        Assert.Equal("$80.00", item.TourPrice);
        Assert.Equal(3, (await repo.GetRandomTourItemsAsync(3)).Count);
        Assert.Equal(70, (await repo.GetPhotosAsync()).Count);
        Assert.Null(await repo.GetTourItemAsync(int.MaxValue));
    }

    [MySqlFact]
    public async Task Stores_an_enquiry_with_khmer_text()
    {
        var cs = Environment.GetEnvironmentVariable("JEEPANGKOR_TEST_CS")!;
        var repo = new MySqlEnquiryRepository(new MySqlDataSource(cs));
        var id = await repo.AddAsync(new Core.Enquiries.Enquiry(Core.Enquiries.EnquiryKind.Booking, "Mr.", "សុខ ដារា", "dara@example.com",
            "Cambodia", null, "Siem Reap", new DateOnly(2030, 1, 20), new DateOnly(2030, 1, 21), 2, "<b>hi</b>",
            38, 58, "Angkor Jeep Tour", "$80.00", new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc)));
        await using var cn = new MySqlConnection(cs);
        await cn.OpenAsync();
        try
        {
            await using var cmd = new MySqlCommand("SELECT `full_name`, `message`, `persons`, `arrival_date` FROM `enquiries` WHERE `id` = @id", cn);
            cmd.Parameters.AddWithValue("@id", id);
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                Assert.True(await r.ReadAsync());
                Assert.Equal("សុខ ដារា", r.GetString(0));
                Assert.Equal("<b>hi</b>", r.GetString(1));                // stored as typed; encoded on output
                Assert.Equal(2, r.GetInt32(2));
                Assert.Equal(new DateTime(2030, 1, 20), r.GetDateTime(3));
            }
        }
        finally
        {
            await using var del = new MySqlCommand("DELETE FROM `enquiries` WHERE `id` = @id", cn);
            del.Parameters.AddWithValue("@id", id);
            await del.ExecuteNonQueryAsync();
        }
    }
}
