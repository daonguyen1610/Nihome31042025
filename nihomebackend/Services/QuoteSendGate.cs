using System.Collections.Concurrent;

namespace NihomeBackend.Services;

/// <summary>Keeps a quote and its customer from being archived while it is being emailed, so no delivery goes unrecorded.</summary>
/// <remarks>shortcut: holds within one backend process; use sp_getapplock if the backend ever runs more than one.</remarks>
public sealed class QuoteSendGate
{
    // Quote id to the customer it is being emailed to; null while no email is on its way.
    private readonly ConcurrentDictionary<int, int?> busy = new();

    /// <summary>Null when the quote is already being sent or archived.</summary>
    public Lease? TryEnter(int quoteId) => busy.TryAdd(quoteId, null) ? new Lease(busy, quoteId) : null;

    public bool IsSendingFor(int customerId) => busy.Values.Contains(customerId);

    public sealed class Lease(ConcurrentDictionary<int, int?> busy, int quoteId) : IDisposable
    {
        public void ForCustomer(int customerId) => busy[quoteId] = customerId;

        public void Dispose() => busy.TryRemove(quoteId, out _);
    }
}
