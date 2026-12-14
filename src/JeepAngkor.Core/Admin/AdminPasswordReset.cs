using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JeepAngkor.Core.Admin;

/// <summary>
/// Signed, time-limited reset tokens. The token carries the account id and its security stamp, so it stops working as
/// soon as the password changes (also after it has been used once). No database table is needed.
/// </summary>
public interface IAdminResetTokens
{
    string Create(int userId, string securityStamp, TimeSpan lifetime);
    /// <summary>Null when the token is damaged, forged or expired.</summary>
    (int UserId, string SecurityStamp)? Read(string? token);
}

/// <summary>Sends the reset e-mail. Returns false when mail is not configured or sending failed.</summary>
public interface IAdminMailer
{
    Task<bool> SendPasswordResetAsync(string to, string link, int validMinutes, CancellationToken ct = default);
}

public sealed class ResetPasswordInput
{
    [Required(ErrorMessage = "New Password is required.")]
    public string? NewPassword { get; set; }

    [Required(ErrorMessage = "Confirm New Password is required.")]
    [Compare(nameof(NewPassword), ErrorMessage = "The Confirm New Password must match the New Password entry.")]
    public string? ConfirmNewPassword { get; set; }
}

/// <summary>
/// "Forget Password" (approved 2026-12-14). The request answer never says whether an account exists. Only approved
/// accounts get a link. A reset sets a PBKDF2 hash and a new security stamp, which ends every session and every other link.
/// </summary>
public sealed partial class AdminPasswordResetService(
    IAdminUserRepository users,
    IAdminResetTokens tokens,
    IAdminMailer mailer,
    IOptions<AdminAuthOptions> options,
    TimeProvider clock,
    ILogger<AdminPasswordResetService> logger)
{
    public const string RequestAnswer =
        "If this e-mail belongs to an admin account, a link to reset the password has been sent to it. Please check your mailbox.";
    public const string InvalidLink = "This link is not valid or has expired. Please ask for a new one.";

    static readonly PasswordHasher<AdminUser> Hasher = new();
    readonly AdminAuthOptions _o = options.Value;

    /// <param name="linkFor">Builds the absolute reset URL for a token (from the configured site address).</param>
    public async Task RequestAsync(string? email, Func<string, string> linkFor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(linkFor);
        var name = email?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 255)
        {
            return;
        }
        var user = await users.FindByNameAsync(name, ct);
        if (user is null || !user.IsApproved)
        {
            LogUnknown(logger);
            return;
        }
        var token = tokens.Create(user.Id, user.SecurityStamp, TimeSpan.FromMinutes(_o.ResetLinkMinutes));
        // The address on file is used, not the typed one (they differ only in case).
        if (await mailer.SendPasswordResetAsync(user.UserName, linkFor(token), _o.ResetLinkMinutes, ct))
        {
            LogSent(logger, user.Id);
        }
        else
        {
            LogNotSent(logger, user.Id);
        }
    }

    /// <summary>The account the link belongs to, or null when the link no longer works.</summary>
    public async Task<AdminUser?> CheckAsync(string? token, CancellationToken ct = default)
    {
        if (tokens.Read(token) is not { } t)
        {
            return null;
        }
        var user = await users.FindByIdAsync(t.UserId, ct);
        return user is { IsApproved: true }
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(user.SecurityStamp), Encoding.ASCII.GetBytes(t.SecurityStamp))
            ? user
            : null;
    }

    public async Task<ChangePasswordResult> ResetAsync(string? token, ResetPasswordInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var user = await CheckAsync(token, ct);
        if (user is null)
        {
            return new(false, InvalidLink);
        }
        var next = input.NewPassword?.Trim() ?? "";
        if (next.Length < _o.MinPasswordLength)
        {
            return new(false, $"The new password must be at least {_o.MinPasswordLength} characters long.");
        }
        if (next.Length > 128)
        {
            return new(false, "The new password can be at most 128 characters long.");
        }
        var stamp = AdminAuthService.NewStamp();
        await users.SetPasswordAsync(user.Id, Hasher.HashPassword(user, next), stamp, clock.GetUtcNow().UtcDateTime, ct);
        LogReset(logger, user.Id);
        return new(true, NewSecurityStamp: stamp);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin password reset asked for an unknown or not approved user name")]
    static partial void LogUnknown(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin password reset link sent to admin user {UserId}")]
    static partial void LogSent(ILogger logger, int userId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Admin password reset link for admin user {UserId} was NOT sent (SMTP not configured or failed)")]
    static partial void LogNotSent(ILogger logger, int userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin user {UserId} reset the password with an e-mailed link")]
    static partial void LogReset(ILogger logger, int userId);
}
