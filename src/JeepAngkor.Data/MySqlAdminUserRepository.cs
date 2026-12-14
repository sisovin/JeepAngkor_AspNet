using JeepAngkor.Core.Admin;
using MySqlConnector;

namespace JeepAngkor.Data;

/// <summary>Reads and updates `admin_users` (database/04_admin_users.sql). Parameterized; the web user needs SELECT and UPDATE.</summary>
public sealed class MySqlAdminUserRepository(MySqlDataSource dataSource) : IAdminUserRepository
{
    const string Columns = """
        `id`, `user_name`, `legacy_role`, `is_approved`, `password_format`, `password_hash`, `legacy_salt`,
        `failed_count`, `lockout_end_utc`, `security_stamp`
        """;

    // utf8mb4_unicode_ci makes this comparison ignore case, like the legacy Access query.
    public Task<AdminUser?> FindByNameAsync(string userName, CancellationToken ct = default) =>
        FindAsync($"SELECT {Columns} FROM `admin_users` WHERE `user_name` = @v LIMIT 1", userName, ct);

    public Task<AdminUser?> FindByIdAsync(int id, CancellationToken ct = default) =>
        FindAsync($"SELECT {Columns} FROM `admin_users` WHERE `id` = @v", id, ct);

    public Task RecordFailureAsync(int id, int maxFailures, DateTime lockoutEndUtc, CancellationToken ct = default) =>
        // One statement, so two wrong passwords at the same moment both count. MySQL applies the SET list left to right:
        // the lockout test reads the old counter, then the counter is updated.
        ExecuteAsync("""
            UPDATE `admin_users`
               SET `lockout_end_utc` = CASE WHEN `failed_count` + 1 >= @max THEN @until ELSE `lockout_end_utc` END,
                   `failed_count`    = CASE WHEN `failed_count` + 1 >= @max THEN 0 ELSE `failed_count` + 1 END
             WHERE `id` = @id
            """, ct, ("@id", id), ("@max", maxFailures), ("@until", lockoutEndUtc));

    public Task RecordSuccessAsync(int id, DateTime nowUtc, CancellationToken ct = default) =>
        ExecuteAsync("UPDATE `admin_users` SET `failed_count` = 0, `lockout_end_utc` = NULL, `last_login_utc` = @now WHERE `id` = @id",
            ct, ("@id", id), ("@now", nowUtc));

    public Task UpgradeHashAsync(int id, string pbkdf2Hash, CancellationToken ct = default) =>
        ExecuteAsync("""
            UPDATE `admin_users` SET `password_format` = 'pbkdf2', `password_hash` = @hash, `legacy_salt` = NULL
             WHERE `id` = @id AND `password_format` = 'legacy_sha1'
            """, ct, ("@id", id), ("@hash", pbkdf2Hash));

    public Task SetPasswordAsync(int id, string pbkdf2Hash, string securityStamp, DateTime nowUtc, CancellationToken ct = default) =>
        ExecuteAsync("""
            UPDATE `admin_users`
               SET `password_format` = 'pbkdf2', `password_hash` = @hash, `legacy_salt` = NULL,
                   `security_stamp` = @stamp, `password_changed_utc` = @now, `failed_count` = 0, `lockout_end_utc` = NULL
             WHERE `id` = @id
            """, ct, ("@id", id), ("@hash", pbkdf2Hash), ("@stamp", securityStamp), ("@now", nowUtc));

    async Task<AdminUser?> FindAsync(string sql, object value, CancellationToken ct)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@v", value);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
        {
            return null;
        }
        return new AdminUser(
            r.GetInt32(0),
            r.GetString(1),
            r.IsDBNull(2) ? null : r.GetString(2),
            r.GetBoolean(3),
            r.GetString(4) == "pbkdf2" ? AdminPasswordFormat.Pbkdf2 : AdminPasswordFormat.LegacySha1,
            r.GetString(5),
            r.IsDBNull(6) ? null : r.GetString(6),
            r.GetInt32(7),
            r.IsDBNull(8) ? null : DateTime.SpecifyKind(r.GetDateTime(8), DateTimeKind.Utc),
            r.GetString(9));
    }

    async Task ExecuteAsync(string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand(sql, cn);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
