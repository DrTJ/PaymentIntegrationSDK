using System.Text.Json;

namespace RoyaPaymentServices.MercadoPago;

/// <summary>
/// The payment and seller a Mercado Pago webhook points at. A notification proves nothing by itself: anyone can call a
/// webhook URL. Fetch the payment with <see cref="MercadoPagoClient.GetPaymentAsync"/> before marking anything paid.
/// </summary>
public readonly record struct MpNotification(string? PaymentId, string? UserId)
{
    /// <summary>Reads a webhook body or query. Topics that are not about payments give an empty notification.</summary>
    public static MpNotification Read(string? queryId, string? queryTopic, string? body)
    {
        if (!string.IsNullOrEmpty(queryTopic) && !IsPayment(queryTopic)) return default;

        var paymentId = queryId;
        string? userId = null;
        if (!string.IsNullOrWhiteSpace(body) && body.TrimStart().StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (Id(root, "type") is { } kind && !IsPayment(kind)) return default;
                if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object && data.TryGetProperty("id", out _))
                    paymentId = Id(data, "id") ?? paymentId;
                else if (string.IsNullOrEmpty(paymentId))
                    paymentId = Id(root, "id");
                userId = Id(root, "user_id");
            }
            catch (JsonException)
            {
                // A malformed body is ignored; the query id can still be used.
            }
        }

        return new MpNotification(paymentId, userId);
    }

    private static bool IsPayment(string topic) =>
        topic.Equals("payment", StringComparison.OrdinalIgnoreCase) || topic.Equals("merchant_order", StringComparison.OrdinalIgnoreCase);

    private static string? Id(JsonElement root, string name) =>
        !root.TryGetProperty(name, out var value) ? null
        : value.ValueKind == JsonValueKind.String ? value.GetString()
        : value.ValueKind == JsonValueKind.Number ? value.GetRawText()
        : null;
}
