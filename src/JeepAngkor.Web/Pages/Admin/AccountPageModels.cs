using JeepAngkor.Core.Admin;
using JeepAngkor.Core.Layout;
using JeepAngkor.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace JeepAngkor.Web.Pages.Admin;

/// <summary>
/// S4 decision (b): one page to list, add and remove admin accounts. Replaces the legacy membership pages
/// (MemberShip_*.aspx), which were not working. Business rules are in <see cref="AdminAccountService"/>.
/// </summary>
public class AccountsModel(AdminAccountService accounts, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public IReadOnlyList<AdminAccountRow> Accounts { get; private set; } = [];

    public int? CurrentUserId { get; private set; }

    [BindProperty]
    public AddAccountInput Input { get; set; } = new();

    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var actor = AdminAuthentication.UserId(User);
        if (actor is null)
        {
            return Challenge(AdminAuthentication.Scheme);
        }
        if (ModelState.IsValid)
        {
            var result = await accounts.AddAsync(actor.Value, Input, ct);
            if (result.Succeeded)
            {
                return Done("The account was added.");
            }
            Error = result.Error;
        }
        await LoadAsync(ct);
        return Page();
    }

    async Task LoadAsync(CancellationToken ct)
    {
        CurrentUserId = AdminAuthentication.UserId(User);
        Accounts = await accounts.ListAsync(ct);
    }
}

/// <summary>Confirm, then remove one account. The id comes from the URL and is checked again on the server.</summary>
public class AccountDeleteModel(AdminAccountService accounts, ISiteLayoutService layout) : AdminPageModel(layout)
{
    public AdminAccountRow Account { get; private set; } = null!;

    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var account = await accounts.FindAsync(id, ct);
        if (account is null)
        {
            return NotFound();
        }
        Account = account;
        if (id == AdminAuthentication.UserId(User))
        {
            Error = AdminAccountService.CannotRemoveSelf;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var actor = AdminAuthentication.UserId(User);
        if (actor is null)
        {
            return Challenge(AdminAuthentication.Scheme);
        }
        var result = await accounts.RemoveAsync(actor.Value, id, ct);
        if (result.Succeeded)
        {
            Message = "The account was removed.";
            return RedirectToPage("/Admin/Accounts");
        }
        var account = await accounts.FindAsync(id, ct);
        if (account is null)
        {
            return NotFound();
        }
        Account = account;
        Error = result.Error;
        return Page();
    }
}
