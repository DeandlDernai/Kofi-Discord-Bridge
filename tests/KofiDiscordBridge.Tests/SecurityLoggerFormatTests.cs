using System.Text.RegularExpressions;
using KofiDiscordBridge;

namespace KofiDiscordBridge.Tests;

// Smoke-Test des security.log-Formats gegen den IPBanCustom-Default-Regex.
// Wenn dieser Test bricht, parst IPBan unsere Eintraege nicht mehr.
public class SecurityLoggerFormatTests
{
    // Default-Regex aus ipban.config IPBanCustom-Eintrag
    private static readonly Regex IpBanCustomRegex = new(
        @"(?<timestamp>\d\d\d\d-\d\d-\d\d[ T]\d\d:\d\d:\d\d(?:\.\d+)?Z?)?(?:,\s)?(?<log>ipban\sfailed\slogin),\sip\saddress:\s(?<ipaddress>[^,\n]+),\ssource:\s(?<source>[^,\n]+)?,\suser:\s(?<username>[^\s,]+)?",
        RegexOptions.Compiled);

    [Fact]
    public void Log_format_matches_ipban_custom_regex()
    {
        using var tmp = new TempFile();
        SecurityLogger.Init(tmp.Path);

        SecurityLogger.Log(SecurityEvent.FAILED_TOKEN, "1.2.3.4", "id=abc-123");

        string line = File.ReadAllText(tmp.Path).TrimEnd();
        var match = IpBanCustomRegex.Match(line);

        Assert.True(match.Success, $"Zeile matchte IPBan-Regex nicht: {line}");
        Assert.Equal("1.2.3.4", match.Groups["ipaddress"].Value);
        Assert.Equal("KofiBridge_FAILED_TOKEN", match.Groups["source"].Value);
        Assert.Equal("id=abc-123", match.Groups["username"].Value);
    }

    [Fact]
    public void Log_works_without_context()
    {
        using var tmp = new TempFile();
        SecurityLogger.Init(tmp.Path);

        SecurityLogger.Log(SecurityEvent.RATE_LIMIT, "5.6.7.8");

        string line = File.ReadAllText(tmp.Path).TrimEnd();
        var match = IpBanCustomRegex.Match(line);

        Assert.True(match.Success, $"Zeile matchte IPBan-Regex nicht: {line}");
        Assert.Equal("5.6.7.8", match.Groups["ipaddress"].Value);
        Assert.Equal("KofiBridge_RATE_LIMIT", match.Groups["source"].Value);
    }

    [Fact]
    public void Log_sanitizes_comma_in_context()
    {
        using var tmp = new TempFile();
        SecurityLogger.Init(tmp.Path);

        // Komma im Kontext würde sonst das ipban-Format kaputt machen.
        SecurityLogger.Log(SecurityEvent.BAD_BODY, "10.0.0.1", "bad json, with comma");

        string line = File.ReadAllText(tmp.Path).TrimEnd();
        var match = IpBanCustomRegex.Match(line);

        Assert.True(match.Success, $"Zeile matchte IPBan-Regex nicht: {line}");
        Assert.Equal("10.0.0.1", match.Groups["ipaddress"].Value);
    }

    private sealed class TempFile : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"kofibridge-sectest-{Guid.NewGuid():N}.log");
        public void Dispose()
        {
            try { if (File.Exists(Path)) File.Delete(Path); } catch { }
        }
    }
}
