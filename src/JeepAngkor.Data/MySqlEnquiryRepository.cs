using JeepAngkor.Core.Enquiries;
using MySqlConnector;

namespace JeepAngkor.Data;

/// <summary>Writes to the new `enquiries` table (database/03_enquiries.sql). Parameterized; the web user needs INSERT only.</summary>
public sealed class MySqlEnquiryRepository(MySqlDataSource dataSource) : IEnquiryRepository
{
    public async Task<long> AddAsync(Enquiry enquiry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(enquiry);
        var e = enquiry;
        const string sql = """
            INSERT INTO `enquiries` (`kind`, `title`, `full_name`, `email`, `country`, `subject`, `city`, `arrival_date`,
              `departure_date`, `persons`, `message`, `tour_item_id`, `tour_category_id`, `tour_name`, `tour_price`, `created_utc`)
            VALUES (@kind, @title, @name, @email, @country, @subject, @city, @arrival, @departure, @persons, @message,
              @item, @category, @tourName, @tourPrice, @created)
            """;
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        var p = cmd.Parameters;
        p.AddWithValue("@kind", e.Kind == EnquiryKind.Booking ? "booking" : "contact");
        p.AddWithValue("@title", e.Title);
        p.AddWithValue("@name", e.FullName);
        p.AddWithValue("@email", e.Email);
        p.AddWithValue("@country", e.Country);
        p.AddWithValue("@subject", (object?)e.Subject ?? DBNull.Value);
        p.AddWithValue("@city", (object?)e.City ?? DBNull.Value);
        p.AddWithValue("@arrival", e.ArrivalDate is { } a ? a.ToDateTime(TimeOnly.MinValue) : DBNull.Value);
        p.AddWithValue("@departure", e.DepartureDate is { } d ? d.ToDateTime(TimeOnly.MinValue) : DBNull.Value);
        p.AddWithValue("@persons", (object?)e.Persons ?? DBNull.Value);
        p.AddWithValue("@message", (object?)e.Message ?? DBNull.Value);
        p.AddWithValue("@item", (object?)e.TourItemId ?? DBNull.Value);
        p.AddWithValue("@category", (object?)e.TourCategoryId ?? DBNull.Value);
        p.AddWithValue("@tourName", (object?)e.TourName ?? DBNull.Value);
        p.AddWithValue("@tourPrice", (object?)e.TourPrice ?? DBNull.Value);
        p.AddWithValue("@created", e.CreatedUtc);
        await cmd.ExecuteNonQueryAsync(ct);
        return cmd.LastInsertedId;
    }
}
