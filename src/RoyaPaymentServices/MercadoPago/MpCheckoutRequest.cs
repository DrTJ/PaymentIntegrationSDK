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

    /// <summary>Where the customer returns while the payment is pending, such as cash or a bank transfer. Null: <c>FailureUrl</c>.</summary>
    public string? PendingUrl { get; init; }

    /// <summary>Makes creating this checkout safe to send again: the same key gives the same checkout. Null: no key is sent.</summary>
    public string? IdempotencyKey { get; init; }

    /// <summary>Values Mercado Pago keeps with the payment and sends back, such as the app's own ids. Never put secrets here.</summary>
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }

    /// <summary>The currency of this checkout. Null: <see cref="MercadoPagoOptions.Currency"/>. It must still be the account country's.</summary>
    public string? Currency { get; init; }
}
