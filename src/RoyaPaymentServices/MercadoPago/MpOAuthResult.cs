namespace RoyaPaymentServices.MercadoPago;

/// <summary>Result of a Mercado Pago OAuth token exchange (seller account connect).</summary>
public sealed record MpOAuthResult(bool Success, string? MercadoPagoUserId, string? AccessToken, string? RefreshToken, string? Error);
