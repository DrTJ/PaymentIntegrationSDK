using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace RoyaPaymentServices.Nequi;

/// <summary>
/// Client for the Nequi Conecta APIs (OAuth2 token + Push Payment). Verified against Nequi's public developer
/// portal (developer.nequi.com.co) on 2026-08-24 — see per-method remarks for what's confirmed vs. placeholder.
/// Stateless aside from the token cache; safe to register with any DI lifetime (pass a shared
/// <see cref="NequiTokenCache" /> singleton so the token survives across instances).
/// </summary>
public sealed class NequiClient
{
    private sealed class TokenResponseDto
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonPropertyName("token_type")]
        public string? TokenType { get; set; }
    }

    /// <summary>Nequi's names start with a capital (RequestMessage); the web defaults would send requestMessage.</summary>
    private static readonly JsonSerializerOptions EnvelopeJson = new() { PropertyNamingPolicy = null };

    private readonly HttpClient _http;

    private readonly NequiOptions _options;

    private readonly NequiTokenCache _tokenCache;

    public bool IsConfigured => _options.IsConfigured;

    public NequiClient(HttpClient httpClient, NequiOptions options, NequiTokenCache tokenCache)
    {
        _http = httpClient;
        _options = options;
        _tokenCache = tokenCache;
    }

    /// <summary>Gets a cached access token, fetching a new one from Nequi when the cache is empty or about to expire.</summary>
    public Task<NequiTokenResult?> GetAccessTokenAsync(CancellationToken ct = default)
    {
        // The host is part of the key: the same client id in QA and production must never share a token.
        var cacheKey = _options.OAuthBaseUrl + "|" + (_options.OAuthClientId ?? "default");
        return _tokenCache.GetOrFetchAsync(cacheKey, FetchTokenAsync, ct);
    }

    private async Task<NequiTokenResult?> FetchTokenAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.OAuthClientId) || string.IsNullOrWhiteSpace(_options.OAuthClientSecret))
        {
            return null;
        }
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(_options.OAuthClientId + ":" + _options.OAuthClientSecret));
        using var request = new HttpRequestMessage(HttpMethod.Post, _options.OAuthBaseUrl + "/token?grant_type=client_credentials");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" });
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }
        var payload = await response.Content.ReadFromJsonAsync<TokenResponseDto>(ct);
        if (string.IsNullOrWhiteSpace(payload?.AccessToken))
        {
            return null;
        }
        return new NequiTokenResult
        {
            AccessToken = payload.AccessToken,
            TokenType = payload.TokenType,
            ExpiresInSeconds = payload.ExpiresIn
        };
    }

    /// <summary>Sends a push-payment notification to the customer's Nequi app. Verified request/response field names.</summary>
    public async Task<NequiPushPaymentResult> RequestPushPaymentAsync(NequiPushPaymentRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.MerchantCode))
        {
            return new NequiPushPaymentResult(Success: false, null, "not_configured", "MerchantCode is not set.");
        }
        var token = await GetAccessTokenAsync(ct);
        if (token is null)
        {
            return new NequiPushPaymentResult(Success: false, null, "no_token", "Could not obtain a Nequi access token.");
        }
        var rq = new Dictionary<string, object?>
        {
            ["phoneNumber"] = request.PhoneNumber,
            ["code"] = _options.MerchantCode,
            ["value"] = request.Value.ToString("F2", CultureInfo.InvariantCulture),
            ["reference1"] = Truncate(request.Reference1, 45),
            ["reference2"] = Truncate(request.Reference2, 45),
            ["reference3"] = Truncate(request.Reference3, 45)
        };
        var envelope = BuildEnvelope("paymentservice", "unregisteredpayment", "unregisteredPaymentRQ", rq);
        var (success, json, error) = await PostAsync("/payments/v2/-services-paymentservice-unregisteredpayment", envelope, token.AccessToken, ct);
        if (!success)
        {
            return new NequiPushPaymentResult(Success: false, null, "http_error", error);
        }
        var transactionId = TryGetResponseString(json, "unregisteredPaymentRS", "transactionId");
        if (transactionId is null)
        {
            return new NequiPushPaymentResult(Success: false, null, "no_transaction_id", "Response did not contain a transactionId.");
        }
        return new NequiPushPaymentResult(Success: true, transactionId, null, null);
    }

    /// <summary>
    /// Polls the status of a previously created push payment.
    /// PLACEHOLDER — the request body's leaf field names (beyond the envelope) and the response's status field(s)
    /// were not confirmed on the portal (the "getStatusPaymentRQ"/"...RS" sub-nodes weren't drilled). This best-effort
    /// implementation sends <c>{ phoneNumber, transactionId }</c> — the two identifiers the portal confirms are used
    /// for payment lookups elsewhere — and looks for a <c>state</c>/<c>status</c> string in the response. Update once
    /// Nequi Conecta confirms the real shape (check the portal's "getStatusPaymentRQ" model, or a Postman collection).
    /// </summary>
    public async Task<NequiPaymentStatusResult> GetPaymentStatusAsync(string transactionId, string phoneNumber, CancellationToken ct = default)
    {
        var token = await GetAccessTokenAsync(ct);
        if (token is null)
        {
            return new NequiPaymentStatusResult(Success: false, NequiPaymentState.Unknown, null, "no_token", "Could not obtain a Nequi access token.");
        }
        var rq = new Dictionary<string, object?>
        {
            ["phoneNumber"] = phoneNumber,
            ["transactionId"] = transactionId,
            ["code"] = _options.MerchantCode
        };
        var envelope = BuildEnvelope("paymentservice", "getstatuspayment", "getStatusPaymentRQ", rq);
        var (success, json, error) = await PostAsync("/payments/v2/-services-paymentservice-getstatuspayment", envelope, token.AccessToken, ct);
        if (!success)
        {
            return new NequiPaymentStatusResult(Success: false, NequiPaymentState.Unknown, null, "http_error", error);
        }
        var rawStatus = TryGetResponseString(json, "getStatusPaymentRS", "state") ?? TryGetResponseString(json, "getStatusPaymentRS", "status");
        var state = rawStatus?.ToUpperInvariant() switch
        {
            "PENDING" or "PENDIENTE" => NequiPaymentState.Pending,
            "EXITOSA" or "CONFIRMED" or "APPROVED" or "ACCEPTED" => NequiPaymentState.Approved,
            "RECHAZADA" or "DECLINED" or "REJECTED" => NequiPaymentState.Rejected,
            "CANCELLED" or "CANCELADA" or "CANCELED" => NequiPaymentState.Cancelled,
            _ => NequiPaymentState.Unknown
        };
        return new NequiPaymentStatusResult(Success: true, state, rawStatus, null, null);
    }

    /// <summary>
    /// Cancels a still-pending push payment. PLACEHOLDER — request/response field names not confirmed on the
    /// portal beyond the shared envelope; sends <c>{ phoneNumber, transactionId }</c> as a best guess.
    /// </summary>
    public async Task<NequiResult> CancelPushPaymentAsync(string transactionId, string phoneNumber, CancellationToken ct = default)
    {
        var token = await GetAccessTokenAsync(ct);
        if (token is null)
        {
            return new NequiResult(Success: false, "no_token", "Could not obtain a Nequi access token.");
        }
        var rq = new Dictionary<string, object?>
        {
            ["phoneNumber"] = phoneNumber,
            ["transactionId"] = transactionId,
            ["code"] = _options.MerchantCode
        };
        var envelope = BuildEnvelope("paymentservice", "cancelunregisteredpayment", "cancelUnregisteredPaymentRQ", rq);
        var (success, _, error) = await PostAsync("/payments/v2/-services-paymentservice-cancelunregisteredpayment", envelope, token.AccessToken, ct);
        return success ? new NequiResult(Success: true, null, null) : new NequiResult(Success: false, "http_error", error);
    }

    /// <summary>
    /// Reverses/refunds a completed push payment. PLACEHOLDER — request/response field names not confirmed on the
    /// portal beyond the shared envelope; sends <c>{ transactionId, code }</c> as a best guess.
    /// </summary>
    public async Task<NequiResult> ReverseTransactionAsync(string transactionId, CancellationToken ct = default)
    {
        var token = await GetAccessTokenAsync(ct);
        if (token is null)
        {
            return new NequiResult(Success: false, "no_token", "Could not obtain a Nequi access token.");
        }
        var rq = new Dictionary<string, object?>
        {
            ["transactionId"] = transactionId,
            ["code"] = _options.MerchantCode
        };
        var envelope = BuildEnvelope("reverseservices", "reversetransaction", "reverseTransactionRQ", rq);
        var (success, _, error) = await PostAsync("/payments/v2/-services-reverseservices-reversetransaction", envelope, token.AccessToken, ct);
        return success ? new NequiResult(Success: true, null, null) : new NequiResult(Success: false, "http_error", error);
    }

    private object BuildEnvelope(string serviceName, string serviceOperation, string requestBodyKey, object requestBodyValue)
    {
        return new
        {
            RequestMessage = new
            {
                RequestHeader = new
                {
                    Channel = _options.Channel,
                    RequestDate = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffK"),
                    MessageID = NewMessageId(),
                    ClientID = _options.HeaderClientId,
                    Destination = new
                    {
                        ServiceName = serviceName,
                        ServiceOperation = serviceOperation,
                        ServiceRegion = _options.ServiceRegion,
                        ServiceVersion = _options.ServiceVersion
                    }
                },
                RequestBody = new
                {
                    any = new Dictionary<string, object> { [requestBodyKey] = requestBodyValue }
                }
            }
        };
    }

    private async Task<(bool Success, JsonNode? Json, string? Error)> PostAsync(string relativePath, object envelope, string accessToken, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _options.PaymentsBaseUrl + relativePath);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Add("x-api-key", _options.ApiKey);
            request.Content = JsonContent.Create(envelope, options: EnvelopeJson);
            using var response = await _http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var json = string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);
            if (!response.IsSuccessStatusCode)
            {
                return (Success: false, Json: json, Error: $"HTTP {response.StatusCode}: {body}");
            }
            return (Success: true, Json: json, Error: null);
        }
        catch (Exception ex)
        {
            return (Success: false, Json: null, Error: ex.Message);
        }
    }

    private static string? TryGetResponseString(JsonNode? json, string rsKey, string field)
    {
        return json?["ResponseMessage"]?["ResponseBody"]?["any"]?[rsKey]?[field]?.GetValue<string>();
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is { Length: var length } && length > maxLength ? value[..maxLength] : value;

    private static string NewMessageId()
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        Span<char> buffer = stackalloc char[10];
        for (var i = 0; i < buffer.Length; i++) buffer[i] = alphabet[Random.Shared.Next(alphabet.Length)];
        return new string(buffer);
    }
}
