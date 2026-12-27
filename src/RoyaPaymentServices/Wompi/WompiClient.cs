using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RoyaPaymentServices.Wompi;

/// <summary>
/// Client for Wompi Colombia: its payment page (Web Checkout), transaction lookups and voids. Amounts are in pesos; Wompi's
/// cents stay inside.
/// </summary>
public sealed class WompiClient
{
    private readonly HttpClient _http;
    private readonly WompiOptions _options;

    public WompiClient(HttpClient httpClient, WompiOptions options)
    {
        _http = httpClient;
        _options = options;
    }

    /// <summary>
    /// The address of the payment page. Nothing is sent to Wompi yet. The signature keeps the customer from changing the
    /// amount, and only the public key can be read in it.
    /// </summary>
    public string BuildCheckoutUrl(WompiCheckoutRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(_options.PublicKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(_options.IntegritySecret);
        var cents = request.Amount * 100;
        if (cents <= 0 || cents != decimal.Truncate(cents)) throw new ArgumentException("The amount must be more than zero, with two decimals at most.", nameof(request));
        var amount = cents.ToString("0", CultureInfo.InvariantCulture);
        var until = request.ExpiresAt?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        // The order is fixed by Wompi: reference, amount, currency, expiry when there is one, and the secret last
        var signature = Hex.Lower(SHA256.HashData(Encoding.UTF8.GetBytes(request.Reference + amount + _options.Currency + until + _options.IntegritySecret)));
        var values = new List<(string Name, string Value)>
        {
            ("public-key", _options.PublicKey),
            ("currency", _options.Currency),
            ("amount-in-cents", amount),
            ("reference", request.Reference),
            ("signature:integrity", signature)
        };
        if (until is not null) values.Add(("expiration-time", until));
        if (!string.IsNullOrWhiteSpace(request.RedirectUrl)) values.Add(("redirect-url", request.RedirectUrl));
        return "https://checkout.wompi.co/p/?" + string.Join("&", values.Select(v => Uri.EscapeDataString(v.Name) + "=" + Uri.EscapeDataString(v.Value)));
    }

    /// <summary>
    /// Fetches a transaction. <c>Transaction</c> is null when Wompi answers with an error, and <c>StatusCode</c> says which.
    /// Connection errors are thrown.
    /// </summary>
    public async Task<(WompiTransaction? Transaction, HttpStatusCode? StatusCode)> GetTransactionAsync(string transactionId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(transactionId)) return (null, null);
        using var request = Request(HttpMethod.Get, "/transactions/" + Uri.EscapeDataString(transactionId));
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return (null, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return (null, response.StatusCode);
        var cents = decimal.TryParse(WompiEvent.Text(data, "amount_in_cents"), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0m;
        return (new WompiTransaction(WompiEvent.Text(data, "id") ?? transactionId, WompiEvent.Text(data, "status"), cents / 100, WompiEvent.Text(data, "currency"),
            WompiEvent.Text(data, "reference"), WompiEvent.Text(data, "payment_method_type")), response.StatusCode);
    }

    /// <summary>
    /// Gives back a whole card payment. Wompi has no void for other methods or for a part: do those in its panel. Sending
    /// it again does not give the money back twice, but Wompi may refuse it: read the transaction to know.
    /// </summary>
    public async Task<WompiVoidResult> VoidAsync(string transactionId, CancellationToken ct = default)
    {
        try
        {
            using var request = Request(HttpMethod.Post, "/transactions/" + Uri.EscapeDataString(transactionId) + "/void");
            using var response = await _http.SendAsync(request, ct);
            return response.IsSuccessStatusCode
                ? new WompiVoidResult(true, response.StatusCode, null)
                : new WompiVoidResult(false, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new WompiVoidResult(false, null, ex.Message);
        }
    }

    /// <summary>Checks the public key without a payment. Wompi has no such check for the other three.</summary>
    public async Task<WompiConnectionTest> TestConnectionAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.PublicKey)) return new WompiConnectionTest(WompiCheck.NotSet, null);
        try
        {
            using var response = await _http.GetAsync(_options.BaseUrl + "/merchants/" + Uri.EscapeDataString(_options.PublicKey), ct);
            if (!response.IsSuccessStatusCode) return new WompiConnectionTest((int)response.StatusCode >= 500 ? WompiCheck.Unreachable : WompiCheck.Refused, null);
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return new WompiConnectionTest(WompiCheck.Works, doc.RootElement.TryGetProperty("data", out var data) ? WompiEvent.Text(data, "name") : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new WompiConnectionTest(WompiCheck.Unreachable, null);
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, _options.BaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.PrivateKey);
        return request;
    }
}
