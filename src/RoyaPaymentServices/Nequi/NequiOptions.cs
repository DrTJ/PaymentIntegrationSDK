namespace RoyaPaymentServices.Nequi;

/// <summary>
/// Credentials and per-merchant coordinates for the Nequi Conecta APIs. Two groups of fields:
/// OAuth2 client-credentials (well documented, safe to trust) and the <c>RequestHeader</c>/<c>Destination</c>
/// coordinates Nequi assigns per merchant during onboarding (not published on the public developer portal —
/// these arrive with sandbox/production credentials). The latter are seeded with placeholder values below;
/// replace them once Nequi Conecta provides the real values.
/// </summary>
public sealed class NequiOptions
{
    /// <summary>OAuth2 client_id used against <c>POST /token</c>.</summary>
    public string? OAuthClientId { get; set; }

    /// <summary>OAuth2 client_secret used against <c>POST /token</c>.</summary>
    public string? OAuthClientSecret { get; set; }

    /// <summary>The <c>x-api-key</c> header required on every <c>/payments/v2/...</c> call (separate from the OAuth credentials — issued by Nequi Conecta).</summary>
    public string? ApiKey { get; set; }

    /// <summary>Merchant "code" (tipo y número de identificación del comercio) sent as <c>code</c> in push-payment requests. Assigned by Nequi Conecta.</summary>
    public string? MerchantCode { get; set; }

    /// <summary>True for the sandbox environment, false for production.</summary>
    public bool UseSandbox { get; set; } = true;

    /// <summary>
    /// Base host for the OAuth token endpoint. Not shown on the public Nequi developer portal (which only
    /// documents the relative <c>/token</c> path) — this default is an assumption pending confirmation from
    /// Nequi Conecta onboarding. Override once confirmed.
    /// </summary>
    public string? OAuthBaseUrlOverride { get; set; }

    /// <summary>
    /// Base host for the payments API (<c>/payments/v2/...</c>). Same caveat as <see cref="OAuthBaseUrlOverride" /> —
    /// assumed, not confirmed from the public portal.
    /// </summary>
    public string? PaymentsBaseUrlOverride { get; set; }

    public string OAuthBaseUrl =>
        OAuthBaseUrlOverride ?? (UseSandbox ? "https://oauth.sandbox.nequi.com" : "https://oauth.nequi.com");

    public string PaymentsBaseUrl =>
        PaymentsBaseUrlOverride ?? (UseSandbox ? "https://api.sandbox.nequi.com" : "https://api.nequi.com");

    /// <summary>RequestHeader.Channel — canal por el que se envía el mensaje. PLACEHOLDER pending Nequi Conecta.</summary>
    public string Channel { get; set; } = "PLACEHOLDER-CHANNEL";

    /// <summary>
    /// RequestHeader.ClientID — terminal/nodo/servidor/contenedor desde donde se lanza la petición (max 25
    /// alphanumeric chars). NOT the OAuth client id — a separate traceability identifier. PLACEHOLDER pending
    /// Nequi Conecta.
    /// </summary>
    public string HeaderClientId { get; set; } = "PLACEHOLDER-HEADER-CLIENT-ID";

    /// <summary>Destination.ServiceRegion. PLACEHOLDER pending Nequi Conecta.</summary>
    public string ServiceRegion { get; set; } = "PLACEHOLDER-SERVICE-REGION";

    /// <summary>Destination.ServiceVersion. PLACEHOLDER pending Nequi Conecta.</summary>
    public string ServiceVersion { get; set; } = "PLACEHOLDER-SERVICE-VERSION";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(OAuthClientId) && !string.IsNullOrWhiteSpace(OAuthClientSecret) && !string.IsNullOrWhiteSpace(ApiKey);
}
