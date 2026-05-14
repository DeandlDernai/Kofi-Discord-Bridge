using System.Collections.Concurrent;
using System.Net;

namespace KofiDiscordBridge;

// Ergebnis eines Rate-Limit-Checks.
//   Allowed      - Request darf durch
//   ShouldLog    - true nur beim ERSTEN Block einer IP im Zeitfenster; verhindert
//                  dass ein Scanner mit hunderten Requests das security.log flutet
//   BlockedCount - wieviele Requests dieser IP seit dem letzten Log geblockt wurden
//                  (nur gesetzt wenn ShouldLog true ist)
internal readonly record struct RateLimitResult(bool Allowed, bool ShouldLog, int BlockedCount);

// Sliding-Window-Rate-Limiter pro IP-Adresse. In-Memory - bei Bridge-Restart resettet
// das alle Counter (kurzer "Free Pass"). Für Hobby-Setup ohne externe Redis/DB ok.
internal sealed class RateLimiter
{
    // Pro IP: die Request-Zeitstempel im Fenster + der Stand des Block-Loggings.
    private sealed class Entry
    {
        public readonly List<DateTime> Hits = new();
        public DateTime LastBlockLog = DateTime.MinValue;
        public int BlockedSinceLog;
    }

    private readonly int _maxRequests;
    private readonly TimeSpan _window;
    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private DateTime _lastCleanup = DateTime.UtcNow;

    public RateLimiter(int maxRequests = 10, TimeSpan? window = null)
    {
        _maxRequests = maxRequests;
        _window = window ?? TimeSpan.FromMinutes(1);
    }

    public RateLimitResult Allow(IPAddress? ip)
    {
        string key = ip?.ToString() ?? "unknown";
        var now = DateTime.UtcNow;

        if (now - _lastCleanup > TimeSpan.FromMinutes(5))
        {
            CleanupOldEntries(now);
            _lastCleanup = now;
        }

        var entry = _entries.GetOrAdd(key, _ => new Entry());
        lock (entry)
        {
            var cutoff = now - _window;
            entry.Hits.RemoveAll(t => t < cutoff);

            if (entry.Hits.Count >= _maxRequests)
            {
                // Geblockt. Nur den ersten Block pro Fenster loggen, danach nur zaehlen.
                entry.BlockedSinceLog++;
                if (now - entry.LastBlockLog >= _window)
                {
                    int count = entry.BlockedSinceLog;
                    entry.LastBlockLog = now;
                    entry.BlockedSinceLog = 0;
                    return new RateLimitResult(false, ShouldLog: true, BlockedCount: count);
                }
                return new RateLimitResult(false, ShouldLog: false, BlockedCount: 0);
            }

            entry.Hits.Add(now);
            return new RateLimitResult(true, ShouldLog: false, BlockedCount: 0);
        }
    }

    private void CleanupOldEntries(DateTime now)
    {
        // Hinweis: theoretisch kann zwischen GetOrAdd und lock in Allow() ein Entry
        // hier weggeraeumt werden -> ein einzelner Hit-Tick geht dann verloren.
        // Bewusst akzeptiert: passiert nur bei inaktiven IPs im 5-Min-Cleanup, der
        // Effekt ist minimal, ein sauberer Fix waere mehr Aufwand als der Bug wert.
        var cutoff = now - _window;
        foreach (var kv in _entries)
        {
            lock (kv.Value)
            {
                kv.Value.Hits.RemoveAll(t => t < cutoff);
                // Entry nur wegwerfen wenn: keine Hits mehr, kein offener Block-Zaehler
                // UND der letzte Block-Log ist aelter als ein Fenster. Sonst wuerde eine
                // gerade geloggte IP ihren LastBlockLog verlieren und der naechste Block
                // wuerde sofort wieder geloggt - genau das wollen wir vermeiden.
                bool blockLogExpired = now - kv.Value.LastBlockLog >= _window;
                if (kv.Value.Hits.Count == 0 && kv.Value.BlockedSinceLog == 0 && blockLogExpired)
                {
                    _entries.TryRemove(kv.Key, out _);
                }
            }
        }
    }
}
