using JeepAngkor.Core.Admin;
using JeepAngkor.Data;
using JeepAngkor.UnitTests;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace JeepAngkor.IntegrationTests;

/// <summary>Runs AdminAuthService against the real admin_users table with a throwaway account (removed afterwards).</summary>
// All tests that use the shared MySQL database run one after another (one inserts rows another one counts).
[Collection("MySql")]
public class MySqlAdminUserTests
{
    const string Name = "s4-test@example.invalid";

    [MySqlFact]
    public async Task Account_page_storage_adds_lists_refuses_duplicates_and_deletes_in_mysql()
    {
        const string name = "s4b-test@example.invalid";
        var ds = new MySqlDataSource(Environment.GetEnvironmentVariable("JEEPANGKOR_TEST_CS")!);
        var repo = new MySqlAdminAccountRepository(ds);
        var accounts = new AdminAccountService(repo, TimeProvider.System, Options.Create(new AdminAuthOptions()), NullLogger<AdminAccountService>.Instance);
        var auth = new AdminAuthService(new MySqlAdminUserRepository(ds), TimeProvider.System, Options.Create(new AdminAuthOptions()), NullLogger<AdminAuthService>.Instance);
        await ExecAsync(ds, $"DELETE FROM admin_users WHERE user_name = '{name}'");
        try
        {
            Assert.True((await accounts.AddAsync(0, new() { Email = name, Password = "Bayon Temple 77", ConfirmPassword = "Bayon Temple 77" })).Succeeded);
            Assert.False((await accounts.AddAsync(0, new() { Email = name.ToUpperInvariant(), Password = "Bayon Temple 77", ConfirmPassword = "Bayon Temple 77" })).Succeeded);
            var row = (await repo.ListAsync()).Single(a => a.UserName == name);
            Assert.Equal(AdminPasswordFormat.Pbkdf2, row.Format);
            Assert.True(row.IsApproved);
            Assert.Equal(AdminLoginStatus.Success, (await auth.LoginAsync(name, "Bayon Temple 77")).Status);
            Assert.True(await repo.DeleteAsync(row.Id));
            Assert.False(await repo.DeleteAsync(row.Id));
        }
        finally
        {
            await ExecAsync(ds, $"DELETE FROM admin_users WHERE user_name = '{name}'");
        }
    }

    [MySqlFact]
    public async Task Legacy_login_rehash_lockout_and_password_change_work_in_mysql()
    {
        var ds = new MySqlDataSource(Environment.GetEnvironmentVariable("JEEPANGKOR_TEST_CS")!);
        var repo = new MySqlAdminUserRepository(ds);
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var auth = new AdminAuthService(repo, clock, Options.Create(new AdminAuthOptions()), NullLogger<AdminAuthService>.Instance);

        await ExecAsync(ds, $"DELETE FROM admin_users WHERE user_name = '{Name}'");
        await ExecAsync(ds, $"""
            INSERT INTO admin_users (user_name, legacy_role, is_approved, password_format, password_hash, legacy_salt, security_stamp, created_utc)
            VALUES ('{Name}', 'Customer', 1, 'legacy_sha1', 'SG4w7qo+t1mTNIT0X5fCMk56gQc=', '{FakeAdminUserRepository.Salt}', 'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1', UTC_TIMESTAMP())
            """);
        try
        {
            // Five failures lock the account; the counter starts again from 0.
            for (var i = 0; i < 5; i++)
            {
                Assert.Equal(AdminLoginStatus.Failed, (await auth.LoginAsync(Name, "wrong")).Status);
            }
            var locked = await repo.FindByNameAsync(Name);
            Assert.Equal(0, locked!.FailedCount);
            Assert.Equal(clock.Now.UtcDateTime.AddMinutes(15), locked.LockoutEndUtc);
            Assert.Equal(AdminLoginStatus.LockedOut, (await auth.LoginAsync(Name, "Angkor Jeep 2024!")).Status);

            // After the lockout, the legacy password works once (name compared without case) and is rehashed.
            clock.Now = clock.Now.AddMinutes(16);
            var ok = await auth.LoginAsync("S4-TEST@EXAMPLE.INVALID", " Angkor Jeep 2024! ");
            Assert.Equal(AdminLoginStatus.Success, ok.Status);
            var upgraded = await repo.FindByIdAsync(ok.User!.Id);
            Assert.Equal(AdminPasswordFormat.Pbkdf2, upgraded!.Format);
            Assert.Null(upgraded.LegacySalt);
            Assert.Null(upgraded.LockoutEndUtc);

            // Change password (Khmer text survives utf8mb4) and the old stamp stops working.
            var changed = await auth.ChangePasswordAsync(upgraded.Id, new() { CurrentPassword = "Angkor Jeep 2024!", NewPassword = "ពាក្យសម្ងាត់ថ្មី 2027", ConfirmNewPassword = "ពាក្យសម្ងាត់ថ្មី 2027" });
            Assert.True(changed.Succeeded);
            Assert.False(await auth.IsSessionValidAsync(upgraded.Id, upgraded.SecurityStamp));
            Assert.Equal(AdminLoginStatus.Success, (await auth.LoginAsync(Name, "ពាក្យសម្ងាត់ថ្មី 2027")).Status);
        }
        finally
        {
            await ExecAsync(ds, $"DELETE FROM admin_users WHERE user_name = '{Name}'");
        }
    }

    static async Task ExecAsync(MySqlDataSource ds, string sql)
    {
        await using var cn = await ds.OpenConnectionAsync();
        await using var cmd = new MySqlCommand(sql, cn);
        await cmd.ExecuteNonQueryAsync();
    }
}
