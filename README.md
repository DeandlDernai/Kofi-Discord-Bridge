# Kofi-Discord-Bridge

A small, self-hosted bridge that forwards [Ko-fi](https://ko-fi.com) donation
webhooks to a [Discord](https://discord.com) channel - **anonymously by default**.

Built in .NET 9, single-file Windows executable, no third-party SaaS in the middle.

## Status

**Early access.** This is young software - the v1.0.x line is the first
public release series. It runs in production on my own server, but expect
rough edges.

## Why?

Ko-fi sends webhooks in `application/x-www-form-urlencoded` format with a JSON
body. Discord expects JSON in its own webhook format. This little service
translates between the two - and strips supporter names so your channel stays
privacy-friendly.

## Who is this for?

**This is not a plug-and-play tool for everyone.** To run the bridge you need:

- A server that's **online 24/7** (your own server, a VPS, a root server -
  not your laptop). Ko-fi needs to reach the webhook endpoint at any time.
- A **public IP or domain** and the ability to expose an HTTPS endpoint.
- Comfort with **server administration** - setting up a reverse proxy (IIS,
  Nginx, Caddy, ...), TLS certificates, and a process supervisor.
- **Windows** - the bridge ships as a single-file Windows build. There is
  currently no Linux support implemented or tested.

If you don't have a 24/7 server or aren't comfortable with this kind of setup,
this tool probably isn't the right fit - and that's okay. It was built for
people who already self-host things.

## What you need to set it up

Get these ready before you start:

| What | Where from |
|---|---|
| **Discord webhook URL** (donor channel) | Discord: Channel settings -> Integrations -> Webhooks -> New Webhook -> Copy URL |
| **Discord webhook URL** (admin channel, optional) | Same procedure, but a separate channel for crash/security alerts |
| **Ko-fi Verification Token** | Ko-fi: Settings -> API tab |
| **An HTTPS endpoint** in front of the bridge | Your own reverse proxy / tunnel - see [SETUP.md](SETUP.md) |

All of these go into a local `appsettings.local.json` next to the EXE (never
committed). Full configuration reference is in [SETUP.md](SETUP.md).

## Features

- Receives Ko-fi webhook POSTs and forwards an anonymous notification to a
  Discord channel.
- **Supporter names are never forwarded.** The `from_name` field from Ko-fi
  is dropped.
- Respects Ko-fi's `is_public=false` flag - private donations are not forwarded.
- Optional verification token check, so only Ko-fi can trigger your bridge.
- Optional toggles for amount and supporter message in the Discord post.
- Configurable message template.
- Rate limiting + a security log in IPBan-compatible format.
- Optional admin alerts (separate Discord channel) for crashes and security
  events.
- Single-file Windows EXE, self-contained .NET runtime.

## Privacy

- The `from_name` field from Ko-fi is **never** included in the Discord message.
- Donations marked private by the supporter (`is_public=false`) are not forwarded.
- Supporter messages are truncated to 500 characters.
- No data is persisted beyond the local log files.

## Quickstart

1. Download the latest `KofiDiscordBridge.exe` from the
   [Releases page](https://github.com/DeandlDernai/Kofi-Discord-Bridge/releases).
2. Optional but recommended: verify the download. Run
   `Get-FileHash KofiDiscordBridge.exe -Algorithm SHA256` and compare the
   result to the **contents** of the `KofiDiscordBridge.exe.sha256` file
   published alongside it (open that file - it's plain text containing the
   expected hash). Don't confuse this with the hash GitHub shows next to
   the `.sha256` file itself in the release list - that's the checksum of
   the text file, not its contents. The comparison is case-insensitive.
3. Create an `appsettings.local.json` next to the EXE with your Discord
   webhook URL, Ko-fi verification token and a secret listen path.
4. Put an HTTPS reverse-proxy in front of it (Ko-fi requires HTTPS).
5. Run the EXE and set the webhook URL in Ko-fi -> Settings -> API.

The full walkthrough - configuration reference, HTTPS options, process
supervision and IP-banning integration - is in **[SETUP.md](SETUP.md)**.

## Security

The bridge has a verification-token check, per-IP rate limiting, and writes a
separate `security.log` in the IPBanCustom format that
[DigitalRuby's IPBan](https://github.com/DigitalRuby/IPBan) understands out of
the box. Optional admin alerts can notify a separate Discord channel about
crashes and security events. Details and configuration: see [SETUP.md](SETUP.md).

## About this project

This bridge was built in collaboration with Claude (Anthropic's AI coding
assistant). The architecture, security model, and most of the code were
developed iteratively in pair-programming sessions. I think it's worth
mentioning - both because AI-assisted development is becoming common, and
because anyone who finds bugs should know that I learned a lot during this
build and might not catch everything by myself.

## Maintenance

I run this on my own server and use it for my own Ko-fi setup, so I have a
personal interest in keeping it working. That said: I cannot promise fast
turnaround on issues or pull requests. If something breaks, I'll do my best
to fix it when I find the time. If you want to fork and adapt the code for
your own needs, please do - it's MIT-licensed for exactly that reason.

## License

MIT - see [LICENSE](LICENSE).

## Acknowledgements

Originally built for my own server's tooling, but works for any Ko-fi creator
who wants anonymous Discord notifications.

---

<div align="center">

If this tool is useful to you, I'd be happy about a coffee. ☕

**[☕ ko-fi.com/deandlresthirn](https://ko-fi.com/deandlresthirn)**

<sub>voluntary, no strings attached</sub>

</div>
