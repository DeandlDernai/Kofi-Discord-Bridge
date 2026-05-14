using System.Net;

namespace KofiDiscordBridge;

// X-Forwarded-For wird NUR akzeptiert wenn die Direktverbindung loopback ist -
// sonst könnte sich jeder Angreifer per gefaktem Header beliebig identifizieren.
internal static class ClientIp
{
    public static IPAddress? Resolve(IPAddress? remoteIp, string? forwardedForHeader)
    {
        if (remoteIp == null) return null;
        if (!IPAddress.IsLoopback(remoteIp)) return remoteIp;
        if (string.IsNullOrWhiteSpace(forwardedForHeader)) return remoteIp;

        // Bei Proxy-Kette "client, proxy1, proxy2" ist der erste Wert der echte Client.
        var first = forwardedForHeader.Split(',')[0].Trim();
        if (IPAddress.TryParse(first, out var parsed)) return parsed;

        return remoteIp;
    }
}
