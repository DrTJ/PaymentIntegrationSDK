namespace RoyaPaymentServices.MercadoPago;

/// <summary>A blank <c>SuccessUrl</c> sends no return addresses, for example on a computer without HTTPS.</summary>
public sealed record MpCheckoutRequest(string Title, decimal Amount, string ExternalReference, string SuccessUrl, string FailureUrl, string? PayerEmail = null, decimal? MarketplaceFee = null)
{
    /// <summary>The page stops taking payments at this moment. Null: it stays open.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Where Mercado Pago sends the notifications of this checkout. Null: the address in the panel.</summary>
    public string? NotificationUrl { get; init; }

    /// <summary>Kinds of payment to leave out, for example <c>ticket</c> and <c>atm</c>: cash at a shop can take days.</summary>
    public IReadOnlyList<string>? ExcludedPaymentTypes { get; init; }
}
