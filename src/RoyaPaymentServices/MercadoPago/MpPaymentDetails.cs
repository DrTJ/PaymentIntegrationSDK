namespace RoyaPaymentServices.MercadoPago;

/// <summary>What Mercado Pago says about one payment. Compare the amount and reference with your own records.</summary>
public sealed record MpPaymentDetails(string PaymentId, string? Status, decimal Amount, string? Currency, string? ExternalReference)
{
    /// <summary>What was given back so far, all refunds together.</summary>
    public decimal RefundedAmount { get; init; }

    /// <summary>For example visa or pse.</summary>
    public string? Method { get; init; }

    public bool Approved => string.Equals(Status, "approved", StringComparison.OrdinalIgnoreCase);
}
