namespace KofiDiscordBridge;

// Anti-Spam für Security-Alerts:
//   - Normalbetrieb: jeder Event geht raus + ins Logfile.
//   - Mehr als Threshold Events in BurstWindow: einmalige Sammelmeldung,
//     dann bis Mitternacht (lokale Zeit) keine weiteren Discord-Alerts -
//     das Logfile schreibt aber weiter alles.
//   - Um Mitternacht: Reset. Wenn der Tag gemuted war, Tageszusammenfassung
//     ("heute X Events, Top-IPs ...").
//
// Zähler sind in-memory, Bridge-Restart resettet das (akzeptabel).
internal sealed class SecurityAlertGate
{
    private readonly int _burstThreshold;
    private readonly TimeSpan _burstWindow;

    private readonly Queue<DateTime> _recentEvents = new();
    private readonly Dictionary<string, int> _todayCountsByEvent = new();
    private readonly Dictionary<string, int> _todayCountsByIp = new();
    private bool _mutedToday = false;
    private DateOnly _currentDay = DateOnly.FromDateTime(DateTime.Now);
    private readonly object _lock = new();

    public SecurityAlertGate(int burstThreshold, TimeSpan burstWindow)
    {
        _burstThreshold = burstThreshold;
        _burstWindow = burstWindow;
    }

    // Caller-Pflicht: Event wurde bereits in's security.log geschrieben.
    // Diese Methode entscheidet nur über Discord-Versand.
    public SecurityAlertDecision Evaluate(string evName, string? ip)
    {
        lock (_lock)
        {
            HandleDayChange();
            _todayCountsByEvent[evName] = _todayCountsByEvent.GetValueOrDefault(evName) + 1;
            if (!string.IsNullOrEmpty(ip))
                _todayCountsByIp[ip] = _todayCountsByIp.GetValueOrDefault(ip) + 1;

            if (_mutedToday) return SecurityAlertDecision.Silent;

            var now = DateTime.UtcNow;
            _recentEvents.Enqueue(now);
            while (_recentEvents.Count > 0 && (now - _recentEvents.Peek()) > _burstWindow)
                _recentEvents.Dequeue();

            if (_recentEvents.Count > _burstThreshold)
            {
                _mutedToday = true;
                return SecurityAlertDecision.MuteNow;
            }
            return SecurityAlertDecision.Send;
        }
    }

    // Vom Watchdog-Timer aufgerufen. Liefert die Tageszusammenfassung nur dann,
    // wenn der Tag wechselt UND gemuted war.
    public string? GetDailySummaryIfDue()
    {
        lock (_lock)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (today == _currentDay) return null;

            string? summary = null;
            if (_mutedToday)
            {
                int totalEvents = 0;
                foreach (var v in _todayCountsByEvent.Values) totalEvents += v;
                var topIps = _todayCountsByIp
                    .OrderByDescending(kv => kv.Value)
                    .Take(5)
                    .Select(kv => $"`{kv.Key}` ({kv.Value}x)")
                    .ToList();
                var byType = _todayCountsByEvent
                    .OrderByDescending(kv => kv.Value)
                    .Select(kv => $"{kv.Key}: {kv.Value}")
                    .ToList();
                summary = $":bar_chart: **Security-Tageszusammenfassung {_currentDay:yyyy-MM-dd}**\n" +
                          $"Insgesamt {totalEvents} Events (Discord-Alerts waren ab Burst-Trigger deaktiviert).\n" +
                          $"Top-IPs: {(topIps.Count > 0 ? string.Join(", ", topIps) : "-")}\n" +
                          $"Nach Typ: {(byType.Count > 0 ? string.Join(", ", byType) : "-")}";
            }
            _todayCountsByEvent.Clear();
            _todayCountsByIp.Clear();
            _recentEvents.Clear();
            _mutedToday = false;
            _currentDay = today;
            return summary;
        }
    }

    private void HandleDayChange()
    {
        // Summary-Generierung läuft im Watchdog-Thread (GetDailySummaryIfDue).
        // Hier nur Reset.
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (today == _currentDay) return;
        _todayCountsByEvent.Clear();
        _todayCountsByIp.Clear();
        _recentEvents.Clear();
        _mutedToday = false;
        _currentDay = today;
    }
}

internal enum SecurityAlertDecision
{
    Send,
    MuteNow,
    Silent
}
