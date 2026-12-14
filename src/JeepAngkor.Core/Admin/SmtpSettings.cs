using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace JeepAngkor.Core.Admin;

/// <summary>The SMTP settings every e-mail of the site uses (enquiry notices and password reset links).</summary>
public sealed record SmtpSettings(
    string Host, int Port, bool UseSsl, string? User, string? Password, string From, string? To, string? Cc, string? Bcc)
{
    /// <summary>Enough to send a password reset (server and sender).</summary>
    public bool CanSend => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);
}

/// <summary>Encrypts the SMTP password before it is stored (Data Protection keys in the Web project).</summary>
public interface ISecretProtector
{
    string Protect(string plain);
    /// <summary>Null when the value cannot be decrypted (for example the keys were lost).</summary>
    string? Unprotect(string protectedValue);
}

/// <summary>Sends one message with the given settings. Throws on failure.</summary>
public interface ISmtpSender
{
    Task SendAsync(SmtpSettings settings, string to, string subject, string body, string? replyTo = null,
        bool includeCopies = false, CancellationToken ct = default);
}

/// <summary>Configuration section Enquiries:Smtp. When Host is set there, it wins over the admin page.</summary>
public sealed class SmtpOverrideOptions
{
    public const string Section = "Enquiries:Smtp";
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? User { get; set; }
    public string? Password { get; set; }
    public string? From { get; set; }
    public string? To { get; set; }
}

/// <summary>The SMTP admin page form (Db_EmailAddress row 1).</summary>
public sealed class SmtpForm
{
    [Required(ErrorMessage = "The mail server is required.")]
    [RegularExpression(@"^[A-Za-z0-9]([A-Za-z0-9\-\.]{0,251}[A-Za-z0-9])?$", ErrorMessage = "Enter a host name such as mail.example.com.")]
    public string? Server { get; set; }

    [Required(ErrorMessage = "The port is required.")]
    [Range(1, 65535, ErrorMessage = "The port must be a number from 1 to 65535.")]
    public int? Port { get; set; }

    public bool Ssl { get; set; }

    [Required(ErrorMessage = "The sender e-mail is required.")]
    [EmailAddress(ErrorMessage = "Please enter a valid sender e-mail.")]
    public string? Address { get; set; }

    /// <summary>Write-only. Empty keeps the stored password.</summary>
    [StringLength(256)]
    public string? NewPassword { get; set; }

    [Required(ErrorMessage = "The e-mail that receives enquiries is required.")]
    [EmailAddress(ErrorMessage = "Please enter a valid e-mail for enquiries.")]
    public string? Customer { get; set; }

    [EmailAddress(ErrorMessage = "Please enter a valid CC e-mail.")]
    public string? Cc { get; set; }

    [EmailAddress(ErrorMessage = "Please enter a valid BCC e-mail.")]
    public string? Bcc { get; set; }
}

