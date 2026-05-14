using System.Text.Json.Serialization;

namespace KofiDiscordBridge;

// Subset der Ko-fi-Webhook-Payload - Ko-fi schickt mehr (shop_items etc.), wir nehmen
// nur was wir brauchen.
//
// Snake-Case-Mapping via JsonPropertyName, weil SnakeCase-Policy nicht alle Felder
// gleich behandelt (insbesondere ID-Suffix).
public sealed class KofiPayload
{
    [JsonPropertyName("verification_token")]
    public string? VerificationToken { get; set; }

    [JsonPropertyName("message_id")]
    public string? MessageId { get; set; }

    [JsonPropertyName("timestamp")]
    public string? Timestamp { get; set; }

    // "Tip", "Subscription", "Commission", "Shop Order"
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("is_public")]
    public bool IsPublic { get; set; }

    // Anzeigename - beim Bauen der Discord-Nachricht absichtlich ignoriert (Datenschutz-First).
    [JsonPropertyName("from_name")]
    public string? FromName { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    // Betrag als String mit Dezimalpunkt, z.B. "3.00"
    [JsonPropertyName("amount")]
    public string? Amount { get; set; }

    [JsonPropertyName("currency")]
    public string? Currency { get; set; }
}
