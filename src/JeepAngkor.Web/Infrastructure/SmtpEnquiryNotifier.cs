using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Enquiries;
using Microsoft.AspNetCore.DataProtection;

namespace JeepAngkor.Web.Infrastructure;

/// <summary>Plain-text SMTP sending with System.Net.Mail. Visitor text only ever goes in the body or a validated Reply-To.</summary>
public sealed class SmtpSender : ISmtpSender
{
    public async Task SendAsync(SmtpSettings settings, string to, string subject, string body, string? replyTo = null,
        bool includeCopies = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        using var msg = new MailMessage(settings.From, to)
        {
            Subject = subject,
            Body = body,
            IsBodyHtml = false,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        if (includeCopies)
        {
            if (!string.IsNullOrWhiteSpace(settings.Cc)) msg.CC.Add(new MailAddress(settings.Cc));
            if (!string.IsNullOrWhiteSpace(settings.Bcc)) msg.Bcc.Add(new MailAddress(settings.Bcc));
        }
        if (!string.IsNullOrWhiteSpace(replyTo)) msg.ReplyToList.Add(new MailAddress(replyTo));
        using var smtp = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.UseSsl };
        if (!string.IsNullOrEmpty(settings.User) && settings.Password is not null)
        {
            smtp.Credentials = new NetworkCredential(settings.User, settings.Password);
        }
        await smtp.SendMailAsync(msg, ct);
    }
}

/// <summary>Encrypts the stored SMTP password with the site's Data Protection keys (DataProtection:KeysPath).</summary>
public sealed class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    readonly IDataProtector _p = provider.CreateProtector("JeepAngkor.Smtp.Password.v1");

    public string Protect(string plain) => _p.Protect(plain);

    public string? Unprotect(string protectedValue)
    {
        try
        {
            return _p.Unprotect(protectedValue);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>Sends one plain-text notice to the business (the "enquiries" address, with CC and BCC from the SMTP page).
/// Nothing is sent to the visitor, so the form cannot be used to send mail to others.</summary>
public sealed class SmtpEnquiryNotifier(SmtpSettingsService smtp, ISmtpSender sender) : IEnquiryNotifier
{
    public async Task NotifyAsync(long id, Enquiry enquiry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(enquiry);
        var e = enquiry;
        var s = await smtp.GetEffectiveAsync(ct);
        if (s is null || !s.CanSend || string.IsNullOrWhiteSpace(s.To)) return;
        var c = CultureInfo.InvariantCulture;
        var body = new StringBuilder()
            .AppendLine(c, $"Enquiry #{id} ({e.Kind}) received {e.CreatedUtc:yyyy-MM-dd HH:mm} UTC")
            .AppendLine()
            .AppendLine(c, $"Name: {e.Title} {e.FullName}")
            .AppendLine(c, $"Email: {e.Email}")
            .AppendLine(c, $"Country: {e.Country}");
        if (e.Kind == EnquiryKind.Booking)
        {
            body.AppendLine(c, $"Tour: {e.TourName} ({e.TourPrice})")
                .AppendLine(c, $"City: {e.City}")
                .AppendLine(c, $"Arrival: {e.ArrivalDate:dd/MM/yyyy}  Departure: {e.DepartureDate:dd/MM/yyyy}")
                .AppendLine(c, $"Persons: {e.Persons}");
        }
        else
        {
            body.AppendLine(c, $"Subject: {e.Subject}");
        }
        body.AppendLine().AppendLine(e.Message);

        await sender.SendAsync(s, s.To!,
            string.Create(c, $"New {(e.Kind == EnquiryKind.Booking ? "booking" : "contact")} enquiry #{id}"),
            body.ToString(), replyTo: e.Email, includeCopies: true, ct: ct);
    }
}
