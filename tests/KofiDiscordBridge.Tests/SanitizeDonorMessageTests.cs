using KofiDiscordBridge;

namespace KofiDiscordBridge.Tests;

// Spender-Nachricht ist Fremd-Input fuer einen Discord-Webhook.
public class SanitizeDonorMessageTests
{
    [Fact]
    public void Removes_newlines()
    {
        var result = Program.SanitizeDonorMessage("line1\nline2\r\nline3");
        Assert.DoesNotContain('\n', result);
        Assert.DoesNotContain('\r', result);
    }

    [Fact]
    public void Neutralizes_everyone_and_here()
    {
        // Zwischen @ und everyone/here wird ein Zero-Width-Space eingeschoben,
        // damit Discord den Ping nicht mehr aufloest. Der literale Ping-String
        // darf danach nicht mehr vorkommen.
        var result = Program.SanitizeDonorMessage("hey @everyone and @here");
        Assert.False(result.Contains("@everyone", StringComparison.Ordinal));
        Assert.False(result.Contains("@here", StringComparison.Ordinal));
    }

    [Fact]
    public void Truncates_to_500_chars()
    {
        var result = Program.SanitizeDonorMessage(new string('x', 600));
        Assert.True(result.Length <= 503);
        Assert.EndsWith("...", result);
    }

    [Fact]
    public void Keeps_normal_message_intact()
    {
        var result = Program.SanitizeDonorMessage("Danke fuer das Tool!");
        Assert.Equal("Danke fuer das Tool!", result);
    }
}
