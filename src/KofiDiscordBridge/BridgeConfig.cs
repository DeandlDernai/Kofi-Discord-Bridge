using System.Text.Json;

namespace KofiDiscordBridge;

// Bewusst simpel - kein Microsoft.Extensions.Configuration damit die EXE schlank bleibt
// und keine Abhängigkeiten hat. appsettings.local.json überlagert einzelne Werte für
// Geheimnisse (DiscordWebhookUrl, KofiVerificationToken) - die Datei ist in .gitignore.
public sealed class BridgeConfig
{
    public int ListenPort { get; init; } = 8080;
    // "127.0.0.1" = nur lokal (hinter Reverse-Proxy). "+" = alle Interfaces (Direkt-Setup).
    public string BindHost { get; init; } = "127.0.0.1";
    public string ListenPath { get; init; } = "/kofi-webhook";
    public string DiscordWebhookUrl { get; init; } = "";
    public string KofiVerificationToken { get; init; } = "";
    public bool ShowAmount { get; init; } = false;
    public bool ShowMessage { get; init; } = true;
    public string Template { get; init; } = "Ein Bohnen-Supporter hat einen Kaffee dagelassen ☕ {message}";
    public string LogFile { get; init; } = "kofibridge.log";
    public string SecurityLogFile { get; init; } = "security.log";

    // Separater Discord-Channel für Admin-Alerts. Leer = Alerts deaktiviert.
    // Niemand will Spender und Crashes im gleichen Channel.
    public string AlertWebhookUrl { get; init; } = "";
    public bool AlertOnStart { get; init; } = false;
    public bool AlertOnCrash { get; init; } = true;
    public bool AlertOnDiscordFail { get; init; } = true;
    public int AlertCrashRatePerHour { get; init; } = 10;
    // Notausschalter gegen Endlos-Crash-Loops: bei >N Crashes/h beendet sich die Bridge.
    public int AlertCrashHardKillThreshold { get; init; } = 50;

    // Master-Schalter fuer alle Security-Alerts. Wenn false -> kein Discord-Alert,
    // egal welche Per-Event-Flags gesetzt sind. security.log bleibt unveraendert
    // (IPBan greift weiter).
    public bool AlertOnSecurityEvent { get; init; } = true;

    // Per-Event-Toggles - nur relevant wenn AlertOnSecurityEvent=true.
    // Defaults: echte Angriffe an (FailedToken, BadBody), Noise aus (RateLimit,
    // UnknownPath). UnknownPath ist 99% Internet-Scanner-Hintergrundstrahlung
    // (/.env, /.git/HEAD, /robots.txt) und stoert nur. Wer den Trafficstrom
    // mitlesen will, holt sich die Events aus security.log.
    public bool AlertOnFailedToken { get; init; } = true;
    public bool AlertOnBadBody { get; init; } = true;
    public bool AlertOnRateLimit { get; init; } = false;
    public bool AlertOnUnknownPath { get; init; } = false;

    public int SecurityAlertBurstThreshold { get; init; } = 5;
    public int SecurityAlertBurstWindowSeconds { get; init; } = 60;

