# Setup Guide

Admin documentation for self-hosting Kofi-Discord-Bridge.

This guide assumes you know your way around Windows server administration and
have already decided which HTTPS terminator, process supervisor and (optional)
IP-banning tool you want to use. It points you at the options without going
deep on any single one.

## Architecture

```
Internet
   |
   | HTTPS POST  (https://<your-host>/<secret-path>)
   v
[HTTPS terminator]      <- IIS / Nginx / Caddy / Cloudflare Tunnel / ...
   |
   | HTTP POST  (http://127.0.0.1:<port>/<secret-path>)
   v
[KofiDiscordBridge.exe]
   |
   | HTTPS POST  (Discord webhook for the public donor channel)
   +--> Discord
   |
   | HTTPS POST  (optional admin webhook for crashes / security alerts)
   +--> Discord (separate channel)
```

The bridge itself is plain HTTP. TLS termination is delegated to whatever
reverse-proxy / tunnel you prefer. The bridge only needs to be reachable from
that proxy on localhost.

## What you need before you start

- A Discord channel for donor notifications, with a **webhook URL**
  (Channel settings -> Integrations -> Webhooks). Keep it secret.
- A separate Discord channel for admin alerts is recommended but optional.
  Same procedure - just don't mix donor and admin events into the same channel.
- A Ko-fi account with the **Verification Token** from
  https://ko-fi.com/manage/settings -> API tab.
- A way to expose an HTTPS endpoint to the public Internet that forwards
  requests to your bridge (see "HTTPS options" below).

This guide does not walk you through how to obtain these - the respective
docs of Discord and Ko-fi are better at that than I would be.

## Install

1. Grab the latest single-file build from the releases page (or build from
   source - see `CLAUDE.md`).
2. Place the EXE in a folder of your choice. Convention used in the example
   scripts is something like `C:\KofiDiscordBridge\` but anything works.
3. Drop a `appsettings.local.json` next to the EXE. Use
   [`src/KofiDiscordBridge/appsettings.local.json.example`](src/KofiDiscordBridge/appsettings.local.json.example)
   as a starting point. Fill in at least:
   - `DiscordWebhookUrl`
   - `KofiVerificationToken`
   - `ListenPath` (random secret path is a useful defense-in-depth layer)
4. Set up your HTTPS terminator (see below).
5. Start the bridge. The included `scripts/start-bridge.ps1` is idempotent -
   safe to run repeatedly from a watchdog or scheduler.

## Configuration reference

All settings live in `appsettings.json` (defaults, in the repo) and can be
overridden in `appsettings.local.json` (which you create locally, not
committed). Either file may be partial - only fields you actually want to
change need to appear in the local override.

### Listener

| Property | Default | What it does |
|---|---|---|
| `ListenPort` | `8080` | TCP port the bridge listens on. |
| `BindHost` | `127.0.0.1` | `127.0.0.1` = local-only (safe when behind a reverse proxy). `+` / `*` = all interfaces (direct exposure, requires firewall + URL-ACL on Windows). |
| `ListenPath` | `/kofi-webhook` | Path Ko-fi POSTs to. Pick something hard to guess - that's a layer of defense even if your token leaks. |

### Forwarding

| Property | Default | What it does |
|---|---|---|
| `DiscordWebhookUrl` | `""` | Discord webhook URL for the donor channel. Required - bridge refuses to start with empty value. |
| `KofiVerificationToken` | `""` | Ko-fi's verification token. If set, every incoming webhook is checked against it. Strongly recommended. |
| `Template` | `Ein Bohnen-Supporter hat einen Kaffee dagelassen ☕ {message}` | Message template. `{amount}` and `{message}` are placeholders. |
| `ShowAmount` | `false` | Whether to include the donation amount in the Discord message. |
| `ShowMessage` | `true` | Whether to include the donor's message. Donor names are never included regardless. |

### Logging

| Property | Default | What it does |
|---|---|---|
| `LogFile` | `kofibridge.log` | Path to the general log file (relative to the EXE). Empty = console only. |
| `SecurityLogFile` | `security.log` | Separate log file in IPBanCustom format. Empty = security log disabled. |

Both logs rotate daily: the active file keeps its name, the previous day is
renamed to `<name>.log.YYYY-MM-DD`. No retention - clean up archived files
yourself.

### Admin alerts (optional)

| Property | Default | What it does |
|---|---|---|
| `AlertWebhookUrl` | `""` | Separate Discord webhook for admin alerts. Empty = all alerts disabled. |
| `AlertOnStart` | `false` | Send a notification when the bridge boots. |
| `AlertOnCrash` | `true` | Send a notification when an unhandled exception occurs. |
| `AlertOnDiscordFail` | `true` | Send a notification when the donor webhook is unreachable. |
| `AlertCrashRatePerHour` | `10` | Cap on crash/send-fail alerts per rolling hour. Beyond that the log file still records everything but Discord gets quiet. |
| `AlertCrashHardKillThreshold` | `50` | Loop-breaker: if more than this many crashes happen in one hour, the bridge exits (code 99) so a watchdog can restart it cleanly. |
| `AlertOnSecurityEvent` | `true` | Master switch for security event Discord alerts. `false` = no alerts at all (security.log still records everything for IPBan). |
| `AlertOnFailedToken` | `true` | Discord alert on wrong Ko-fi verification token (real attack indicator). _(since v1.0.6)_ |
| `AlertOnBadBody` | `true` | Discord alert on malformed/oversized request body (real attack indicator). _(since v1.0.6)_ |
| `AlertOnRateLimit` | `false` | Discord alert when rate limit is hit. Default off - more diagnostic than attack. _(since v1.0.6)_ |
| `AlertOnUnknownPath` | `false` | Discord alert on unknown URL path (e.g. `/.env`, `/.git/HEAD` scanner probes). Default off - this is Internet background noise, not actionable. _(since v1.0.6)_ |
| `SecurityAlertBurstThreshold` | `5` | After this many security events within the burst window, alerts are silenced for the rest of the day. The log file keeps recording. |
| `SecurityAlertBurstWindowSeconds` | `60` | Burst-detection window in seconds. |

## HTTPS options

Ko-fi requires `https://` for the webhook URL. The bridge itself only speaks
HTTP, so you need something in front of it. Pick whichever fits your existing
infrastructure - any of these work:

