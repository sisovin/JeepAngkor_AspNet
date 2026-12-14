using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JeepAngkor.Core.Admin;

public enum AdminPasswordFormat { LegacySha1, Pbkdf2 }

/// <summary>One row of `admin_users` (database/04_admin_users.sql).</summary>
public sealed record AdminUser(
    int Id,
    string UserName,
    string? LegacyRole,
    bool IsApproved,
    AdminPasswordFormat Format,
    string PasswordHash,
    string? LegacySalt,
    int FailedCount,
    DateTime? LockoutEndUtc,
    string SecurityStamp);

public interface IAdminUserRepository
{
    /// <summary>Finds a user by name without regard to case (as the Access provider did).</summary>
    Task<AdminUser?> FindByNameAsync(string userName, CancellationToken ct = default);
    Task<AdminUser?> FindByIdAsync(int id, CancellationToken ct = default);
    /// <summary>Adds one failure atomically. When it reaches <paramref name="maxFailures"/> the account is locked until
    /// <paramref name="lockoutEndUtc"/> and the counter starts again from 0.</summary>
    Task RecordFailureAsync(int id, int maxFailures, DateTime lockoutEndUtc, CancellationToken ct = default);
    /// <summary>Clears the failure counter and lockout and stores the login time.</summary>
    Task RecordSuccessAsync(int id, DateTime nowUtc, CancellationToken ct = default);
    /// <summary>Replaces a legacy SHA-1 hash with a PBKDF2 hash of the same password. Sessions stay valid.</summary>
    Task UpgradeHashAsync(int id, string pbkdf2Hash, CancellationToken ct = default);
    /// <summary>Stores a new password and a new security stamp, which ends every other session.</summary>
    Task SetPasswordAsync(int id, string pbkdf2Hash, string securityStamp, DateTime nowUtc, CancellationToken ct = default);
}

/// <summary>Configuration section "Admin".</summary>
public sealed class AdminAuthOptions
{
    public const string Section = "Admin";
    public int MaxFailedAttempts { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
    public int MinPasswordLength { get; set; } = 10;
    /// <summary>"Remember Me": the sign-in lasts this many days on that browser (sliding). Without it, it ends with the browser.</summary>
    public int RememberMeDays { get; set; } = 14;
    /// <summary>"Forget Password": how long an e-mailed reset link works.</summary>
    public int ResetLinkMinutes { get; set; } = 60;
}

public enum AdminLoginStatus { Success, Failed, LockedOut }

public sealed record AdminLoginResult(AdminLoginStatus Status, AdminUser? User = null);

/// <summary>Change-password form (MemberShip_ChangePassword.aspx); messages are the legacy validator texts.</summary>
public sealed class ChangePasswordInput
{
    [Required(ErrorMessage = "Password is required.")]
    public string? CurrentPassword { get; set; }

    [Required(ErrorMessage = "New Password is required.")]
    public string? NewPassword { get; set; }

    [Required(ErrorMessage = "Confirm New Password is required.")]
    [Compare(nameof(NewPassword), ErrorMessage = "The Confirm New Password must match the New Password entry.")]
    public string? ConfirmNewPassword { get; set; }
}

public sealed record ChangePasswordResult(bool Succeeded, string? Error = null, string? NewSecurityStamp = null);

/// <summary>
/// Legacy hash of Samples.AccessProviders.AccessMembershipProvider (passwordFormat="Hashed", hashAlgorithmType="SHA1"):
/// Base64(SHA1(Base64Decode(salt) ‖ UTF-16LE(password))). See legacy-decompiled/admin/SampleAccessProviders EncodePassword.
/// </summary>
public static class LegacyPasswordHash
{
    public static string Compute(string password, string saltBase64)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = Convert.FromBase64String(saltBase64);
        var pass = Encoding.Unicode.GetBytes(password);
        var all = new byte[salt.Length + pass.Length];
        Buffer.BlockCopy(salt, 0, all, 0, salt.Length);
        Buffer.BlockCopy(pass, 0, all, salt.Length, pass.Length);
#pragma warning disable CA5350 // SHA-1 is only used to check the legacy hash once; the password is then rehashed with PBKDF2.
        return Convert.ToBase64String(SHA1.HashData(all));
#pragma warning restore CA5350
    }

    public static bool Verify(string password, string saltBase64, string expectedBase64)
    {
        try
        {
            var actual = Convert.FromBase64String(Compute(password, saltBase64));
            var expected = Convert.FromBase64String(expectedBase64);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false; // damaged salt or hash in the database: never a match
        }
    }
}

