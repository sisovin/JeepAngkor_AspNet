using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Layout;
using JeepAngkor.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace JeepAngkor.Web.Pages.Admin;

/// <summary>Legacy login/Default.aspx (asp:Login + Membership.ValidateUser + FormsAuthentication.SetAuthCookie).</summary>
public class LoginModel(AdminAuthService auth, ISiteLayoutService layout) : PageModel
{
    // Default FailureText of the legacy asp:Login control. The same text is shown for a locked account,
    // so the page never tells a visitor which user names exist.
    public const string LoginFailed = "Your login attempt was not successful. Please try again.";

    [BindProperty]
    public string? UserName { get; set; }

    [BindProperty]
    public string? Password { get; set; }

    /// <summary>"Remember Me" (approved 2026-12-14): keep the sign-in for Admin:RememberMeDays on this browser.</summary>
    [BindProperty]
    public bool Remember { get; set; }

    public string? FailureText { get; private set; }

    [TempData]
    public string? Notice { get; set; }

    public string BrandName { get; private set; } = "";

    public async Task OnGetAsync(CancellationToken ct) => BrandName = (await layout.GetAsync(ct)).BrandName;

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var result = await auth.LoginAsync(UserName, Password, ct);
        if (result is { Status: AdminLoginStatus.Success, User: { } user })
        {
            await AdminAuthentication.SignInAsync(HttpContext, user, user.SecurityStamp, Remember);
            return RedirectToPage("/Admin/Index");   // legacy: always ~/Administrator/Default.aspx, ReturnUrl ignored
        }
        Password = null;
        FailureText = LoginFailed;
        BrandName = (await layout.GetAsync(ct)).BrandName;
        return Page();
    }
}

/// <summary>Legacy asp:LoginStatus "Sign Out". Only a POST with the antiforgery token signs out; GET just goes to the admin home.</summary>
public class LogoutModel : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Admin/Index");

    public async Task<IActionResult> OnPostAsync()
    {
        await HttpContext.SignOutAsync(AdminAuthentication.Scheme);
        return RedirectToPage("/Admin/Login");
    }
}

/// <summary>Legacy Administrator/Default.aspx.</summary>
public class IndexModel : PageModel
{
    public void OnGet()
    {
    }
}

/// <summary>Legacy Administrator/MemberShip_ChangePassword.aspx, now open to every signed-in account (see S4 report).</summary>
public class ChangePasswordModel(AdminAuthService auth) : PageModel
{
    [BindProperty]
    public ChangePasswordInput Input { get; set; } = new();

    public string? FailureText { get; private set; }

    public bool Changed { get; private set; }

    public void OnGet() => Changed = TempData["PasswordChanged"] is true;

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }
        var id = AdminAuthentication.UserId(User);
        if (id is null)
        {
            return Challenge(AdminAuthentication.Scheme);
        }
        var result = await auth.ChangePasswordAsync(id.Value, Input, ct);
        if (!result.Succeeded)
        {
            FailureText = result.Error;
            return Page();
        }

        // The new security stamp ends every other session; this one gets a fresh cookie.
        var user = await auth.GetUserAsync(id.Value, ct);
        if (user is null)
        {
            return Challenge(AdminAuthentication.Scheme);
        }
        await AdminAuthentication.RenewSignInAsync(HttpContext, user, result.NewSecurityStamp!);
        TempData["PasswordChanged"] = true;
        return RedirectToPage();
    }

    public IActionResult OnPostCancel() => RedirectToPage("/Admin/Index");
}
