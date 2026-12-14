using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JeepAngkor.Core.Admin;

/// <summary>One line of the account list. Hashes and salts are never read for the list.</summary>
public sealed record AdminAccountRow(int Id, string UserName, bool IsApproved, AdminPasswordFormat Format, DateTime? LastLoginUtc);

/// <summary>Account storage used only by the account page (S4 decision (b), approved 2026-12-14).</summary>
public interface IAdminAccountRepository
{
    Task<IReadOnlyList<AdminAccountRow>> ListAsync(CancellationToken ct = default);
    /// <summary>Adds a PBKDF2 account. Returns false when the user name is already taken (ignoring case).</summary>
    Task<bool> AddAsync(string userName, string pbkdf2Hash, string securityStamp, DateTime nowUtc, CancellationToken ct = default);
    /// <summary>Deletes the row. Returns false when it did not exist.</summary>
    Task<bool> DeleteAsync(int id, CancellationToken ct = default);
}

/// <summary>Add-account form. Same validator texts style as the change-password form.</summary>
public sealed class AddAccountInput
{
    [Required(ErrorMessage = "E-mail is required.")]
    [EmailAddress(ErrorMessage = "Please enter a valid e-mail address.")]
    [StringLength(128, ErrorMessage = "The e-mail can be at most 128 characters long.")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Password is required.")]
    public string? Password { get; set; }

    [Required(ErrorMessage = "Confirm Password is required.")]
    [Compare(nameof(Password), ErrorMessage = "The Confirm Password must match the Password entry.")]
    public string? ConfirmPassword { get; set; }
}

public sealed record AccountResult(bool Succeeded, string? Error = null);

/// <summary>
/// Simple account management: list, add, remove. Every signed-in admin may use it, as every legacy account had the
/// same role. Rules: password length as for change-password; a user name is unique; you cannot remove yourself, so at
/// least one account always remains. A removed account is signed out at its next request (the session check finds no row).
/// </summary>
public sealed partial class AdminAccountService(
    IAdminAccountRepository accounts,
    TimeProvider clock,
    IOptions<AdminAuthOptions> options,
    ILogger<AdminAccountService> logger)
{
    public const string RoleForNewAccounts = "A1Angkor";
    public const string CannotRemoveSelf = "You cannot remove the account you are signed in with.";
    public const string NotFound = "This account no longer exists.";

    static readonly PasswordHasher<AdminUser> Hasher = new();
    readonly AdminAuthOptions _o = options.Value;

    public Task<IReadOnlyList<AdminAccountRow>> ListAsync(CancellationToken ct = default) => accounts.ListAsync(ct);

    public async Task<AdminAccountRow?> FindAsync(int id, CancellationToken ct = default) =>
        (await accounts.ListAsync(ct)).FirstOrDefault(a => a.Id == id);

    public async Task<AccountResult> AddAsync(int actorId, AddAccountInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var name = input.Email?.Trim() ?? "";
        var pass = input.Password?.Trim() ?? "";
        if (name.Length == 0)
        {
            return new(false, "E-mail is required.");
        }
        if (pass.Length < _o.MinPasswordLength)
        {
            return new(false, $"The password must be at least {_o.MinPasswordLength} characters long.");
        }
        if (pass.Length > 128)
        {
            return new(false, "The password can be at most 128 characters long.");
        }

        var hash = Hasher.HashPassword(null!, pass);
        if (!await accounts.AddAsync(name, hash, AdminAuthService.NewStamp(), clock.GetUtcNow().UtcDateTime, ct))
        {
            return new(false, "An account with this e-mail already exists.");
        }
        LogAdded(logger, actorId);
        return new(true);
    }

    public async Task<AccountResult> RemoveAsync(int actorId, int id, CancellationToken ct = default)
    {
        if (actorId == id)
        {
            return new(false, CannotRemoveSelf);
        }
        if (!await accounts.DeleteAsync(id, ct))
        {
            return new(false, NotFound);
        }
        LogRemoved(logger, actorId, id);
        return new(true);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin user {ActorId} added an admin account")]
    static partial void LogAdded(ILogger logger, int actorId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin user {ActorId} removed admin account {UserId}")]
    static partial void LogRemoved(ILogger logger, int actorId, int userId);
}
