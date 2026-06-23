using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Web;

namespace KofiDiscordBridge;

// Datenschutz-Prinzip: from_name wird NIE weitergeleitet. Bei is_public=false wird
// gar nichts geschickt (Ko-fi-Vorgabe).
//
// Ko-fi-Webhook-Format:
//   POST application/x-www-form-urlencoded, Body: data=<urlencoded JSON-String>
internal static class Program
{
    private static BridgeConfig _config = null!;
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };
    // Im Reverse-Proxy-Setup hilft das wenig (Client-IP = Proxy-IP, ausser XFF-Auswertung).
    // Im Direct-Setup gegen Skript-Kiddies sinnvoll. IIS hat ergänzend Dynamic IP Restrictions.
    private static readonly RateLimiter _rateLimiter = new(maxRequests: 10, window: TimeSpan.FromMinutes(1));

    public static async Task<int> Main(string[] args)
    {
        try
        {
            _config = BridgeConfig.Load();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FATAL] appsettings.json konnte nicht geladen werden: {ex.Message}");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl))
        {
            Console.Error.WriteLine("[FATAL] DiscordWebhookUrl in appsettings.json ist leer. Bitte eintragen.");
            return 2;
        }

        Logger.Init(_config.LogFile);
        SecurityLogger.Init(_config.SecurityLogFile);
        Alerter.Init(_config);
        var securityGate = new SecurityAlertGate(
            _config.SecurityAlertBurstThreshold,
            TimeSpan.FromSeconds(_config.SecurityAlertBurstWindowSeconds));
        SecurityLogger.EnableAlerts(securityGate, _config.AlertOnSecurityEvent, _config);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception;
            bool hardKill = Alerter.ReportCrash("Unhandled Exception",
                ex?.ToString() ?? e.ExceptionObject?.ToString() ?? "(unknown)");
            if (hardKill)
            {
                Environment.Exit(99);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Alerter.ReportCrash("Unobserved Task Exception", e.Exception.ToString());
            e.SetObserved();
        };
        // BindHost-Normalisierung: HttpListener-Prefix erwartet "+" für alle Interfaces.
        string bindHost = string.IsNullOrWhiteSpace(_config.BindHost) ? "127.0.0.1" : _config.BindHost.Trim();
        if (bindHost == "*" || bindHost == "0.0.0.0") bindHost = "+";
        string version = GetVersion();
        Logger.Info($"Kofi-Discord-Bridge v{version} startet auf {bindHost}:{_config.ListenPort}, Pfad {_config.ListenPath}");
        if (!string.IsNullOrWhiteSpace(_config.SecurityLogFile))
            Logger.Info($"Security-Log aktiv: {_config.SecurityLogFile}");

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://{bindHost}:{_config.ListenPort}/");
        try
        {
            listener.Start();
        }
        catch (HttpListenerException ex)
        {
            Logger.Error($"HttpListener konnte nicht starten: {ex.Message}");
            if (bindHost == "+")
            {
                Logger.Error("Tipp: Unter Windows muss der Port reserviert sein. " +
                             "Als Admin ausführen: netsh http add urlacl url=http://+:" + _config.ListenPort + "/ user=Everyone");
            }
            return 3;
        }

        Logger.Info("Listener läuft. Beenden: Ctrl+C (im Vordergrund) oder Stop-Process / Shutdown (Hidden-Mode).");
        Alerter.Startup(version, bindHost, _config.ListenPort);

        // Graceful shutdown bei Ctrl+C ODER Windows-Shutdown/Logoff (Hidden-Mode).
        // ProcessExit feuert bei "ordentlichen" Signalen, nicht bei Stop-Process -Force.
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            Logger.Info("ProcessExit empfangen - signalisiere Shutdown.");
            try { cts.Cancel(); } catch { }
        };

        // Watchdog für Security-Tageszusammenfassung (siehe SecurityAlertGate).
        using var dailyTimer = new Timer(_ =>
        {
            try
            {
                var summary = securityGate.GetDailySummaryIfDue();
                if (!string.IsNullOrEmpty(summary)) Alerter.Info(summary);
            }
            catch (Exception ex)
            {
                Logger.Warn($"Daily-Summary-Watchdog: {ex.Message}");
            }
        }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

        try
        {
            while (!cts.IsCancellationRequested)
            {
                var contextTask = listener.GetContextAsync();
                var completedTask = await Task.WhenAny(contextTask, Task.Delay(Timeout.Infinite, cts.Token)).ConfigureAwait(false);
                if (completedTask != contextTask) break;
                var context = await contextTask.ConfigureAwait(false);
                _ = Task.Run(() => HandleRequestAsync(context));
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            listener.Stop();
            Logger.Info("Listener gestoppt. Auf Wiedersehen.");
        }
        return 0;
    }

    // Ko-fi-Payloads sind ~1-2 KB. Alles ueber 64 KB ist kein echter Webhook.
    private const long MaxBodyBytes = 64 * 1024;

    private static async Task HandleRequestAsync(HttpListenerContext ctx)
    {
        try
        {
            string path = ctx.Request.Url?.AbsolutePath ?? "";
            var clientIp = ClientIp.Resolve(
                ctx.Request.RemoteEndPoint?.Address,
                ctx.Request.Headers["X-Forwarded-For"]);

            // Health-Endpoint haengt am geheimen ListenPath (<ListenPath>/health),
            // damit ihn nur jemand erreicht der den Pfad kennt. Kein Rate-Limit:
            // wer den geheimen Pfad kennt, ist im Vertrauenskreis.
            string healthPath = _config.ListenPath.TrimEnd('/') + "/health";
            if (ctx.Request.HttpMethod == "GET" && path.Equals(healthPath, StringComparison.OrdinalIgnoreCase))
            {
                await RespondAsync(ctx, 200, "ok").ConfigureAwait(false);
                return;
            }

            // Rate-Limit gilt auch für Wrong-Methods/Wrong-Paths, damit Brute-Scanner
            // nicht hunderte 404 abgreifen können. Geblockte Requests werden nur einmal
            // pro IP/Zeitfenster geloggt - sonst flutet ein Scanner das security.log.
            var rl = _rateLimiter.Allow(clientIp);
            if (!rl.Allowed)
            {
                if (rl.ShouldLog)
                {
                    SecurityLogger.Log(SecurityEvent.RATE_LIMIT, clientIp?.ToString(),
                        $"{rl.BlockedCount} blocked in window");
                }
                await RespondAsync(ctx, 429, "Too Many Requests").ConfigureAwait(false);
                return;
            }

            if (ctx.Request.HttpMethod != "POST" || !path.Equals(_config.ListenPath, StringComparison.OrdinalIgnoreCase))
            {
                SecurityLogger.Log(SecurityEvent.UNKNOWN_PATH, clientIp?.ToString(), $"{ctx.Request.HttpMethod} {path}");
                await RespondAsync(ctx, 404, "Not Found").ConfigureAwait(false);
                return;
            }

            // Body-Groesse begrenzen bevor wir lesen (DoS-Schutz, greift auch im
            // Direct-Setup ohne IIS davor). Ko-fi sendet immer mit Content-Length.
            if (ctx.Request.ContentLength64 > MaxBodyBytes)
            {
                SecurityLogger.Log(SecurityEvent.BAD_BODY, clientIp?.ToString(), $"body too large ({ctx.Request.ContentLength64} bytes)");
                await RespondAsync(ctx, 413, "Payload Too Large").ConfigureAwait(false);
                return;
            }

            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, ctx.Request.ContentEncoding))
            {
                body = await reader.ReadToEndAsync().ConfigureAwait(false);
            }

            // Ko-fi schickt application/x-www-form-urlencoded mit "data="-Feld;
            // manche Test-Tools senden auch direkt JSON - beides akzeptieren.
            string? dataJson = null;
            if (body.StartsWith("data=", StringComparison.OrdinalIgnoreCase))
            {
                dataJson = HttpUtility.UrlDecode(body.Substring("data=".Length));
            }
            else if (body.TrimStart().StartsWith("{"))
            {
                dataJson = body;
            }

            if (string.IsNullOrWhiteSpace(dataJson))
            {
                SecurityLogger.Log(SecurityEvent.BAD_BODY, clientIp?.ToString(), "empty body");
                await RespondAsync(ctx, 400, "Bad Request").ConfigureAwait(false);
                return;
            }

            KofiPayload payload;
            try
            {
                payload = JsonSerializer.Deserialize<KofiPayload>(dataJson, JsonOpts) ?? throw new Exception("null");
            }
            catch (Exception ex)
            {
                SecurityLogger.Log(SecurityEvent.BAD_BODY, clientIp?.ToString(), $"bad json: {ex.Message}");
                await RespondAsync(ctx, 400, "Bad JSON").ConfigureAwait(false);
                return;
            }

            if (!string.IsNullOrEmpty(_config.KofiVerificationToken))
            {
                if (payload.VerificationToken != _config.KofiVerificationToken)
                {
                    SecurityLogger.Log(SecurityEvent.FAILED_TOKEN, clientIp?.ToString(), $"id={payload.MessageId}");
                    // Trotzdem 200, damit Ko-fi nicht ewig retried bei Konfig-Fehlern.
                    await RespondAsync(ctx, 200, "ok").ConfigureAwait(false);
                    return;
                }
            }

            // is_public=false MUSS respektiert werden (Ko-fi-Vorgabe).
            if (!payload.IsPublic)
            {
                Logger.Info($"Spende {payload.MessageId} ist is_public=false -> nicht weiterleiten (Datenschutz).");
                await RespondAsync(ctx, 200, "ok").ConfigureAwait(false);
                return;
            }

            string discordText = BuildDiscordMessage(payload);
            Logger.Info($"Spende {payload.MessageId} ({payload.Type}, {payload.Amount} {payload.Currency}) -> Discord");
            bool ok = await SendToDiscordAsync(discordText).ConfigureAwait(false);
            if (!ok)
            {
                Alerter.DiscordSendFailed($"Spende {payload.MessageId} konnte nicht in den Discord-Channel gepostet werden.");
            }

            await RespondAsync(ctx, 200, "ok").ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Error($"HandleRequest crashed: {ex}");
            try { await RespondAsync(ctx, 500, "Internal Error").ConfigureAwait(false); } catch { }
        }
    }

    private static string BuildDiscordMessage(KofiPayload p)
    {
        // Klarname wird NIE eingebaut - p.FromName ist absichtlich nicht im Replacement.
        string template = _config.Template ?? "Ein Bohnen-Supporter hat einen Kaffee dagelassen ☕ {message}";

        string amount = "";
        if (_config.ShowAmount && !string.IsNullOrEmpty(p.Amount))
        {
            amount = $"{p.Amount} {p.Currency}".Trim();
        }
        string message = "";
        if (_config.ShowMessage && !string.IsNullOrWhiteSpace(p.Message))
        {
            message = "\n> \"" + SanitizeDonorMessage(p.Message) + "\"";
        }

        return template.Replace("{amount}", amount).Replace("{message}", message);
    }

    // Spender-Nachricht ist Fremd-Input fuer einen Discord-Webhook: Newlines raus
    // (Blockquote-Ausbruch), @everyone/@here neutralisieren, auf 500 Zeichen kuerzen.
    internal static string SanitizeDonorMessage(string raw)
    {
        string s = raw.Trim();
        if (s.Length > 500) s = s.Substring(0, 500) + "...";
        s = s.Replace('\r', ' ').Replace('\n', ' ');
        return s.Replace("@everyone", "@​everyone").Replace("@here", "@​here");
    }

    private static async Task<bool> SendToDiscordAsync(string content)
    {
        try
        {
            var json = JsonSerializer.Serialize(new { content }, JsonOpts);
            using var req = new HttpRequestMessage(HttpMethod.Post, _config.DiscordWebhookUrl);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            var resp = await _http.SendAsync(req).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                Logger.Error($"Discord-API antwortet {(int)resp.StatusCode}: {body}");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error($"Discord-Send-Exception: {ex.Message}");
            return false;
        }
    }

    private static async Task RespondAsync(HttpListenerContext ctx, int statusCode, string body)
    {
        ctx.Response.StatusCode = statusCode;
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(body);
        ctx.Response.ContentLength64 = bytes.Length;
        await ctx.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        ctx.Response.Close();
    }

    // Version aus AssemblyInformationalVersion lesen - so muss sie nur in .csproj gepflegt werden.
    private static string GetVersion()
    {
        var asm = Assembly.GetExecutingAssembly();
        return asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? asm.GetName().Version?.ToString()
            ?? "0.0.0";
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };
}
