using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Layout;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace JeepAngkor.Web.Pages.Admin;

/// <summary>"Forget Password" on the login page (approved 2026-12-14). The answer is the same whether or not the account exists.</summary>
public class ForgotPasswordModel(AdminPasswordResetService reset, ISiteLayoutService layout) : PageModel
{
    [BindProperty]
    public string? Email { get; set; }

    [TempData]
    public string? Notice { get; set; }

    public string BrandName { get; private set; } = "";

    public async Task OnGetAsync(CancellationToken ct) => BrandName = (await layout.GetAsync(ct)).BrandName;

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        // The link uses the host of this request; AllowedHosts limits that to the site's own names.
        await reset.RequestAsync(Email, token => Url.Page("/Admin/ResetPassword", null, new { token }, Request.Scheme, Request.Host.Value)!, ct);
        Notice = AdminPasswordResetService.RequestAnswer;
        return RedirectToPage();
    }
}

/// <summary>Choose a new password from an e-mailed link. Afterwards the person signs in normally.</summary>
public class ResetPasswordModel(AdminPasswordResetService reset, ISiteLayoutService layout) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? Token { get; set; }

    [BindProperty]
    public ResetPasswordInput Input { get; set; } = new();

    public bool LinkValid { get; private set; }

    public string? FailureText { get; private set; }

    public string BrandName { get; private set; } = "";

    public async Task OnGetAsync(CancellationToken ct)
    {
        BrandName = (await layout.GetAsync(ct)).BrandName;
        LinkValid = await reset.CheckAsync(Token, ct) is not null;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        BrandName = (await layout.GetAsync(ct)).BrandName;
        LinkValid = await reset.CheckAsync(Token, ct) is not null;
        if (!LinkValid || !ModelState.IsValid)
        {
            return Page();
        }
        var result = await reset.ResetAsync(Token, Input, ct);
        if (!result.Succeeded)
        {
            FailureText = result.Error;
            return Page();
        }
        TempData["Notice"] = "Your password has been changed. Please sign in with the new password.";
        return RedirectToPage("/Admin/Login");
    }
}
