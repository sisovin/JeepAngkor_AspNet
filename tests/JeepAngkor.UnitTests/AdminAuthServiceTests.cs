using JeepAngkor.Core.Admin;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JeepAngkor.UnitTests;

public class AdminAuthServiceTests
{
    const string Pass = "Angkor Jeep 2024!";
    readonly FakeAdminUserRepository _repo = new();
    readonly MutableClock _clock = new(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
    readonly AdminAuthService _auth;

    public AdminAuthServiceTests() =>
        _auth = new AdminAuthService(_repo, _clock, Options.Create(new AdminAuthOptions()), NullLogger<AdminAuthService>.Instance);

    [Theory]
    // Expected values computed independently: base64(sha1(base64decode(salt) + password.encode("utf-16-le"))) in Python.
    [InlineData("Angkor Jeep 2024!", "SG4w7qo+t1mTNIT0X5fCMk56gQc=")]
    [InlineData("សួស្ដី123", "RFcfAissOS4hHWIBGODEzyZjC9o=")]
    public void Legacy_hash_matches_the_access_membership_provider(string password, string expected) =>
        Assert.Equal(expected, LegacyPasswordHash.Compute(password, FakeAdminUserRepository.Salt));

    [Fact]
    public async Task Legacy_password_signs_in_once_then_is_stored_as_pbkdf2()
    {
        _repo.AddLegacy();

        var first = await _auth.LoginAsync("owner@example.com", Pass);
        Assert.Equal(AdminLoginStatus.Success, first.Status);
        var stored = _repo.Users[1];
        Assert.Equal(AdminPasswordFormat.Pbkdf2, stored.Format);
        Assert.Null(stored.LegacySalt);
        Assert.StartsWith("AQAAAA", stored.PasswordHash, StringComparison.Ordinal);   // PasswordHasher V3 marker
        Assert.Equal("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1", stored.SecurityStamp);       // rehash keeps the session
        Assert.Equal(_clock.Now.UtcDateTime, _repo.LastLoginUtc);

        Assert.Equal(AdminLoginStatus.Success, (await _auth.LoginAsync("owner@example.com", Pass)).Status);
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("owner@example.com", "wrong password")).Status);
    }

    [Fact]
    public async Task User_name_and_password_are_trimmed_like_the_legacy_provider()
    {
        _repo.AddLegacy();
        Assert.Equal(AdminLoginStatus.Success, (await _auth.LoginAsync("  OWNER@example.com ", "  " + Pass + "\t")).Status);
    }

    [Theory]
    [InlineData(null, Pass)]
    [InlineData("owner@example.com", null)]
    [InlineData("   ", Pass)]
    [InlineData("owner@example.com", "   ")]
    public async Task Empty_values_fail(string? name, string? pass)
    {
        _repo.AddLegacy();
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync(name, pass)).Status);
        Assert.Equal(0, _repo.Users[1].FailedCount);
    }

    [Fact]
    public async Task Too_long_values_fail_without_counting()
    {
        _repo.AddLegacy();
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("owner@example.com", new string('x', 129))).Status);
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync(new string('x', 256), Pass)).Status);
        Assert.Equal(0, _repo.Users[1].FailedCount);
    }

    [Fact]
    public async Task Unknown_or_unapproved_users_fail()
    {
        _repo.AddLegacy(1, "owner@example.com", approved: false);
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("nobody@example.com", Pass)).Status);
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("owner@example.com", Pass)).Status);
        Assert.Equal(AdminPasswordFormat.LegacySha1, _repo.Users[1].Format);
    }

    [Fact]
    public async Task Five_failures_lock_the_account_for_15_minutes()
    {
        _repo.AddLegacy();
        for (var i = 1; i <= 4; i++)
        {
            Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("owner@example.com", "wrong " + i)).Status);
            Assert.Equal(i, _repo.Users[1].FailedCount);
        }
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("owner@example.com", "wrong 5")).Status);
        Assert.Equal(_clock.Now.UtcDateTime.AddMinutes(15), _repo.Users[1].LockoutEndUtc);

        // Even the right password is refused while locked, and the hash is not upgraded.
        Assert.Equal(AdminLoginStatus.LockedOut, (await _auth.LoginAsync("owner@example.com", Pass)).Status);
        _clock.Now = _clock.Now.AddMinutes(14).AddSeconds(59);
        Assert.Equal(AdminLoginStatus.LockedOut, (await _auth.LoginAsync("owner@example.com", Pass)).Status);
        Assert.Equal(AdminPasswordFormat.LegacySha1, _repo.Users[1].Format);

        _clock.Now = _clock.Now.AddSeconds(1);
        Assert.Equal(AdminLoginStatus.Success, (await _auth.LoginAsync("owner@example.com", Pass)).Status);
        Assert.Null(_repo.Users[1].LockoutEndUtc);
        Assert.Equal(0, _repo.Users[1].FailedCount);
    }

    [Fact]
    public async Task Success_resets_the_failure_counter()
    {
        _repo.AddLegacy();
        await _auth.LoginAsync("owner@example.com", "wrong");
        await _auth.LoginAsync("owner@example.com", "wrong");
        await _auth.LoginAsync("owner@example.com", Pass);
        Assert.Equal(0, _repo.Users[1].FailedCount);
    }

    [Fact]
    public async Task Damaged_legacy_salt_is_a_failed_login_not_an_error()
    {
        _repo.Users[1] = _repo.AddLegacy() with { LegacySalt = "not base64!" };
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("owner@example.com", Pass)).Status);
    }

    [Fact]
    public async Task Change_password_needs_10_characters_and_the_current_password()
    {
        _repo.AddLegacy();
        var shortPw = await _auth.ChangePasswordAsync(1, new() { CurrentPassword = Pass, NewPassword = "123456789", ConfirmNewPassword = "123456789" });
        Assert.False(shortPw.Succeeded);
        Assert.Equal("The new password must be at least 10 characters long.", shortPw.Error);

        var wrong = await _auth.ChangePasswordAsync(1, new() { CurrentPassword = "nope", NewPassword = "a much longer one", ConfirmNewPassword = "a much longer one" });
        Assert.False(wrong.Succeeded);
        Assert.Equal("Password incorrect or New Password invalid.", wrong.Error);
        Assert.Equal(1, _repo.Users[1].FailedCount);
    }

    [Fact]
    public async Task Change_password_replaces_the_hash_and_ends_old_sessions()
    {
        var before = _repo.AddLegacy();
        var result = await _auth.ChangePasswordAsync(1, new() { CurrentPassword = Pass, NewPassword = "ស្វាគមន៍ jeep 2027", ConfirmNewPassword = "ស្វាគមន៍ jeep 2027" });

        Assert.True(result.Succeeded);
        Assert.NotEqual(before.SecurityStamp, result.NewSecurityStamp);
        Assert.False(await _auth.IsSessionValidAsync(1, before.SecurityStamp));
        Assert.True(await _auth.IsSessionValidAsync(1, result.NewSecurityStamp));
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("owner@example.com", Pass)).Status);
        Assert.Equal(AdminLoginStatus.Success, (await _auth.LoginAsync("owner@example.com", "ស្វាគមន៍ jeep 2027")).Status);
    }

    [Fact]
    public async Task Sessions_end_when_the_account_is_removed_or_unapproved()
    {
        var u = _repo.AddLegacy();
        Assert.True(await _auth.IsSessionValidAsync(1, u.SecurityStamp));
        Assert.False(await _auth.IsSessionValidAsync(1, null));
        _repo.Users[1] = u with { IsApproved = false };
        Assert.False(await _auth.IsSessionValidAsync(1, u.SecurityStamp));
        _repo.Users.Clear();
        Assert.False(await _auth.IsSessionValidAsync(1, u.SecurityStamp));
    }
}
