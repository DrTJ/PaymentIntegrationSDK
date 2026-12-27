using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RoyaPaymentServices.Wompi;

/// <summary>
/// A webhook of Wompi whose signature is right. Fetch the transaction with <see cref="WompiClient.GetTransactionAsync"/>
/// before marking anything paid: a real event can be old, or sent again.
/// </summary>
/// <param name="Name">For example <c>transaction.updated</c>.</param>
/// <param name="TransactionId">Null when the event is not about a transaction.</param>
public sealed record WompiEvent(string? Name, string? TransactionId)
{
    /// <summary>Null when the body is broken, or was not signed with this secret.</summary>
    public static WompiEvent? Read(string? body, string? eventsSecret)
    {
        if (string.IsNullOrWhiteSpace(body) || string.IsNullOrWhiteSpace(eventsSecret)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data", out var data) || !root.TryGetProperty("signature", out var signature)
                || signature.ValueKind != JsonValueKind.Object || !signature.TryGetProperty("properties", out var names) || names.ValueKind != JsonValueKind.Array) return null;
            // The event says itself which of its values are signed, and in which order
            var signed = new StringBuilder();
            foreach (var name in names.EnumerateArray())
                if (name.ValueKind == JsonValueKind.String) signed.Append(Text(data, name.GetString()!.Split('.')));
            signed.Append(Text(root, "timestamp")).Append(eventsSecret);
            return Hex.Same(SHA256.HashData(Encoding.UTF8.GetBytes(signed.ToString())), Text(signature, "checksum"))
                ? new WompiEvent(Text(root, "event"), Text(data, "transaction", "id"))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string? Text(JsonElement json, params string[] path)
    {
        foreach (var name in path)
            if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty(name, out json)) return null;
        return json.ValueKind switch
        {
            JsonValueKind.String => json.GetString(),
            JsonValueKind.Number => json.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }
}
