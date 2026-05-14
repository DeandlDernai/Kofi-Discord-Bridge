using System.Text.Json;
using KofiDiscordBridge;

namespace KofiDiscordBridge.Tests;

// Ko-fi sendet is_public mal als JSON-Bool, mal als String. Datenschutz-Default:
// nur weiterleiten wenn EXPLIZIT true.
public class KofiPayloadTests
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private static KofiPayload Parse(string json) =>
        JsonSerializer.Deserialize<KofiPayload>(json, Opts)!;

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("\"true\"", true)]
    [InlineData("\"True\"", true)]
    [InlineData("\"false\"", false)]
    [InlineData("\"yes\"", false)]
    [InlineData("0", false)]
    [InlineData("1", false)]
    [InlineData("null", false)]
    public void IsPublic_only_true_when_explicitly_true(string isPublicJson, bool expected)
    {
        var p = Parse($"{{\"is_public\": {isPublicJson}}}");
        Assert.Equal(expected, p.IsPublic);
    }

    [Fact]
    public void IsPublic_false_when_field_missing()
    {
        var p = Parse("{\"message_id\": \"abc\"}");
        Assert.False(p.IsPublic);
    }
}