- **IIS with URL Rewrite + Application Request Routing (ARR)** - works if you
  already run IIS on the same box. Site-specific reverse-proxy rules let you
  isolate the bridge from other IIS sites.
- **Nginx / Caddy / Traefik** as a standalone reverse-proxy.
- **Cloudflare Tunnel** if you want HTTPS without managing certificates
  yourself and don't mind a third party in the path.
- **Cloud-provider load balancer** with TLS termination, forwarding to the
  bridge's port on the instance.

I won't walk through any of these in detail - they all have good documentation
of their own. What the bridge needs from any of them:

- Listen on `https://your-host/your-secret-path`
- Forward to `http://127.0.0.1:<ListenPort><ListenPath>`
- Preserve the original client IP in the `X-Forwarded-For` header. The
  bridge only trusts this header when the direct remote endpoint is loopback
  (`127.0.0.1`/`::1`) - that's IIS/Nginx/Caddy default behaviour anyway.

## Process supervision

The bridge is a console app. For production, you want something that keeps
it running and restarts it on crashes. Options:

- **Windows Service via `nssm`** (recommended for proper service semantics
  including auto-restart on crash and integration with the Service Control
  Manager).
- **Scheduled Task at boot** plus a periodic watchdog task that calls
  `start-bridge.ps1` (which is idempotent - it does nothing if the bridge
  is already running).
- **Any other process supervisor** you already use (PM2, supervisord-style
  tools, custom scripts).

The included `scripts/start-bridge.ps1` works with any of these - it checks
if the EXE is already running and skips the start if so, so periodic
invocation just acts as a self-heal mechanism.

## IP banning (optional)

The bridge writes a separate `security.log` file in the IPBanCustom standard
format expected by DigitalRuby's [IPBan](https://github.com/DigitalRuby/IPBan):

```
2026-05-14T00:29:06Z, ipban failed login, ip address: 1.2.3.4, source: KofiBridge_FAILED_TOKEN, user: id=abc-123
```

`source` is `KofiBridge_<EVENT>` where `<EVENT>` is one of:
- `FAILED_TOKEN` - verification token mismatch
- `RATE_LIMIT` - more than 10 requests/min from this IP (configurable in code)
- `UNKNOWN_PATH` - request to a path other than `/health` or your `ListenPath`
- `BAD_BODY` - malformed POST body

To wire this into IPBan, add an entry to `ipban.config` (or the override
file, which survives IPBan upgrades) under `LogFilesToParse / LogFiles`
pointing `<PathAndMask>` at the bridge's `security.log`. The default
IPBanCustom regex in IPBan already matches the bridge's output - you don't
need a custom regex.

Other ban systems (Fail2Ban etc.) work similarly: point them at
`security.log` and parse the event names.

## Health check

`GET /health` always responds with `200 OK / ok` - useful for uptime monitors
and load-balancer health checks. It's exempt from the verification token
check (it's a static endpoint) but counts towards the rate limit.

## Logs to look at when things break

- `kofibridge.log` next to the EXE - general INFO / WARN / ERROR.
- `security.log` next to the EXE - security events only, IPBanCustom format.
- `start-bridge.log` next to the EXE - what the start script did (if you use it).

## What this guide intentionally doesn't cover

- How to install IIS, Nginx, Caddy, or any other web server.
- How to get a Let's Encrypt certificate (use win-acme, certbot, Caddy
  auto-HTTPS, etc.).
- How to configure IPBan, Fail2Ban, or similar - they have their own docs.
- How to set up Windows Services (consult `nssm`'s docs or Microsoft's).

Those are general server-admin topics where the existing documentation is
much better than what I could squeeze into a project README.
