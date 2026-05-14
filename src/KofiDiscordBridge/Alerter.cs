using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace KofiDiscordBridge;

// Alerts gehen an einen separaten Discord-Webhook (Admin-Channel, NIE Spender-Channel).
//
// Fail-safe: wenn der Alert-Webhook selbst nicht erreichbar ist, crasht die Bridge nicht -
// nur WARN ins Logfile.
//
// Rate-Limiting:
//   - Crash/SendFail: max N/h via _crashRatePerHour, drüber nur Logfile.
//     Bei >_crashHardKillThreshold/h beendet sich die Bridge (Loop-Breaker).
//   - Security: durch SecurityAlertGate gesteuert (eigene Logik).
internal static class Alerter
{
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };

    private static string? _webhookUrl;
    private static bool _alertOnStart;
    private static bool _alertOnCrash;
    private static bool _alertOnDiscordFail;
    private static int _crashRatePerHour;
    private static int _crashHardKillThreshold;

    private static readonly Queue<DateTime> _crashTimes = new();
    private static readonly object _crashLock = new();

    public static void Init(BridgeConfig cfg)
    {
        _webhookUrl = string.IsNullOrWhiteSpace(cfg.AlertWebhookUrl) ? null : cfg.AlertWebhookUrl;
        _alertOnStart = cfg.AlertOnStart;
        _alertOnCrash = cfg.AlertOnCrash;
        _alertOnDiscordFail = cfg.AlertOnDiscordFail;
        _crashRatePerHour = cfg.AlertCrashRatePerHour;
        _crashHardKillThreshold = cfg.AlertCrashHardKillThreshold;
    }

    public static bool IsConfigured => _webhookUrl != null;

    public static void Startup(string version, string bindHost, int port)
    {
        if (!_alertOnStart) return;
        TrySend($":green_circle: Kofi-Discord-Bridge v{version} gestartet auf `{bindHost}:{port}`");
    }

    // Returns true wenn der Caller einen Hard-Kill auslösen soll (Loop-Breaker).
    public static bool ReportCrash(string title, string detail)
    {
        Logger.Error($"{title}: {detail}");
        if (!_alertOnCrash) return false;

        bool hardKill = TouchAndShouldHardKill();
        if (CountInLastHour() <= _crashRatePerHour)
        {
            TrySend($":red_circle: **{title}**\n```\n{Truncate(detail, 1500)}\n```");
        }
        if (hardKill)
        {
            TrySend($":bangbang: **Notausschalter:** {_crashHardKillThreshold} Crashes in einer Stunde - Bridge beendet sich. Service-Watchdog soll sie neu starten und das Problem möglichst auflösen.");
        }
        return hardKill;
    }

    public static void DiscordSendFailed(string detail)
    {
        Logger.Error($"Discord-Send fehlgeschlagen: {detail}");
        if (!_alertOnDiscordFail) return;

        TouchAndShouldHardKill();
        if (CountInLastHour() <= _crashRatePerHour)
        {
            TrySend($":warning: **Discord-Send fehlgeschlagen**\n```\n{Truncate(detail, 1500)}\n```");
        }
    }

    public static void Security(string text)
    {
        TrySend($":lock: {text}");
    }

    public static void Info(string text)
    {
        TrySend(text);
    }

    private static void TrySend(string content)
    {
        if (_webhookUrl == null) return;
        // Fire-and-forget. Bei Fehler nur WARN, niemals crash.
        _ = Task.Run(async () =>
        {
            try
            {
                var json = JsonSerializer.Serialize(new { content });
                using var req = new HttpRequestMessage(HttpMethod.Post, _webhookUrl);
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                var resp = await _http.SendAsync(req).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    Logger.Warn($"Alert-Send antwortete {(int)resp.StatusCode} - Alert verworfen, schreibe nur ins Logfile.");
                }
            }
            catch (Exception ex)
            {
                Logger.Warn($"Alert-Send Exception: {ex.Message} - Alert verworfen, schreibe nur ins Logfile.");
            }
        });
    }

    private static bool TouchAndShouldHardKill()
    {
        lock (_crashLock)
        {
            var now = DateTime.UtcNow;
            _crashTimes.Enqueue(now);
            while (_crashTimes.Count > 0 && (now - _crashTimes.Peek()) > TimeSpan.FromHours(1))
                _crashTimes.Dequeue();
            return _crashTimes.Count >= _crashHardKillThreshold;
        }
    }

    private static int CountInLastHour()
    {
        lock (_crashLock)
        {
            var now = DateTime.UtcNow;
            while (_crashTimes.Count > 0 && (now - _crashTimes.Peek()) > TimeSpan.FromHours(1))
                _crashTimes.Dequeue();
            return _crashTimes.Count;
        }
    }

    private static string Truncate(string s, int max)
        => string.IsNullOrEmpty(s) ? s : (s.Length <= max ? s : s.Substring(0, max) + "...");
}
