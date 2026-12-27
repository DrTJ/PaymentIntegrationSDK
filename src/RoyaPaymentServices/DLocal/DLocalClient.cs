using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace RoyaPaymentServices.DLocal;

/// <summary>
/// Client for dLocal Payins: payments on dLocal's hosted page, lookups and refunds. Amounts are in the currency's own
/// units, such as pesos. Written from dLocal's documentation; try it in the sandbox first.
/// </summary>
public sealed class DLocalClient
{
    private readonly HttpClient _http;
    private readonly DLocalOptions _options;
    private readonly Func<DateTimeOffset> _now;

    public DLocalClient(HttpClient httpClient, DLocalOptions options, Func<DateTimeOffset>? now = null)
    {
        _http = httpClient;
        _options = options;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Creates a payment and gives the address of dLocal's page in <c>Payment.RedirectUrl</c>. Does not throw for a refusal.</summary>
    public async Task<DLocalPaymentResult> CreatePaymentAsync(DLocalPaymentRequest request, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OrderId);
        if (request.Amount <= 0) throw new ArgumentException("The amount must be more than zero.", nameof(request));
        var payer = new Dictionary<string, object?> { ["name"] = request.PayerName, ["email"] = request.PayerEmail };
        if (!string.IsNullOrWhiteSpace(request.PayerDocument)) payer["document"] = request.PayerDocument;
        var body = new Dictionary<string, object?>
        {
            ["amount"] = request.Amount,
            ["currency"] = request.Currency,
            ["country"] = request.Country,
            ["payment_method_flow"] = "REDIRECT",
            ["payer"] = payer,
            ["order_id"] = request.OrderId
        };
        if (!string.IsNullOrWhiteSpace(request.PaymentMethodId)) body["payment_method_id"] = request.PaymentMethodId;
        if (!string.IsNullOrWhiteSpace(request.NotificationUrl)) body["notification_url"] = request.NotificationUrl;
        if (!string.IsNullOrWhiteSpace(request.CallbackUrl)) body["callback_url"] = request.CallbackUrl;
        if (!string.IsNullOrWhiteSpace(request.Description)) body["description"] = request.Description;
        try
        {
            using var message = Signed(HttpMethod.Post, "/payments", JsonSerializer.Serialize(body));
            if (!string.IsNullOrWhiteSpace(request.IdempotencyKey)) message.Headers.Add("X-Idempotency-Key", request.IdempotencyKey);
            using var response = await _http.SendAsync(message, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) return new DLocalPaymentResult(false, null, response.StatusCode, text);
            using var doc = JsonDocument.Parse(text);
            var payment = Read(doc.RootElement, request.OrderId);
            return new DLocalPaymentResult(!string.Equals(payment.Status, "REJECTED", StringComparison.OrdinalIgnoreCase), payment, response.StatusCode, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new DLocalPaymentResult(false, null, null, ex.Message);
        }
    }

    /// <summary>
    /// Fetches a payment. <c>Payment</c> is null when dLocal answers with an error, and <c>StatusCode</c> says which.
    /// Connection errors are thrown.
    /// </summary>
    public async Task<(DLocalPayment? Payment, HttpStatusCode? StatusCode)> GetPaymentAsync(string paymentId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(paymentId)) return (null, null);
        using var message = Signed(HttpMethod.Get, "/payments/" + Uri.EscapeDataString(paymentId), "");
        using var response = await _http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode) return (null, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return (Read(doc.RootElement, null), response.StatusCode);
    }

    /// <summary>
    /// Gives money back, all or a part. <paramref name="idempotencyKey"/> makes it safe to send again. Does not throw:
    /// without <c>Success</c> or <c>Refused</c>, send it again with the same key.
    /// </summary>
    public async Task<DLocalRefundResult> RefundAsync(string paymentId, decimal amount, string currency, string idempotencyKey, string? notificationUrl = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(paymentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        var body = new Dictionary<string, object?> { ["payment_id"] = paymentId, ["amount"] = amount, ["currency"] = currency };
        if (!string.IsNullOrWhiteSpace(notificationUrl)) body["notification_url"] = notificationUrl;
        try
        {
            using var message = Signed(HttpMethod.Post, "/refunds", JsonSerializer.Serialize(body));
            message.Headers.Add("X-Idempotency-Key", idempotencyKey);
            using var response = await _http.SendAsync(message, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) return new DLocalRefundResult(null, null, response.StatusCode, text);
            using var doc = JsonDocument.Parse(text);
            return new DLocalRefundResult(Text(doc.RootElement, "id"), Text(doc.RootElement, "status"), response.StatusCode, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new DLocalRefundResult(null, null, null, ex.Message);
        }
    }

    /// <summary>Checks a notification with this merchant's keys. See <see cref="DLocalSignature.IsValid"/>.</summary>
    public bool IsValidNotification(string? authorization, string? xDate, string? body) =>
        DLocalSignature.IsValid(authorization, _options.Login, xDate, body, _options.SecretKey);

    private HttpRequestMessage Signed(HttpMethod method, string path, string body)
    {
        var date = _now().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var message = new HttpRequestMessage(method, _options.BaseUrl + path);
        message.Headers.Add("X-Date", date);
        message.Headers.Add("X-Login", _options.Login);
        message.Headers.Add("X-Trans-Key", _options.TransKey);
        message.Headers.Add("X-Version", "2.1");
        message.Headers.Add("User-Agent", "RoyaPaymentServices");
        message.Headers.TryAddWithoutValidation("Authorization", DLocalSignature.Header(_options.Login, date, body, _options.SecretKey));
        if (method != HttpMethod.Get) message.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return message;
    }

    private static DLocalPayment Read(JsonElement root, string? orderId) =>
        new(Text(root, "id") ?? "", Text(root, "status"), Number(root, "amount"), Text(root, "currency"), Text(root, "order_id") ?? orderId)
        {
            StatusDetail = Text(root, "status_detail"),
            RedirectUrl = Text(root, "redirect_url")
        };

    private static string? Text(JsonElement root, string name) =>
        !root.TryGetProperty(name, out var value) ? null
        : value.ValueKind == JsonValueKind.String ? value.GetString()
        : value.ValueKind == JsonValueKind.Number ? value.GetRawText()
        : null;

    private static decimal Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var parsed) ? parsed : 0m;
}
