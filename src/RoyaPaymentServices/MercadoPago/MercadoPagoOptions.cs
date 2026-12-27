namespace RoyaPaymentServices.MercadoPago;

/// <summary>
/// Credentials for the Mercado Pago Connect (OAuth) flow. Per-call access tokens (platform or connected seller) are
/// passed explicitly to <see cref="MercadoPagoClient"/> methods, not stored here.
/// </summary>
public sealed class MercadoPagoOptions
{
    /// <summary>Public application client id used for seller Connect (OAuth authorize URL).</summary>
    public string? OAuthClientId { get; set; }

    /// <summary>OAuth client secret used when exchanging an authorization code for seller tokens.</summary>
    public string? OAuthClientSecret { get; set; }

    /// <summary>ISO 4217 currency for Checkout Pro items (e.g. ARS, BRL, MXN, COP).</summary>
    public string Currency { get; set; } = "ARS";

    public bool IsOAuthConfigured => !string.IsNullOrWhiteSpace(OAuthClientId) && !string.IsNullOrWhiteSpace(OAuthClientSecret);
}
