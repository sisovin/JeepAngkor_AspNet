using JeepAngkor.Core.Admin;
using MySqlConnector;

namespace JeepAngkor.Data;

/// <summary>Account page storage on `admin_users`. Parameterized; needs SELECT, INSERT and DELETE.</summary>
public sealed class MySqlAdminAccountRepository(MySqlDataSource dataSource) : IAdminAccountRepository
{
    public async Task<IReadOnlyList<AdminAccountRow>> ListAsync(CancellationToken ct = default)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand("""
            SELECT `id`, `user_name`, `is_approved`, `password_format`, `last_login_utc`
              FROM `admin_users` ORDER BY `user_name`
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<AdminAccountRow>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new AdminAccountRow(
                r.GetInt32(0),
                r.GetString(1),
                r.GetBoolean(2),
                r.GetString(3) == "pbkdf2" ? AdminPasswordFormat.Pbkdf2 : AdminPasswordFormat.LegacySha1,
                r.IsDBNull(4) ? null : DateTime.SpecifyKind(r.GetDateTime(4), DateTimeKind.Utc)));
        }
        return list;
    }

    public async Task<bool> AddAsync(string userName, string pbkdf2Hash, string securityStamp, DateTime nowUtc, CancellationToken ct = default)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand("""
            INSERT INTO `admin_users`
                (`user_name`, `email`, `legacy_role`, `is_approved`, `password_format`, `password_hash`, `legacy_salt`,
                 `security_stamp`, `password_changed_utc`, `created_utc`)
            VALUES (@name, @name, @role, 1, 'pbkdf2', @hash, NULL, @stamp, @now, @now)
            """, cn);
        cmd.Parameters.AddWithValue("@name", userName);
        cmd.Parameters.AddWithValue("@role", AdminAccountService.RoleForNewAccounts);
        cmd.Parameters.AddWithValue("@hash", pbkdf2Hash);
        cmd.Parameters.AddWithValue("@stamp", securityStamp);
        cmd.Parameters.AddWithValue("@now", nowUtc);
        try
        {
            await cmd.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            return false; // ux_admin_users_user_name (case-insensitive collation)
        }
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var cn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new MySqlCommand("DELETE FROM `admin_users` WHERE `id` = @id", cn);
        cmd.Parameters.AddWithValue("@id", id);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }
}
