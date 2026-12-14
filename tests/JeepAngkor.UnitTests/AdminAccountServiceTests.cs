using JeepAngkor.Core.Admin;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JeepAngkor.UnitTests;

public class AdminAccountServiceTests
{
    readonly FakeAdminUserRepository _repo = new();
    readonly MutableClock _clock = new(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
    readonly AdminAccountService _accounts;
    readonly AdminAuthService _auth;

    public AdminAccountServiceTests()
    {
        _accounts = new AdminAccountService(_repo, _clock, Options.Create(new AdminAuthOptions()), NullLogger<AdminAccountService>.Instance);
        _auth = new AdminAuthService(_repo, _clock, Options.Create(new AdminAuthOptions()), NullLogger<AdminAuthService>.Instance);
        _repo.AddLegacy(1, "owner@example.com");
    }

    static AddAccountInput Input(string email, string password) => new() { Email = email, Password = password, ConfirmPassword = password };

    [Fact]
    public async Task New_account_is_stored_as_pbkdf2_and_can_sign_in()
    {
        var result = await _accounts.AddAsync(1, Input("  staff@example.com ", "Siem Reap 2027"));
        Assert.True(result.Succeeded);
        var added = _repo.Users.Values.Single(u => u.UserName == "staff@example.com");
        Assert.Equal(AdminPasswordFormat.Pbkdf2, added.Format);
        Assert.Equal(AdminAccountService.RoleForNewAccounts, added.LegacyRole);
        Assert.Equal(AdminLoginStatus.Success, (await _auth.LoginAsync("STAFF@example.com", "Siem Reap 2027")).Status);
    }

    [Theory]
    [InlineData("short1234", "at least 10 characters")]
    [InlineData("", "at least 10 characters")]
    public async Task Short_password_is_refused(string password, string expected)
    {
        var result = await _accounts.AddAsync(1, Input("staff@example.com", password));
        Assert.False(result.Succeeded);
        Assert.Contains(expected, result.Error, StringComparison.Ordinal);
        Assert.Single(_repo.Users);
    }

    [Fact]
    public async Task Duplicate_name_ignoring_case_is_refused()
    {
        var result = await _accounts.AddAsync(1, Input("OWNER@example.com", "Siem Reap 2027"));
        Assert.False(result.Succeeded);
        Assert.Equal("An account with this e-mail already exists.", result.Error);
    }

    [Fact]
    public async Task You_cannot_remove_yourself_but_can_remove_another_account()
    {
        await _accounts.AddAsync(1, Input("staff@example.com", "Siem Reap 2027"));
        var staff = _repo.Users.Values.Single(u => u.UserName == "staff@example.com");

        var self = await _accounts.RemoveAsync(1, 1);
        Assert.False(self.Succeeded);
        Assert.Equal(AdminAccountService.CannotRemoveSelf, self.Error);

        Assert.True((await _accounts.RemoveAsync(1, staff.Id)).Succeeded);
        Assert.False(await _auth.IsSessionValidAsync(staff.Id, staff.SecurityStamp));   // signed out at the next request
        Assert.Equal(AdminAccountService.NotFound, (await _accounts.RemoveAsync(1, staff.Id)).Error);
        Assert.Single(_repo.Users);
    }
}
