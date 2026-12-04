using System.Net;
using System.Threading.RateLimiting;

namespace NihomeBackend.Services;

/// <summary>
/// Stops password guessing. Failures count per account and IP address, so one person's
/// mistakes do not block colleagues in the same office, nor the same person elsewhere.
/// </summary>
public sealed class LoginThrottle : IDisposable
{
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

    public bool IsBlocked(int userId, IPAddress? address) =>
        _failures.GetStatistics((userId, address))?.CurrentAvailablePermits == 0;

    public void RecordFailure(int userId, IPAddress? address) =>
        _failures.AttemptAcquire((userId, address)).Dispose();

    public void Dispose() => _failures.Dispose();
}
