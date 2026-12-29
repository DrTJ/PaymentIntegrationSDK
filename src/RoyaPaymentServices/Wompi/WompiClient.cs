using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RoyaPaymentServices.Wompi;

/// <summary>
/// Client for Wompi Colombia: its payment page (Web Checkout), saved cards, transaction lookups and voids. Amounts are in pesos; Wompi's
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
        var amount = Cents(request.Amount).ToString(CultureInfo.InvariantCulture);
        var until = request.ExpiresAt?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var signature = Signature(request.Reference, amount, until);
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
        return (Data(doc) is { } data ? Transaction(data, transactionId) : null, response.StatusCode);
    }

    /// <summary>The documents of Wompi that a customer accepts before a card is saved. Null when Wompi refuses the public key; throws without a connection.</summary>
    public async Task<WompiAgreements?> GetAgreementsAsync(CancellationToken ct = default)
    {
        using var request = Merchant();
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return (int)response.StatusCode >= 500 ? throw new HttpRequestException("Wompi did not answer.", null, response.StatusCode) : null;
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        if (Data(doc) is not { } data || Part(data, "presigned_acceptance") is not { } policy || Part(data, "presigned_personal_data_auth") is not { } personal) return null;
        return WompiEvent.Text(policy, "acceptance_token") is { } policyToken && WompiEvent.Text(policy, "permalink") is { } policyUrl
            && WompiEvent.Text(personal, "acceptance_token") is { } personalToken && WompiEvent.Text(personal, "permalink") is { } personalUrl
            ? new WompiAgreements(policyToken, policyUrl, personalToken, personalUrl) : null;
    }

    /// <summary>Has Wompi keep a card for later. The card number is typed in Wompi's form and never reaches the app. Does not throw for a lost connection.</summary>
    public async Task<WompiSaveCardResult> SaveCardAsync(WompiSaveCardRequest card, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(card.CardToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(card.CustomerEmail);
        ArgumentException.ThrowIfNullOrWhiteSpace(card.PolicyToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(card.PersonalDataToken);
        var body = new Dictionary<string, object>
        {
            ["type"] = "CARD", ["token"] = card.CardToken, ["customer_email"] = card.CustomerEmail, ["acceptance_token"] = card.PolicyToken, ["accept_personal_auth"] = card.PersonalDataToken
        };
        var (data, status, error) = await Post("/payment_sources", body, ct);
        if (data is not { } x || WompiEvent.Text(x, "id") is not { } id) return new WompiSaveCardResult(null, status, error);
        var known = Part(x, "public_data");
        string? Public(string name) => known is { } k ? WompiEvent.Text(k, name) : null;
        return new WompiSaveCardResult(new WompiSavedCard(id, WompiEvent.Text(x, "status"), Public("brand"), Public("last_four"), Public("exp_month"), Public("exp_year")), status, null);
    }

    /// <summary>Charges a saved card. Does not throw for a lost connection: see <see cref="WompiChargeResult"/> before trying again.</summary>
    public async Task<WompiChargeResult> ChargeSavedCardAsync(WompiCardCharge charge, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(charge.Reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(charge.CustomerEmail);
        ArgumentException.ThrowIfNullOrWhiteSpace(_options.IntegritySecret);
        ArgumentOutOfRangeException.ThrowIfLessThan(charge.Installments, 1);
        if (!long.TryParse(charge.SavedCardId, NumberStyles.None, CultureInfo.InvariantCulture, out var source)) throw new ArgumentException("The saved card has a number.", nameof(charge));
        var cents = Cents(charge.Amount);
        var body = new Dictionary<string, object>
        {
            ["amount_in_cents"] = cents, ["currency"] = _options.Currency, ["signature"] = Signature(charge.Reference, cents.ToString(CultureInfo.InvariantCulture), null),
            ["customer_email"] = charge.CustomerEmail, ["reference"] = charge.Reference, ["payment_source_id"] = source, ["recurrent"] = charge.Recurring,
            ["payment_method"] = new Dictionary<string, object> { ["installments"] = charge.Installments }
        };
        var (data, status, error) = await Post("/transactions", body, ct);
        return new WompiChargeResult(data is { } x && WompiEvent.Text(x, "id") is { } id ? Transaction(x, id) : null, status, error);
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
            using var request = Merchant();
            using var response = await _http.SendAsync(request, ct);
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

    /// <summary>Wompi closed the older /merchants/{public key} on 31 October 2026.</summary>
    private HttpRequestMessage Merchant()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, _options.BaseUrl + "/merchants/info");
        request.Headers.TryAddWithoutValidation("x-merchant-public-key", _options.PublicKey);
        return request;
    }

    /// <summary>The <c>data</c> of the answer. Null with an error, or without a clear answer.</summary>
    private async Task<(JsonElement? Data, HttpStatusCode? StatusCode, string? Error)> Post(string path, Dictionary<string, object> body, CancellationToken ct)
    {
        try
        {
            using var request = Request(HttpMethod.Post, path);
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await _http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) return (null, response.StatusCode, text);
            using var doc = JsonDocument.Parse(text);
            return (Data(doc)?.Clone(), response.StatusCode, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return (null, null, ex.Message);
        }
    }

    private static JsonElement? Data(JsonDocument doc) => Part(doc.RootElement, "data");
    private static JsonElement? Part(JsonElement x, string name) => x.ValueKind == JsonValueKind.Object && x.TryGetProperty(name, out var part) && part.ValueKind == JsonValueKind.Object ? part : null;

    private static WompiTransaction Transaction(JsonElement data, string id)
    {
        var cents = decimal.TryParse(WompiEvent.Text(data, "amount_in_cents"), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0m;
        return new WompiTransaction(WompiEvent.Text(data, "id") ?? id, WompiEvent.Text(data, "status"), cents / 100, WompiEvent.Text(data, "currency"),
            WompiEvent.Text(data, "reference"), WompiEvent.Text(data, "payment_method_type"));
    }

    private static long Cents(decimal amount)
    {
        var cents = amount * 100;
        return cents > 0 && cents == decimal.Truncate(cents) ? (long)cents : throw new ArgumentException("The amount must be more than zero, with two decimals at most.", nameof(amount));
    }

    /// <summary>The order is fixed by Wompi: reference, amount, currency, expiry when there is one, and the secret last.</summary>
    private string Signature(string reference, string cents, string? until) =>
        Hex.Lower(SHA256.HashData(Encoding.UTF8.GetBytes(reference + cents + _options.Currency + until + _options.IntegritySecret)));

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, _options.BaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.PrivateKey);
        return request;
    }
}
