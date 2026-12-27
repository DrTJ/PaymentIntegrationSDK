namespace RoyaPaymentServices.MercadoPago;

public sealed record MpCheckoutRequest(string Title, decimal Amount, string ExternalReference, string SuccessUrl, string FailureUrl, string? PayerEmail = null, decimal? MarketplaceFee = null);
