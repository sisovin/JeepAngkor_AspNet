using System.Security.Claims;
using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Layout;
using JeepAngkor.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace JeepAngkor.Web.Pages.Admin;

/// <summary>
/// E-mail server (SMTP) settings, requested 2026-12-14. Replaces the e-mail card of Homecontact_show.aspx.
/// The password is write-only and stored encrypted. "Send test e-mail" goes to the signed-in admin's own address.
/// </summary>
public class SmtpModel(SmtpSettingsService smtp, ISiteLayoutService layout) : AdminPageModel(layout)
{
    [BindProperty]
    public SmtpForm Form { get; set; } = new();

    public bool HasPassword { get; private set; }

    public bool Overridden => smtp.OverriddenByConfiguration;

    public string? TestError { get; private set; }

    public string? Me => User.FindFirstValue(ClaimTypes.Name);

    public async Task OnGetAsync(CancellationToken ct) => (Form, HasPassword) = await smtp.GetFormAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var actor = AdminAuthentication.UserId(User);
        if (actor is null)
        {
            return Challenge(AdminAuthentication.Scheme);
        }
        if (!ModelState.IsValid)
        {
            Form.NewPassword = null;
            HasPassword = (await smtp.GetFormAsync(ct)).HasPassword;
            return Page();
        }
        await smtp.SaveAsync(actor.Value, Form, ct);
        return Done(SmtpSettingsService.Saved);
    }

    public async Task<IActionResult> OnPostTestAsync(CancellationToken ct)
    {
        ModelState.Clear();   // the test uses the saved settings, not the form
        var to = Me;
        TestError = string.IsNullOrEmpty(to) || !to.Contains('@', StringComparison.Ordinal)
            ? "Your account name is not an e-mail address, so the test cannot be sent to you."
            : await smtp.SendTestAsync(to, ct);
        if (TestError is null)
        {
            return Done("A test e-mail was sent to " + to + ". Check that mailbox.");
        }
        (Form, HasPassword) = await smtp.GetFormAsync(ct);
        return Page();
    }
}
