using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using JeepAngkor.Core.Admin;
using Microsoft.AspNetCore.DataProtection;

namespace JeepAngkor.Web.Infrastructure;

/// <summary>Reset tokens signed and encrypted with the site's Data Protection keys (DataProtection:KeysPath), with an expiry.</summary>
public sealed class DataProtectionResetTokens(IDataProtectionProvider provider) : IAdminResetTokens
{
    readonly ITimeLimitedDataProtector _protector =
        provider.CreateProtector("JeepAngkor.Admin.PasswordReset.v1").ToTimeLimitedDataProtector();

    public string Create(int userId, string securityStamp, TimeSpan lifetime) =>
        _protector.Protect(string.Create(CultureInfo.InvariantCulture, $"{userId}|{securityStamp}"), lifetime);

    public (int UserId, string SecurityStamp)? Read(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 1024)
        {
            return null;
        }
        try
        {
            var parts = _protector.Unprotect(token).Split('|');
            return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? (id, parts[1])
                : null;
        }
        catch (CryptographicException)
        {
            return null;   // forged, damaged, from other keys, or expired
        }
    }
}

/// <summary>Sends the reset e-mail with the site's SMTP settings (the SMTP admin page, or Enquiries:Smtp when set).</summary>
public sealed partial class SmtpAdminMailer(SmtpSettingsService smtp, ISmtpSender sender, ILogger<SmtpAdminMailer> logger) : IAdminMailer
{
    public async Task<bool> SendPasswordResetAsync(string to, string link, int validMinutes, CancellationToken ct = default)
    {
        var s = await smtp.GetEffectiveAsync(ct);
        if (s is null || !s.CanSend)
        {
            return false;
        }
        var body = new StringBuilder()
            .AppendLine("Someone asked to reset the password of your Jeep Angkor admin account.")
            .AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"Open this link within {validMinutes} minutes to choose a new password:")
            .AppendLine(link)
            .AppendLine()
            .AppendLine("If you did not ask for this, ignore this e-mail. Your password stays the same.")
            .ToString();
        try
        {
            await sender.SendAsync(s, to, "Reset your Jeep Angkor admin password", body, ct: ct);
            return true;
        }
        catch (Exception ex) when (ex is SmtpException or FormatException or InvalidOperationException or IOException)
        {
            LogFailed(logger, ex);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Sending the admin password reset e-mail failed")]
    static partial void LogFailed(ILogger logger, Exception ex);
}
