using System.Net;
using System.Threading.RateLimiting;

namespace NihomeBackend.Services;

/// <summary>
/// Stops password guessing. Failures count per account and IP address, so one person's
/// mistakes do not block colleagues in the same office, nor the same person elsewhere.
/// </summary>
public sealed class LoginThrottle : IDisposable
{
    // 255.255.255.255 is never a client address, so this key counts code attempts across all networks.
    public static readonly IPAddress WholeAccount = IPAddress.None;

    // Technical safety ceilings, see docs/application_developer.md.
    public const int MaxFailures = 10;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    // shortcut: kept in memory for one server process; move to the database when the app runs on several servers.
    private readonly PartitionedRateLimiter<(int UserId, IPAddress? Address)> _failures =
        PartitionedRateLimiter.Create<(int UserId, IPAddress? Address), (int, IPAddress?)>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = MaxFailures,
                Window = Window,
            }));

    private readonly PartitionedRateLimiter<(int UserId, IPAddress? Address)> _turns =
        PartitionedRateLimiter.Create<(int UserId, IPAddress? Address), (int, IPAddress?)>(key =>
            RateLimitPartition.GetConcurrencyLimiter(key, _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = 1,
                QueueLimit = int.MaxValue,
            }));

    /// <summary>Hold the result while checking a password, so parallel guesses cannot pass the limit together.</summary>
    public ValueTask<RateLimitLease> WaitForTurnAsync(int userId, IPAddress? address, CancellationToken ct) =>
        _turns.AcquireAsync((userId, address), 1, ct);

    public bool IsBlocked(int userId, IPAddress? address) =>
        _failures.GetStatistics((userId, address))?.CurrentAvailablePermits == 0;

    public void RecordFailure(int userId, IPAddress? address) =>
        _failures.AttemptAcquire((userId, address)).Dispose();

    public void Dispose()
    {
        _failures.Dispose();
        _turns.Dispose();
    }
}
