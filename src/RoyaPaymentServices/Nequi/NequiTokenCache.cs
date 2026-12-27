using System.Collections.Concurrent;

namespace RoyaPaymentServices.Nequi;

/// <summary>
/// Thread-safe, in-process cache for Nequi OAuth2 client-credentials tokens, keyed by an arbitrary string
/// (e.g. the OAuth client id) so distinct credential sets — sandbox vs. production — can be cached
/// independently. Register as a singleton; <see cref="NequiClient" /> can be created per-scope/transient and
/// still share cached tokens through this.
/// </summary>
public sealed class NequiTokenCache
{
    private readonly ConcurrentDictionary<string, NequiTokenResult> _tokens = new();

    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Returns the cached token if it has more than 60 seconds left, otherwise calls <paramref name="fetch" /> and caches the result.</summary>
    public async Task<NequiTokenResult?> GetOrFetchAsync(string cacheKey, Func<CancellationToken, Task<NequiTokenResult?>> fetch, CancellationToken ct = default)
    {
        if (_tokens.TryGetValue(cacheKey, out var cached) && cached.ExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(60))
        {
            return cached;
        }
        await _lock.WaitAsync(ct);
        try
        {
            if (_tokens.TryGetValue(cacheKey, out var recheck) && recheck.ExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(60))
            {
                return recheck;
            }
            var fetched = await fetch(ct);
            if (fetched is not null)
            {
                _tokens[cacheKey] = fetched;
            }
            return fetched;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Invalidate(string cacheKey)
    {
        _tokens.TryRemove(cacheKey, out _);
    }
}
