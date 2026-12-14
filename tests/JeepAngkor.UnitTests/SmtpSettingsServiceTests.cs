using JeepAngkor.Core.Admin;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JeepAngkor.UnitTests;

public class SmtpSettingsServiceTests
{
    readonly FakeAdminContentRepository _repo = new() { Password = "legacy-plain" };
    readonly FakeSmtpSender _sender = new();

    SmtpSettingsService Service(SmtpOverrideOptions? o = null) =>
        new(_repo, new FakeSecretProtector(), _sender, Options.Create(o ?? new SmtpOverrideOptions()), NullLogger<SmtpSettingsService>.Instance);

    static SmtpForm Form(string? newPassword = null) => new()
    {
        Server = "mail.example.com", Port = 465, Ssl = true, Address = "sender@example.com", NewPassword = newPassword,
        Customer = "book@example.com", Cc = "cc@example.com", Bcc = "",
    };

    [Fact]
    public async Task Legacy_plain_password_is_still_used_until_replaced()
    {
        var s = (await Service().GetEffectiveAsync())!;
        Assert.Equal("legacy-plain", s.Password);
        Assert.Equal(("smtp.example.com", 587, true), (s.Host, s.Port, s.UseSsl));
        Assert.Equal("from@example.com", s.From);
        Assert.Equal("to@example.com", s.To);
        Assert.Equal(("customers@example.com", "info@example.com"), (s.Cc, s.Bcc));   // CC = EmailCustomers, BCC = Emailinfo
    }

    [Fact]
    public async Task New_password_is_stored_encrypted_and_read_back()
    {
        var svc = Service();
        await svc.SaveAsync(1, Form("n3w-secret"));
        Assert.Equal("dp1:enc(n3w-secret)", _repo.Password);
        var s = (await svc.GetEffectiveAsync())!;
        Assert.Equal("n3w-secret", s.Password);
        Assert.Equal(("mail.example.com", 465, true, "sender@example.com"), (s.Host, s.Port, s.UseSsl, s.From));
        Assert.Equal(("book@example.com", "cc@example.com", (string?)null), (s.To, s.Cc, s.Bcc));
        Assert.Equal("true", _repo.Email.Emailssl);
    }

    [Fact]
    public async Task Empty_password_keeps_the_stored_one_and_the_form_never_contains_it()
    {
        var svc = Service();
        await svc.SaveAsync(1, Form(""));
        Assert.Equal("legacy-plain", _repo.Password);
        var (form, has) = await svc.GetFormAsync();
        Assert.True(has);
        Assert.Null(form.NewPassword);
    }

    [Fact]
    public async Task Undecryptable_password_is_treated_as_missing()
    {
        _repo.Password = "dp1:garbage";
        Assert.Null((await Service().GetEffectiveAsync())!.Password);
    }

    [Fact]
    public async Task Configuration_host_overrides_the_page()
    {
        var svc = Service(new SmtpOverrideOptions { Host = "relay.local", Port = 25, UseSsl = false, From = "site@example.com", To = "ops@example.com" });
        Assert.True(svc.OverriddenByConfiguration);
        var s = (await svc.GetEffectiveAsync())!;
        Assert.Equal(("relay.local", 25, "ops@example.com"), (s.Host, s.Port, s.To));
    }

    [Fact]
    public async Task Port_465_is_reported_instead_of_hanging()
    {
        var svc = Service();
        await svc.SaveAsync(1, Form());   // Form() uses port 465
        Assert.Equal(SmtpSettingsService.PortNotSupported, await svc.SendTestAsync("me@example.com"));
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task Test_email_reports_success_and_failure()
    {
        var svc = Service();
        Assert.Null(await svc.SendTestAsync("me@example.com"));
        Assert.Equal("me@example.com", Assert.Single(_sender.Sent).To);

        _sender.Fail = new System.Net.Mail.SmtpException("5.7.8 authentication failed");
        Assert.Contains("authentication failed", await svc.SendTestAsync("me@example.com"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_server_means_nothing_is_sent()
    {
        _repo.Email = _repo.Email with { MailServer = "" };
        Assert.Null(await Service().GetEffectiveAsync());
        Assert.Equal("The mail server and sender e-mail are not set yet.", await Service().SendTestAsync("me@example.com"));
    }
}
