using System.Collections.Concurrent;
using System.Net;

namespace KofiDiscordBridge;

// Sliding-Window-Rate-Limiter pro IP-Adresse. In-Memory - bei Bridge-Restart resettet
// das alle Counter (kurzer "Free Pass"). Für Hobby-Setup ohne externe Redis/DB ok.
internal sealed class RateLimiter
{
    private readonly int _maxRequests;
    private readonly TimeSpan _window;
    private readonly ConcurrentDictionary<string, List<DateTime>> _hits = new();
    private DateTime _lastCleanup = DateTime.UtcNow;

    public RateLimiter(int maxRequests = 10, TimeSpan? window = null)
    {
        _maxRequests = maxRequests;
        _window = window ?? TimeSpan.FromMinutes(1);
    }

    public bool Allow(IPAddress? ip)
    {
        string key = ip?.ToString() ?? "unknown";
        var now = DateTime.UtcNow;

        if (now - _lastCleanup > TimeSpan.FromMinutes(5))
        {
            CleanupOldEntries(now);
            _lastCleanup = now;
        }

        var list = _hits.GetOrAdd(key, _ => new List<DateTime>());
        lock (list)
        {
            var cutoff = now - _window;
            list.RemoveAll(t => t < cutoff);

            if (list.Count >= _maxRequests) return false;

            list.Add(now);
            return true;
        }
    }

    private void CleanupOldEntries(DateTime now)
    {
        var cutoff = now - _window;
        foreach (var kv in _hits)
        {
            lock (kv.Value)
            {
                kv.Value.RemoveAll(t => t < cutoff);
                if (kv.Value.Count == 0) _hits.TryRemove(kv.Key, out _);
            }
        }
    }
}
