using System.Collections.Concurrent;
using JeepAngkor.Core.Admin;

namespace JeepAngkor.UnitTests;

/// <summary>In-memory admin_users with the same rules as MySqlAdminUserRepository (name lookup ignores case).</summary>
public sealed class FakeAdminUserRepository : IAdminUserRepository, IAdminAccountRepository
{
    int _nextId = 100;

    public ConcurrentDictionary<int, AdminUser> Users { get; } = new();
    public DateTime? LastLoginUtc { get; private set; }

    public const string Salt = "c2FsdHNhbHRzYWx0c2FsdA==";

    /// <summary>A legacy account whose password is "Angkor Jeep 2024!" (hash computed independently with Python hashlib).</summary>
    public AdminUser AddLegacy(int id = 1, string name = "owner@example.com", bool approved = true) =>
        Users[id] = new AdminUser(id, name, "A1Angkor", approved, AdminPasswordFormat.LegacySha1,
            "SG4w7qo+t1mTNIT0X5fCMk56gQc=", Salt, 0, null, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1");

    public Task<AdminUser?> FindByNameAsync(string userName, CancellationToken ct = default) =>
        Task.FromResult(Users.Values.FirstOrDefault(u => string.Equals(u.UserName, userName, StringComparison.OrdinalIgnoreCase)));

    public Task<AdminUser?> FindByIdAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Users.TryGetValue(id, out var u) ? u : null);

    public Task RecordFailureAsync(int id, int maxFailures, DateTime lockoutEndUtc, CancellationToken ct = default)
    {
        Users.AddOrUpdate(id, _ => throw new KeyNotFoundException(), (_, u) => u.FailedCount + 1 >= maxFailures
            ? u with { FailedCount = 0, LockoutEndUtc = lockoutEndUtc }
            : u with { FailedCount = u.FailedCount + 1 });
        return Task.CompletedTask;
    }

    public Task RecordSuccessAsync(int id, DateTime nowUtc, CancellationToken ct = default)
    {
        Users[id] = Users[id] with { FailedCount = 0, LockoutEndUtc = null };
        LastLoginUtc = nowUtc;
        return Task.CompletedTask;
    }

    public Task UpgradeHashAsync(int id, string pbkdf2Hash, CancellationToken ct = default)
    {
        if (Users[id].Format == AdminPasswordFormat.LegacySha1)
        {
            Users[id] = Users[id] with { Format = AdminPasswordFormat.Pbkdf2, PasswordHash = pbkdf2Hash, LegacySalt = null };
        }
        return Task.CompletedTask;
    }

    public Task SetPasswordAsync(int id, string pbkdf2Hash, string securityStamp, DateTime nowUtc, CancellationToken ct = default)
    {
        Users[id] = Users[id] with
        {
            Format = AdminPasswordFormat.Pbkdf2, PasswordHash = pbkdf2Hash, LegacySalt = null,
            SecurityStamp = securityStamp, FailedCount = 0, LockoutEndUtc = null,
        };
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AdminAccountRow>> ListAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AdminAccountRow>>(Users.Values.OrderBy(u => u.UserName, StringComparer.OrdinalIgnoreCase)
            .Select(u => new AdminAccountRow(u.Id, u.UserName, u.IsApproved, u.Format, null)).ToList());

    public Task<bool> AddAsync(string userName, string pbkdf2Hash, string securityStamp, DateTime nowUtc, CancellationToken ct = default)
    {
        lock (Users)
        {
            if (Users.Values.Any(u => string.Equals(u.UserName, userName, StringComparison.OrdinalIgnoreCase)))
            {
                return Task.FromResult(false);
            }
            var id = Interlocked.Increment(ref _nextId);
            Users[id] = new AdminUser(id, userName, "A1Angkor", true, AdminPasswordFormat.Pbkdf2, pbkdf2Hash, null, 0, null, securityStamp);
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteAsync(int id, CancellationToken ct = default) => Task.FromResult(Users.TryRemove(id, out _));
}

/// <summary>A clock the test can move forward.</summary>
public sealed class MutableClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}
