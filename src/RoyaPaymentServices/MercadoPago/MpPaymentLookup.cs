namespace RoyaPaymentServices.MercadoPago;

public sealed record MpPaymentLookup(bool Approved, string? ExternalReference, string? PaymentId);
