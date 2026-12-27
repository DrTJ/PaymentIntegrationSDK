namespace RoyaPaymentServices.MercadoPago;

public sealed record MpCheckoutResult(string RedirectUrl, string? PreferenceId);