/// <summary>
/// One place for the site's SMTP settings (approved 2026-12-14: managed from the admin dashboard).
/// Stored in the legacy Db_EmailAddress row 1: EmailAddressPort = sender and SMTP user, PasswordPort = password,
/// MailServer, Emailnumber = port, Emailssl, EmailCustomer = receives enquiries, EmailCustomers = CC, Emailinfo = BCC.
/// New passwords are stored encrypted ("dp1:" prefix); a legacy plain value is still read until it is replaced.
/// </summary>
public sealed partial class SmtpSettingsService(
    IAdminContentRepository repo,
    ISecretProtector protector,
    ISmtpSender sender,
    Microsoft.Extensions.Options.IOptions<SmtpOverrideOptions> overrides,
    ILogger<SmtpSettingsService> logger)
{
    public const string Prefix = "dp1:";
    public const string Saved = "The e-mail server settings were saved.";
    /// <summary>System.Net.Mail only supports STARTTLS (587), not SSL-on-connect (465).</summary>
    public const int ImplicitTlsPort = 465;
    public const string PortNotSupported =
        "Port 465 (SSL on connect) is not supported by the current mail component. Try port 587 with SSL/TLS.";

    /// <summary>True when the server configuration (Enquiries:Smtp:Host) is used instead of the admin page.</summary>
    public bool OverriddenByConfiguration => !string.IsNullOrWhiteSpace(overrides.Value.Host);

    public async Task<SmtpSettings?> GetEffectiveAsync(CancellationToken ct = default)
    {
        var o = overrides.Value;
        if (OverriddenByConfiguration)
        {
            return new SmtpSettings(o.Host!, o.Port, o.UseSsl, o.User, o.Password, o.From ?? "", o.To, null, null);
        }
        var e = await repo.GetEmailSettingsAsync(ct);
        if (e is null || string.IsNullOrWhiteSpace(e.MailServer) || string.IsNullOrWhiteSpace(e.EmailAddressPort))
        {
            return null;
        }
        var stored = await repo.GetEmailPasswordAsync(ct);
        string? password = stored;
        if (stored is not null && stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            password = protector.Unprotect(stored[Prefix.Length..]);
            if (password is null)
            {
                LogUndecryptable(logger);
            }
        }
        var port = int.TryParse(e.Emailnumber?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p is > 0 and < 65536 ? p : 587;
        return new SmtpSettings(e.MailServer.Trim(), port, ParseBool(e.Emailssl), e.EmailAddressPort.Trim(), password,
            e.EmailAddressPort.Trim(), Blank(e.EmailCustomer), Blank(e.EmailCustomers), Blank(e.Emailinfo));
    }

    public async Task<(SmtpForm Form, bool HasPassword)> GetFormAsync(CancellationToken ct = default)
    {
        var e = await repo.GetEmailSettingsAsync(ct);
        if (e is null)
        {
            return (new SmtpForm { Port = 587, Ssl = true }, false);
        }
        return (new SmtpForm
        {
            Server = e.MailServer, Address = e.EmailAddressPort, Ssl = ParseBool(e.Emailssl),
            Port = int.TryParse(e.Emailnumber?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? p : null,
            Customer = e.EmailCustomer, Cc = e.EmailCustomers, Bcc = e.Emailinfo,
        }, e.HasPassword);
    }

    /// <summary>Saves the form (already validated). Each field goes back to the column it was read from.</summary>
    public async Task SaveAsync(int actorId, SmtpForm form, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        var pw = string.IsNullOrEmpty(form.NewPassword) ? null : Prefix + protector.Protect(form.NewPassword);
        await repo.SaveEmailSettingsAsync(new EmailSettings(
            form.Address?.Trim(), form.Server?.Trim(), form.Port?.ToString(CultureInfo.InvariantCulture), form.Ssl ? "true" : "false",
            form.Customer?.Trim(), Blank(form.Bcc), Blank(form.Cc), false), pw, ct);
        LogSaved(logger, actorId, pw is not null);
    }

    /// <summary>Sends a test message with the effective settings. Returns null on success, else a short error for the page.</summary>
    public async Task<string?> SendTestAsync(string to, CancellationToken ct = default)
    {
        var s = await GetEffectiveAsync(ct);
        if (s is null || !s.CanSend)
        {
            return "The mail server and sender e-mail are not set yet.";
        }
        if (s.Port == ImplicitTlsPort)
        {
            return PortNotSupported;
        }
        try
        {
            await sender.SendAsync(s, to, "Jeep Angkor: test e-mail",
                "This is a test e-mail from the Jeep Angkor admin dashboard. The e-mail server settings work.", ct: ct);
            return null;
        }
#pragma warning disable CA1031 // any SMTP, network or TLS failure is reported to the admin, with details only in the log
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogTestFailed(logger, ex);
            return "The test e-mail could not be sent: " + ex.GetBaseException().Message;
        }
    }

    static bool ParseBool(string? v) => v?.Trim().ToUpperInvariant() is "TRUE" or "YES" or "1" or "ON";

    static string? Blank(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin user {ActorId} saved the SMTP settings (password changed: {PasswordChanged})")]
    static partial void LogSaved(ILogger logger, int actorId, bool passwordChanged);

    [LoggerMessage(Level = LogLevel.Warning, Message = "SMTP test e-mail failed")]
    static partial void LogTestFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "The stored SMTP password cannot be decrypted (Data Protection keys changed?). Enter it again on the SMTP page.")]
    static partial void LogUndecryptable(ILogger logger);
}
