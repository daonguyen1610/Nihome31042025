using System.Collections.Concurrent;

namespace NihomeBackend.Services;

/// <summary>Keeps a quote from being archived while it is being emailed, so no delivery goes unrecorded.</summary>
/// <remarks>shortcut: holds within one backend process; use sp_getapplock if the backend ever runs more than one.</remarks>
public sealed class QuoteSendGate
{
    private readonly ConcurrentDictionary<int, bool> busy = new();

    /// <summary>Null when the quote is already being sent or archived.</summary>
    public IDisposable? TryEnter(int quoteId) => busy.TryAdd(quoteId, true) ? new Lease(busy, quoteId) : null;

    private sealed class Lease(ConcurrentDictionary<int, bool> busy, int quoteId) : IDisposable
    {
        public void Dispose() => busy.TryRemove(quoteId, out _);
    }
}
