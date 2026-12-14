using System.Collections.Concurrent;
using JeepAngkor.Core.Admin;

namespace JeepAngkor.UnitTests;

/// <summary>Collects reset e-mails instead of sending them.</summary>
public sealed class FakeAdminMailer : IAdminMailer
{
    public ConcurrentQueue<(string To, string Link)> Sent { get; } = new();
    public bool Configured { get; set; } = true;

    public Task<bool> SendPasswordResetAsync(string to, string link, int validMinutes, CancellationToken ct = default)
    {
        if (!Configured) return Task.FromResult(false);
        Sent.Enqueue((to, link));
        return Task.FromResult(true);
    }
}

/// <summary>Readable test tokens "id|stamp|expiresTicks" checked against a test clock (the real ones are Data Protection tokens).</summary>
public sealed class FakeResetTokens(TimeProvider clock) : IAdminResetTokens
{
    public string Create(int userId, string securityStamp, TimeSpan lifetime) =>
        FormattableString.Invariant($"{userId}|{securityStamp}|{(clock.GetUtcNow() + lifetime).UtcTicks}");

    public (int UserId, string SecurityStamp)? Read(string? token)
    {
        var p = token?.Split('|');
        if (p is not { Length: 3 } || !int.TryParse(p[0], out var id) || !long.TryParse(p[2], out var exp)) return null;
        return clock.GetUtcNow().UtcTicks <= exp ? (id, p[1]) : null;
    }
}

/// <summary>Records messages instead of connecting to an SMTP server. Set Fail to simulate an error.</summary>
public sealed class FakeSmtpSender : ISmtpSender
{
    public ConcurrentQueue<(SmtpSettings Settings, string To, string Subject, string Body, bool Copies)> Sent { get; } = new();
    public Exception? Fail { get; set; }

    public Task SendAsync(SmtpSettings settings, string to, string subject, string body, string? replyTo = null,
        bool includeCopies = false, CancellationToken ct = default)
    {
        if (Fail is not null) throw Fail;
        Sent.Enqueue((settings, to, subject, body, includeCopies));
        return Task.CompletedTask;
    }
}

/// <summary>Reversible test "encryption" so tests can see that the stored value is not the plain password.</summary>
public sealed class FakeSecretProtector : ISecretProtector
{
    public string Protect(string plain) => "enc(" + plain + ")";
    public string? Unprotect(string protectedValue) =>
        protectedValue.StartsWith("enc(", StringComparison.Ordinal) && protectedValue.EndsWith(')') ? protectedValue[4..^1] : null;
}
