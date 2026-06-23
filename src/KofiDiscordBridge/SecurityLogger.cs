namespace KofiDiscordBridge;

// Format folgt dem IPBanCustom-Standard von DigitalRuby.IPBan:
//   <timestamp>, ipban failed login, ip address: <ip>, source: <source>, user: <user>
// Damit greift der IPBanCustom-Eintrag aus der Default-ipban.config direkt -
// keine Custom-Regex nötig. <source> wird "KofiBridge_<EVENT>" damit IPBan die
// 4 Event-Typen einzeln statistisch sieht.
//
// Wichtig: das Format darf nicht geändert werden, sonst brechen IPBan-Regeln.
internal static class SecurityLogger
{
    private static string? _logFile;
    private static DateOnly _currentDay;
    private static readonly object _lock = new();
    private static SecurityAlertGate? _gate;
    private static bool _alertEnabled;
    // Per-Event-Map. Default: alle aus, wird in EnableAlerts gesetzt.
    // Wenn Master-Schalter (_alertEnabled) aus, sind diese Flags egal.
    private static Dictionary<SecurityEvent, bool> _alertByEvent = new();

    public static void Init(string? logFile)
    {
        if (string.IsNullOrWhiteSpace(logFile))
        {
            _logFile = null;
            return;
        }
        _logFile = Path.IsPathRooted(logFile) ? logFile : Path.Combine(AppContext.BaseDirectory, logFile);
        var dir = Path.GetDirectoryName(_logFile);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        _currentDay = DateOnly.FromDateTime(DateTime.Now);
    }

    public static void EnableAlerts(SecurityAlertGate gate, bool enabled, BridgeConfig cfg)
    {
        _gate = gate;
        _alertEnabled = enabled && Alerter.IsConfigured;
        _alertByEvent = new Dictionary<SecurityEvent, bool>
        {
            [SecurityEvent.FAILED_TOKEN] = cfg.AlertOnFailedToken,
            [SecurityEvent.BAD_BODY] = cfg.AlertOnBadBody,
            [SecurityEvent.RATE_LIMIT] = cfg.AlertOnRateLimit,
            [SecurityEvent.UNKNOWN_PATH] = cfg.AlertOnUnknownPath,
        };
    }

    public static SecurityAlertGate? Gate => _gate;

    public static void Log(SecurityEvent ev, string? ip, string? context = null)
    {
        if (_logFile == null) return;
        if (string.IsNullOrEmpty(ip)) ip = "unknown";

        // IPBanCustom-Format. <user> verwenden wir für den Kontext (message_id, Pfad etc.),
        // weil IPBan das Feld als Identifier loggt aber nicht für's Banning braucht.
        string userField = string.IsNullOrEmpty(context) ? "-" : SanitizeForLog(context);
        string timestamp = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        string line = $"{timestamp}, ipban failed login, ip address: {ip}, source: KofiBridge_{ev}, user: {userField}";

        // Auch ins Haupt-Log fürs Debugging - security.log bleibt sauber für IPBan.
        Logger.Warn($"Security: {ev} from {ip}{(string.IsNullOrEmpty(context) ? "" : " - " + context)}");

        lock (_lock)
        {
            try
            {
                LogRotation.RotateIfDayChanged(_logFile, ref _currentDay);
                File.AppendAllText(_logFile, line + Environment.NewLine);
            }
            catch { /* Logging darf nichts kaputt machen */ }
        }

        if (!_alertEnabled || _gate == null) return;
        // Per-Event-Filter: User kann pro Event-Typ entscheiden ob ein Discord-Alert
        // raus geht. Default: FailedToken+BadBody=an (echte Angriffe), RateLimit+
        // UnknownPath=aus (Internet-Scanner-Hintergrundstrahlung wie /.env-Probes).
        // security.log schreibt weiter ALLES - IPBan greift unabhaengig davon.
        if (_alertByEvent.TryGetValue(ev, out bool eventAlertEnabled) && !eventAlertEnabled) return;
        var decision = _gate.Evaluate(ev.ToString(), ip);
        switch (decision)
        {
            case SecurityAlertDecision.Send:
                string text = $"{ev} from `{ip}`";
                if (!string.IsNullOrEmpty(context)) text += $" - {context}";
                Alerter.Security(text);
                break;
            case SecurityAlertDecision.MuteNow:
                Alerter.Security("**Security-Alert-Limit erreicht.** Mehr als der konfigurierte Burst-Threshold an Security-Events in kurzer Zeit. Weitere Discord-Alerts für Security-Events sind heute deaktiviert. Events werden weiter in security.log geschrieben. Reset um Mitternacht (lokale Zeit).");
                break;
            case SecurityAlertDecision.Silent:
                break;
        }
    }

    // Kommas und Newlines würden den IPBan-Parser durcheinander bringen.
    private static string SanitizeForLog(string s)
    {
        return s.Replace(',', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim();
    }
}

internal enum SecurityEvent
{
    FAILED_TOKEN,
    RATE_LIMIT,
    UNKNOWN_PATH,
    BAD_BODY
}
