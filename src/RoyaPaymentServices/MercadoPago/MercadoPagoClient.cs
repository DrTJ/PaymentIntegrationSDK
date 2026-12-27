using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MercadoPago.Client;
using MercadoPago.Client.Preference;
using DefaultHttpClient = MercadoPago.Http.DefaultHttpClient;

namespace RoyaPaymentServices.MercadoPago;

/// <summary>
/// Client for Mercado Pago Checkout Pro, Connect (OAuth), refunds and payment lookups. Callers pass access tokens
/// explicitly: the client never reads them from an app's own storage. One app can charge for many sellers at once.
/// </summary>
public sealed class MercadoPagoClient
{
    private const string Api = "https://api.mercadopago.com";

    private readonly HttpClient _http;
    private readonly MercadoPagoOptions _options;

    public MercadoPagoClient(HttpClient httpClient, MercadoPagoOptions options)
    {
        _http = httpClient;
        _options = options;
    }

    public bool IsOAuthConfigured => _options.IsOAuthConfigured;

    /// <summary>Mercado Pago authorization URL a seller is sent to in order to connect their account.</summary>
    public string? BuildAuthorizeUrl(string state, string redirectUri)
    {
        if (!_options.IsOAuthConfigured) return null;
        return "https://auth.mercadopago.com/authorization?client_id=" + Uri.EscapeDataString(_options.OAuthClientId!)
            + "&response_type=code&platform_id=mp&state=" + Uri.EscapeDataString(state)
            + "&redirect_uri=" + Uri.EscapeDataString(redirectUri);
    }