/// <summary>
/// D4: verifies the legacy salted SHA-1 once and rehashes with ASP.NET Core PasswordHasher (PBKDF2);
/// locks an account for <see cref="AdminAuthOptions.LockoutMinutes"/> after <see cref="AdminAuthOptions.MaxFailedAttempts"/> failures.
/// Like the legacy provider (SecUtility.ValidateParameter), user name and password are trimmed, the user name may be
/// at most 255 characters, the password at most 128, and an account that is not approved cannot sign in.
/// </summary>
public sealed partial class AdminAuthService(
    IAdminUserRepository users,
    TimeProvider clock,
    IOptions<AdminAuthOptions> options,
    ILogger<AdminAuthService> logger)
{
    static readonly PasswordHasher<AdminUser> Hasher = new();
    // Used for unknown users so a wrong name takes as long as a wrong password.
    static readonly string DummyHash = Hasher.HashPassword(null!, "not-a-real-password-" + Guid.NewGuid());

    readonly AdminAuthOptions _o = options.Value;

    public async Task<AdminLoginResult> LoginAsync(string? userName, string? password, CancellationToken ct = default)
    {
        var name = userName?.Trim();
        var pass = password?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 255 || string.IsNullOrEmpty(pass) || pass.Length > 128)
        {
            return new(AdminLoginStatus.Failed);
        }

        var user = await users.FindByNameAsync(name, ct);
        if (user is null || !user.IsApproved)
        {
            Hasher.VerifyHashedPassword(null!, DummyHash, pass);
            LogUnknownOrBlocked(logger);
            return new(AdminLoginStatus.Failed);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (user.LockoutEndUtc is { } until && until > now)
        {
            LogLockedOut(logger, user.Id);
            return new(AdminLoginStatus.LockedOut);
        }

        var (ok, rehash) = Verify(user, pass);
        if (!ok)
        {
            await users.RecordFailureAsync(user.Id, _o.MaxFailedAttempts, now.AddMinutes(_o.LockoutMinutes), ct);
            LogFailed(logger, user.Id);
            return new(AdminLoginStatus.Failed);
        }

        if (rehash)
        {
            await users.UpgradeHashAsync(user.Id, Hasher.HashPassword(user, pass), ct);
            LogRehashed(logger, user.Id, user.Format);
        }
        await users.RecordSuccessAsync(user.Id, now, ct);
        LogSignedIn(logger, user.Id);
        return new(AdminLoginStatus.Success, user);
    }

    /// <summary>The checks of the change-password form that need the database. Field rules are in <see cref="ChangePasswordInput"/>.</summary>
    public async Task<ChangePasswordResult> ChangePasswordAsync(int userId, ChangePasswordInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var current = input.CurrentPassword?.Trim() ?? "";
        var next = input.NewPassword?.Trim() ?? "";

        if (next.Length < _o.MinPasswordLength)
        {
            return new(false, $"The new password must be at least {_o.MinPasswordLength} characters long.");
        }
        if (next.Length > 128)
        {
            return new(false, "The new password can be at most 128 characters long.");
        }

        var user = await users.FindByIdAsync(userId, ct);
        if (user is null || !user.IsApproved)
        {
            return new(false, "Password incorrect or New Password invalid.");
        }
        var now = clock.GetUtcNow().UtcDateTime;
        if (user.LockoutEndUtc is { } until && until > now)
        {
            return new(false, "Password incorrect or New Password invalid.");
        }
        if (!Verify(user, current).Ok)
        {
            await users.RecordFailureAsync(user.Id, _o.MaxFailedAttempts, now.AddMinutes(_o.LockoutMinutes), ct);
            LogFailed(logger, user.Id);
            // Legacy ChangePassword control's default failure text.
            return new(false, "Password incorrect or New Password invalid.");
        }

        var stamp = NewStamp();
        await users.SetPasswordAsync(user.Id, Hasher.HashPassword(user, next), stamp, now, ct);
        LogPasswordChanged(logger, user.Id);
        return new(true, NewSecurityStamp: stamp);
    }

    /// <summary>Checked on each admin request: the account still exists, is approved and its password has not changed since sign-in.</summary>
    public async Task<bool> IsSessionValidAsync(int userId, string? securityStamp, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(securityStamp))
        {
            return false;
        }
        var user = await users.FindByIdAsync(userId, ct);
        return user is { IsApproved: true }
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(user.SecurityStamp), Encoding.ASCII.GetBytes(securityStamp));
    }

    public Task<AdminUser?> GetUserAsync(int userId, CancellationToken ct = default) => users.FindByIdAsync(userId, ct);

    static (bool Ok, bool Rehash) Verify(AdminUser user, string password)
    {
        if (user.Format == AdminPasswordFormat.LegacySha1)
        {
            return user.LegacySalt is { } salt && LegacyPasswordHash.Verify(password, salt, user.PasswordHash) ? (true, true) : (false, false);
        }
        return Hasher.VerifyHashedPassword(user, user.PasswordHash, password) switch
        {
            PasswordVerificationResult.Success => (true, false),
            PasswordVerificationResult.SuccessRehashNeeded => (true, true),
            _ => (false, false),
        };
    }

    public static string NewStamp() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin sign-in failed: unknown or not approved user name")]
    static partial void LogUnknownOrBlocked(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin sign-in failed for admin user {UserId}")]
    static partial void LogFailed(ILogger logger, int userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin sign-in refused: admin user {UserId} is locked out")]
    static partial void LogLockedOut(ILogger logger, int userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin user {UserId} password rehashed from {Format} to PBKDF2")]
    static partial void LogRehashed(ILogger logger, int userId, AdminPasswordFormat format);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin user {UserId} signed in")]
    static partial void LogSignedIn(ILogger logger, int userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin user {UserId} changed the password")]
    static partial void LogPasswordChanged(ILogger logger, int userId);
}