    public static BridgeConfig Load()
    {
        string basePath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        string localPath = Path.Combine(AppContext.BaseDirectory, "appsettings.local.json");

        if (!File.Exists(basePath))
        {
            throw new FileNotFoundException($"appsettings.json nicht gefunden unter: {basePath}");
        }

        var bridge = ReadBridgeSection(basePath);
        JsonElement? localBridge = null;
        JsonDocument? localDoc = null;
        if (File.Exists(localPath))
        {
            localDoc = JsonDocument.Parse(File.ReadAllText(localPath),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
            if (localDoc.RootElement.TryGetProperty("Bridge", out var lb))
            {
                localBridge = lb;
            }
        }

        try
        {
            return new BridgeConfig
            {
                ListenPort = GetInt(bridge, localBridge, "ListenPort", 8080),
                BindHost = GetString(bridge, localBridge, "BindHost", "127.0.0.1"),
                ListenPath = GetString(bridge, localBridge, "ListenPath", "/kofi-webhook"),
                DiscordWebhookUrl = GetString(bridge, localBridge, "DiscordWebhookUrl", ""),
                KofiVerificationToken = GetString(bridge, localBridge, "KofiVerificationToken", ""),
                ShowAmount = GetBool(bridge, localBridge, "ShowAmount", false),
                ShowMessage = GetBool(bridge, localBridge, "ShowMessage", true),
                Template = GetString(bridge, localBridge, "Template", "Ein Bohnen-Supporter hat einen Kaffee dagelassen ☕ {message}"),
                LogFile = GetString(bridge, localBridge, "LogFile", "kofibridge.log"),
                SecurityLogFile = GetString(bridge, localBridge, "SecurityLogFile", "security.log"),
                AlertWebhookUrl = GetString(bridge, localBridge, "AlertWebhookUrl", ""),
                AlertOnStart = GetBool(bridge, localBridge, "AlertOnStart", false),
                AlertOnCrash = GetBool(bridge, localBridge, "AlertOnCrash", true),
                AlertOnDiscordFail = GetBool(bridge, localBridge, "AlertOnDiscordFail", true),
                AlertCrashRatePerHour = GetInt(bridge, localBridge, "AlertCrashRatePerHour", 10),
                AlertCrashHardKillThreshold = GetInt(bridge, localBridge, "AlertCrashHardKillThreshold", 50),
                AlertOnSecurityEvent = GetBool(bridge, localBridge, "AlertOnSecurityEvent", true),
                AlertOnFailedToken = GetBool(bridge, localBridge, "AlertOnFailedToken", true),
                AlertOnBadBody = GetBool(bridge, localBridge, "AlertOnBadBody", true),
                AlertOnRateLimit = GetBool(bridge, localBridge, "AlertOnRateLimit", false),
                AlertOnUnknownPath = GetBool(bridge, localBridge, "AlertOnUnknownPath", false),
                SecurityAlertBurstThreshold = GetInt(bridge, localBridge, "SecurityAlertBurstThreshold", 5),
                SecurityAlertBurstWindowSeconds = GetInt(bridge, localBridge, "SecurityAlertBurstWindowSeconds", 60)
            };
        }
        finally
        {
            localDoc?.Dispose();
        }
    }

    private static JsonElement ReadBridgeSection(string path)
    {
        string json = File.ReadAllText(path);
        var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        if (!doc.RootElement.TryGetProperty("Bridge", out var bridge))
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}: 'Bridge'-Sektion fehlt.");
        }
        // .Clone() löst JsonElement vom Document, damit doc disposed werden kann.
        return bridge.Clone();
    }

    private static string GetString(JsonElement baseEl, JsonElement? overlay, string name, string def)
    {
        if (overlay.HasValue && overlay.Value.TryGetProperty(name, out var ov) && ov.ValueKind == JsonValueKind.String)
            return ov.GetString() ?? def;
        return TryGetString(baseEl, name, def);
    }
    private static int GetInt(JsonElement baseEl, JsonElement? overlay, string name, int def)
    {
        if (overlay.HasValue && overlay.Value.TryGetProperty(name, out var ov) && ov.ValueKind == JsonValueKind.Number)
            return ov.GetInt32();
        return TryGetInt(baseEl, name, def);
    }
    private static bool GetBool(JsonElement baseEl, JsonElement? overlay, string name, bool def)
    {
        if (overlay.HasValue && overlay.Value.TryGetProperty(name, out var ov) && (ov.ValueKind == JsonValueKind.True || ov.ValueKind == JsonValueKind.False))
            return ov.GetBoolean();
        return TryGetBool(baseEl, name, def);
    }

    private static string TryGetString(JsonElement el, string name, string def)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? def) : def;
    private static int TryGetInt(JsonElement el, string name, int def)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : def;
    private static bool TryGetBool(JsonElement el, string name, bool def)
        => el.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False) ? v.GetBoolean() : def;
}