    /// <summary>Exchanges an OAuth authorization code for the seller's access/refresh tokens.</summary>
    public async Task<MpOAuthResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct = default)
    {
        if (!_options.IsOAuthConfigured) return OAuthFailed("OAuth not configured");
        try
        {
            using var response = await _http.PostAsJsonAsync(Api + "/oauth/token", new
            {
                client_id = _options.OAuthClientId,
                client_secret = _options.OAuthClientSecret,
                grant_type = "authorization_code",
                code,
                redirect_uri = redirectUri
            }, ct);
            if (!response.IsSuccessStatusCode) return OAuthFailed($"HTTP {response.StatusCode}");
            var token = await response.Content.ReadFromJsonAsync<TokenResponseDto>(ct);
            if (token?.AccessToken is null) return OAuthFailed("No access token in response");
            return new MpOAuthResult(true, token.UserId?.ToString(), token.AccessToken, token.RefreshToken, null);
        }
        catch (Exception ex)
        {
            return OAuthFailed(ex.Message);
        }
    }

    /// <summary>
    /// Creates a Checkout Pro preference. Pass the platform token or a connected seller's token depending on who should
    /// receive the charge.
    /// </summary>
    public async Task<MpCheckoutResult> CreateCheckoutAsync(MpCheckoutRequest request, string accessToken, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        var preference = new PreferenceRequest
        {
            Items = new List<PreferenceItemRequest>
            {
                new() { Id = request.ExternalReference, Title = request.Title, Quantity = 1, CurrencyId = request.Currency ?? _options.Currency, UnitPrice = request.Amount }
            },
            ExternalReference = request.ExternalReference,
            Metadata = request.Metadata is { Count: > 0 } metadata ? metadata.ToDictionary(m => m.Key, m => (object)m.Value) : null,
            Payer = request.PayerEmail is null ? null : new PreferencePayerRequest { Email = request.PayerEmail },
            NotificationUrl = request.NotificationUrl
        };
        if (!string.IsNullOrWhiteSpace(request.SuccessUrl))
        {
            preference.BackUrls = new PreferenceBackUrlsRequest { Success = request.SuccessUrl, Failure = request.FailureUrl, Pending = request.PendingUrl ?? request.FailureUrl };
            preference.AutoReturn = "approved";
        }
        if (request.ExpiresAt is { } end)
        {
            preference.Expires = true;
            preference.ExpirationDateTo = end.UtcDateTime;
        }
        if (request.ExcludedPaymentTypes is { Count: > 0 } excluded)
            preference.PaymentMethods = new PreferencePaymentMethodsRequest { ExcludedPaymentTypes = excluded.Select(x => new PreferencePaymentTypeRequest { Id = x }).ToList() };
        if (request.MarketplaceFee > 0) preference.MarketplaceFee = request.MarketplaceFee;

        // The token goes with this one call. MercadoPagoConfig.AccessToken is shared by the whole process: with two
        // sellers charging at the same moment, one seller's payment could be created on the other's account.
        var options = new RequestOptions { AccessToken = accessToken };
        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey)) options.CustomHeaders.Add("X-Idempotency-Key", request.IdempotencyKey);
        var created = await Preferences().CreateAsync(preference, options, ct);
        return new MpCheckoutResult(created.InitPoint, created.Id);
    }

    /// <summary>
    /// Closes a checkout page before its time. A payment that is already on its way can still arrive, so keep reading
    /// notifications. Throws when Mercado Pago refuses or cannot be reached.
    /// </summary>
    public async Task CloseCheckoutAsync(string preferenceId, string accessToken, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        await Preferences().UpdateAsync(preferenceId, new PreferenceRequest { Expires = true, ExpirationDateTo = DateTime.UtcNow.AddMinutes(-1) }, new RequestOptions { AccessToken = accessToken }, ct);
    }

    /// <summary>
    /// Gives money back, all or a part. <paramref name="idempotencyKey"/> makes it safe to send again: the same key gives
    /// the money back once. Save the key with the refund before calling, and use a new one only for another refund.
    /// </summary>
    public async Task<MpRefundResult> RefundAsync(string paymentId, decimal amount, string accessToken, string idempotencyKey, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        try
        {
            using var request = Authorized(HttpMethod.Post, "/v1/payments/" + Uri.EscapeDataString(paymentId) + "/refunds", accessToken);
            request.Headers.Add("X-Idempotency-Key", idempotencyKey);
            request.Content = new StringContent(JsonSerializer.Serialize(new { amount = PlainAmounts.Of(amount) }), Encoding.UTF8, "application/json");
            using var response = await _http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) return new MpRefundResult(null, response.StatusCode, body);
            using var doc = JsonDocument.Parse(body);
            return new MpRefundResult(Text(doc.RootElement, "id") ?? paymentId + "-refund", response.StatusCode, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new MpRefundResult(null, null, ex.Message);
        }
    }

    /// <summary>Creates a refund for a captured payment. Every call is a new refund; prefer <see cref="RefundAsync"/>.</summary>
    public async Task<(string? RefundId, string? Error)> CreateRefundAsync(string paymentId, decimal amount, string accessToken, CancellationToken ct = default)
    {
        try
        {
            using var request = Authorized(HttpMethod.Post, "/v1/payments/" + Uri.EscapeDataString(paymentId) + "/refunds", accessToken);
            request.Headers.Add("X-Idempotency-Key", Guid.NewGuid().ToString());
            request.Content = new StringContent(JsonSerializer.Serialize(new { amount = PlainAmounts.Of(amount) }), Encoding.UTF8, "application/json");
            using var response = await _http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) return (null, $"mp_refund_failed: HTTP {response.StatusCode}: {body}");
            using var doc = JsonDocument.Parse(body);
            return (Text(doc.RootElement, "id") ?? paymentId + "-refund", null);
        }
        catch (Exception ex)
        {
            return (null, "mp_refund_error: " + ex.Message);
        }
    }

    /// <summary>Fetches a payment from Mercado Pago. Returns null when the call fails.</summary>
    public async Task<MpPaymentLookup?> TryGetPaymentAsync(string paymentId, string accessToken, CancellationToken ct = default)
    {
        try
        {
            var details = await GetPaymentAsync(paymentId, accessToken, ct);
            if (details.Payment is not { } payment) return null;
            var approved = payment.Approved || string.Equals(payment.Status, "accredited", StringComparison.OrdinalIgnoreCase);
            return new MpPaymentLookup(approved, payment.ExternalReference, payment.PaymentId);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Fetches a payment with its amount, to compare with what was asked. <c>Payment</c> is null when Mercado Pago
    /// answers with an error, and <c>StatusCode</c> says which. Connection errors are thrown. Seller charges need the
    /// seller's token: the platform account cannot see them.
    /// </summary>
    public async Task<(MpPaymentDetails? Payment, HttpStatusCode? StatusCode)> GetPaymentAsync(string paymentId, string accessToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(paymentId) || string.IsNullOrWhiteSpace(accessToken)) return (null, null);
        using var request = Authorized(HttpMethod.Get, "/v1/payments/" + Uri.EscapeDataString(paymentId), accessToken);
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return (null, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return (Details(doc.RootElement, paymentId), response.StatusCode);
    }

    /// <summary>
    /// Every payment with your reference, newest first. Finds one whose notification got lost, and more than one when
    /// a customer tried again on the same page. <c>Payments</c> is null when Mercado Pago answers with an error.
    /// </summary>
    public async Task<(IReadOnlyList<MpPaymentDetails>? Payments, HttpStatusCode StatusCode)> FindPaymentsAsync(string externalReference, string accessToken, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        using var request = Authorized(HttpMethod.Get, "/v1/payments/search?sort=date_created&criteria=desc&external_reference=" + Uri.EscapeDataString(externalReference), accessToken);
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return (null, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var found = new List<MpPaymentDetails>();
        if (doc.RootElement.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array)
            foreach (var item in results.EnumerateArray())
                if (Text(item, "id") is { } id) found.Add(Details(item, id));
        return (found, response.StatusCode);
    }

    /// <summary>
    /// Checks credentials against Mercado Pago without making a payment: the access token with GET /users/me, and the
    /// OAuth client id and secret with a client-credentials token request (that token is thrown away).
    /// </summary>
    public async Task<MpConnectionTest> TestConnectionAsync(string? accessToken, CancellationToken ct = default)
    {
        var result = new MpConnectionTest { Currency = _options.Currency };
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            try
            {
                using var request = Authorized(HttpMethod.Get, "/users/me", accessToken);
                using var response = await _http.SendAsync(request, ct);
                result.TokenStatus = (int)response.StatusCode;
                result.Token = response.IsSuccessStatusCode ? MpCheck.Works : MpCheck.Refused;
                if (response.IsSuccessStatusCode)
                {
                    await using var stream = await response.Content.ReadAsStreamAsync(ct);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                    result.AccountId = Text(doc.RootElement, "id");
                    result.Nickname = Text(doc.RootElement, "nickname");
                    result.SiteId = Text(doc.RootElement, "site_id");
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                result.Token = MpCheck.Unreachable;
                result.Detail = ex.Message;
            }
        }

        if (_options.IsOAuthConfigured)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, Api + "/oauth/token")
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["grant_type"] = "client_credentials",
                        ["client_id"] = _options.OAuthClientId!,
                        ["client_secret"] = _options.OAuthClientSecret!
                    })
                };
                using var response = await _http.SendAsync(request, ct);
                result.ClientStatus = (int)response.StatusCode;
                result.Client = response.IsSuccessStatusCode ? MpCheck.Works : MpCheck.Refused;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                result.Client = MpCheck.Unreachable;
                result.Detail ??= ex.Message;
            }
        }

        result.ExpectedCurrency = CurrencyForSite(result.SiteId);
        return result;
    }

    /// <summary>The currency Mercado Pago uses in each country (site id), or null when unknown.</summary>
    public static string? CurrencyForSite(string? siteId) => siteId switch
    {
        "MCO" => "COP",
        "MLA" => "ARS",
        "MLB" => "BRL",
        "MLM" => "MXN",
        "MLC" => "CLP",
        "MPE" => "PEN",
        "MLU" => "UYU",
        _ => null
    };

    private static MpOAuthResult OAuthFailed(string error) => new(false, null, null, null, error);

    // Through the app's own HttpClient, so its timeout, logs and tests apply here too
    private PreferenceClient Preferences() => new(new DefaultHttpClient(_http), new PlainAmounts());

    private static MpPaymentDetails Details(JsonElement root, string paymentId) =>
        new(Text(root, "id") ?? paymentId, Text(root, "status"), Number(root, "transaction_amount"), Text(root, "currency_id"), Text(root, "external_reference"))
        {
            RefundedAmount = Number(root, "transaction_amount_refunded"),
            Method = Text(root, "payment_method_id")
        };

    private static decimal Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var parsed) ? parsed : 0m;

    private static HttpRequestMessage Authorized(HttpMethod method, string path, string accessToken)
    {
        var request = new HttpRequestMessage(method, Api + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    /// <summary>Mercado Pago sends ids as numbers or as text.</summary>
    private static string? Text(JsonElement root, string name) =>
        !root.TryGetProperty(name, out var value) ? null
        : value.ValueKind == JsonValueKind.String ? value.GetString()
        : value.ValueKind == JsonValueKind.Number ? value.GetRawText()
        : null;

    private sealed class TokenResponseDto
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("user_id")] public long? UserId { get; set; }
    }
}
