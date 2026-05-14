using System.Net;
using KofiDiscordBridge;

namespace KofiDiscordBridge.Tests;

public class RateLimiterTests
{
    [Fact]
    public void Allows_up_to_max_then_blocks()
    {
        var rl = new RateLimiter(maxRequests: 3, window: TimeSpan.FromSeconds(10));
        var ip = IPAddress.Parse("1.2.3.4");

        Assert.True(rl.Allow(ip));
        Assert.True(rl.Allow(ip));
        Assert.True(rl.Allow(ip));
        Assert.False(rl.Allow(ip));   // 4. -> Block
        Assert.False(rl.Allow(ip));   // 5. -> Block
    }

    [Fact]
    public void Different_ips_are_counted_separately()
    {
        var rl = new RateLimiter(maxRequests: 2, window: TimeSpan.FromSeconds(10));
        var ipA = IPAddress.Parse("1.2.3.4");
        var ipB = IPAddress.Parse("5.6.7.8");

        Assert.True(rl.Allow(ipA));
        Assert.True(rl.Allow(ipA));
        Assert.False(rl.Allow(ipA));  // ipA voll

        Assert.True(rl.Allow(ipB));   // ipB hat eigenes Budget
        Assert.True(rl.Allow(ipB));
        Assert.False(rl.Allow(ipB));
    }

    [Fact]
    public void Null_ip_falls_back_to_unknown_bucket()
    {
        var rl = new RateLimiter(maxRequests: 2, window: TimeSpan.FromSeconds(10));

        Assert.True(rl.Allow(null));
        Assert.True(rl.Allow(null));
        Assert.False(rl.Allow(null));
    }
}
