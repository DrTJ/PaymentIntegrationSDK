namespace RoyaPaymentServices.MercadoPago;

/// <summary>What Mercado Pago says about one payment. Compare the amount and reference with your own records.</summary>
public sealed record MpPaymentDetails(string PaymentId, string? Status, decimal Amount, string? Currency, string? ExternalReference)
{
    public bool Approved => string.Equals(Status, "approved", StringComparison.OrdinalIgnoreCase);
}
