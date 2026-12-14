using JeepAngkor.Core.Admin;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JeepAngkor.UnitTests;

public class AdminPasswordResetTests
{
    readonly FakeAdminUserRepository _repo = new();
    readonly MutableClock _clock = new(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
    readonly FakeAdminMailer _mail = new();
    readonly AdminPasswordResetService _reset;
    readonly AdminAuthService _auth;

    public AdminPasswordResetTests()
    {
        var o = Options.Create(new AdminAuthOptions());
        _reset = new AdminPasswordResetService(_repo, new FakeResetTokens(_clock), _mail, o, _clock, NullLogger<AdminPasswordResetService>.Instance);
        _auth = new AdminAuthService(_repo, _clock, o, NullLogger<AdminAuthService>.Instance);
        _repo.AddLegacy(1, "owner@example.com");
    }

    static ResetPasswordInput New(string p) => new() { NewPassword = p, ConfirmNewPassword = p };

    async Task<string> RequestTokenAsync(string email = "OWNER@example.com")
    {
        await _reset.RequestAsync(email, t => "https://jeepangkor.com/admin/reset-password?token=" + t);
        Assert.True(_mail.Sent.TryDequeue(out var m));
        Assert.Equal("owner@example.com", m.To);   // the stored address, not the typed one
        return m.Link[(m.Link.IndexOf('=', StringComparison.Ordinal) + 1)..];
    }

    [Theory]
    [InlineData("nobody@example.com")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Unknown_or_empty_email_sends_nothing(string? email)
    {
        await _reset.RequestAsync(email, t => t);
        Assert.Empty(_mail.Sent);
    }

    [Fact]
    public async Task Not_approved_account_gets_no_link()
    {
        _repo.AddLegacy(2, "off@example.com", approved: false);
        await _reset.RequestAsync("off@example.com", t => t);
        Assert.Empty(_mail.Sent);
    }

    [Fact]
    public async Task Link_resets_once_and_old_password_and_sessions_stop_working()
    {
        var oldStamp = _repo.Users[1].SecurityStamp;
        var token = await RequestTokenAsync();
        Assert.NotNull(await _reset.CheckAsync(token));

        var result = await _reset.ResetAsync(token, New("Bayon Temple 77"));
        Assert.True(result.Succeeded);
        Assert.Equal(AdminPasswordFormat.Pbkdf2, _repo.Users[1].Format);
        Assert.False(await _auth.IsSessionValidAsync(1, oldStamp));
        Assert.Equal(AdminLoginStatus.Success, (await _auth.LoginAsync("owner@example.com", "Bayon Temple 77")).Status);
        Assert.Equal(AdminLoginStatus.Failed, (await _auth.LoginAsync("owner@example.com", "Angkor Jeep 2024!")).Status);

        // Used once: the stamp changed, so the same link no longer works.
        Assert.Null(await _reset.CheckAsync(token));
        Assert.Equal(AdminPasswordResetService.InvalidLink, (await _reset.ResetAsync(token, New("Another one 123"))).Error);
    }

    [Fact]
    public async Task Link_expires_after_60_minutes()
    {
        var token = await RequestTokenAsync();
        _clock.Now = _clock.Now.AddMinutes(61);
        Assert.Null(await _reset.CheckAsync(token));
    }

    [Fact]
    public async Task Short_password_is_refused_and_link_still_works()
    {
        var token = await RequestTokenAsync();
        var result = await _reset.ResetAsync(token, New("short"));
        Assert.False(result.Succeeded);
        Assert.Contains("at least 10 characters", result.Error, StringComparison.Ordinal);
        Assert.NotNull(await _reset.CheckAsync(token));
    }

    [Fact]
    public async Task Forged_token_for_another_stamp_is_refused() =>
        Assert.Null(await _reset.CheckAsync("1|BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB1|" + DateTime.MaxValue.Ticks));
}
