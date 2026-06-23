# Planned Features

> Here's what we're considering for future versions. **No need to file a feature request** if something here matches what you need — just check back later. Thanks for your patience!

## Under Consideration

_Nothing actively planned right now. Feature requests welcome via [GitHub Issues](https://github.com/DeandlDernai/Kofi-Discord-Bridge/issues)._

## Completed

- **v1.0.6**: Granular Alert Configuration — per-event toggles in `appsettings.json` decide which security events trigger a Discord alert. Defaults: `FailedToken` + `BadBody` on (real attacks), `RateLimit` + `UnknownPath` off (Internet scanner noise). `security.log` keeps all events for IPBan.
- v1.0.x: Core bridge (Ko-fi → Discord forwarding, anonymized messages, rate limiting, security logging)
