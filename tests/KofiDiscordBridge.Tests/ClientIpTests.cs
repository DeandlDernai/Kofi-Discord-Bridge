using System.Net;
using KofiDiscordBridge;

namespace KofiDiscordBridge.Tests;

public class ClientIpTests
{
    [Fact]
    public void Direct_non_loopback_request_keeps_remote_ip()
    {
        // Wichtig: X-Forwarded-For darf bei direkten Internet-Requests NICHT vertraut werden,
        // sonst kann jeder Angreifer seine IP fälschen.
        var remote = IPAddress.Parse("203.0.113.5");
        var result = ClientIp.Resolve(remote, "1.2.3.4");

        Assert.Equal(remote, result);
    }

    [Fact]
    public void Loopback_request_with_xff_returns_xff_ip()
    {
        var remote = IPAddress.Loopback;
        var result = ClientIp.Resolve(remote, "1.2.3.4");

        Assert.Equal(IPAddress.Parse("1.2.3.4"), result);
    }

    [Fact]
    public void Loopback_request_without_xff_returns_remote()
    {
        var remote = IPAddress.Loopback;
        var result = ClientIp.Resolve(remote, null);

        Assert.Equal(remote, result);
    }

    [Fact]
    public void Loopback_request_with_xff_chain_uses_first()
    {
        var remote = IPAddress.Loopback;
        var result = ClientIp.Resolve(remote, "1.2.3.4, 10.0.0.5, 10.0.0.6");

        Assert.Equal(IPAddress.Parse("1.2.3.4"), result);
    }

    [Fact]
    public void Loopback_request_with_invalid_xff_falls_back_to_remote()
    {
        var remote = IPAddress.Loopback;
        var result = ClientIp.Resolve(remote, "not-an-ip");

        Assert.Equal(remote, result);
    }

    [Fact]
    public void Null_remote_returns_null()
    {
        var result = ClientIp.Resolve(null, "1.2.3.4");
        Assert.Null(result);
    }

    [Fact]
    public void Ipv6_loopback_also_trusts_xff()
    {
        var remote = IPAddress.IPv6Loopback;
        var result = ClientIp.Resolve(remote, "1.2.3.4");

        Assert.Equal(IPAddress.Parse("1.2.3.4"), result);
    }
}
