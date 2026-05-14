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

        Assert.True(rl.Allow(ip).Allowed);
        Assert.True(rl.Allow(ip).Allowed);
        Assert.True(rl.Allow(ip).Allowed);
        Assert.False(rl.Allow(ip).Allowed);   // 4. -> Block
        Assert.False(rl.Allow(ip).Allowed);   // 5. -> Block
    }

    [Fact]
    public void Different_ips_are_counted_separately()
    {
        var rl = new RateLimiter(maxRequests: 2, window: TimeSpan.FromSeconds(10));
        var ipA = IPAddress.Parse("1.2.3.4");
        var ipB = IPAddress.Parse("5.6.7.8");

        Assert.True(rl.Allow(ipA).Allowed);
        Assert.True(rl.Allow(ipA).Allowed);
        Assert.False(rl.Allow(ipA).Allowed);  // ipA voll

        Assert.True(rl.Allow(ipB).Allowed);   // ipB hat eigenes Budget
        Assert.True(rl.Allow(ipB).Allowed);
        Assert.False(rl.Allow(ipB).Allowed);
    }

    [Fact]
    public void Null_ip_falls_back_to_unknown_bucket()
    {
        var rl = new RateLimiter(maxRequests: 2, window: TimeSpan.FromSeconds(10));

        Assert.True(rl.Allow(null).Allowed);
        Assert.True(rl.Allow(null).Allowed);
        Assert.False(rl.Allow(null).Allowed);
    }

    [Fact]
    public void First_block_logs_then_further_blocks_are_silent()
    {
        var rl = new RateLimiter(maxRequests: 1, window: TimeSpan.FromSeconds(30));
        var ip = IPAddress.Parse("9.9.9.9");

        Assert.True(rl.Allow(ip).Allowed);            // 1. erlaubt

        var firstBlock = rl.Allow(ip);                // 2. -> erster Block
        Assert.False(firstBlock.Allowed);
        Assert.True(firstBlock.ShouldLog);            // wird geloggt

        for (int i = 0; i < 50; i++)
        {
            var b = rl.Allow(ip);
            Assert.False(b.Allowed);
            Assert.False(b.ShouldLog);                // keine weiteren Logs im Fenster
        }
    }

    [Fact]
    public void Blocked_count_reflects_requests_since_last_log()
    {
        var rl = new RateLimiter(maxRequests: 1, window: TimeSpan.FromSeconds(30));
        var ip = IPAddress.Parse("8.8.8.8");

        Assert.True(rl.Allow(ip).Allowed);            // 1. erlaubt

        var firstBlock = rl.Allow(ip);                // 1. Block
        Assert.True(firstBlock.ShouldLog);
        Assert.Equal(1, firstBlock.BlockedCount);     // erster Block zaehlt sich selbst
    }
}
