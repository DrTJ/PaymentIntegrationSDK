namespace RoyaPaymentServices.DLocal;

/// <summary>
/// A payment on dLocal's hosted page (the redirect flow). <paramref name="Country"/> is two letters, such as CO.
/// <paramref name="OrderId"/> is the app's own unique id; a new one for every try.
/// </summary>
public sealed record DLocalPaymentRequest(decimal Amount, string Currency, string Country, string OrderId, string PayerName, string PayerEmail)
{
    /// <summary>The payer's document number. Several countries require it.</summary>
    public string? PayerDocument { get; init; }

    /// <summary>Where dLocal sends notifications of this payment.</summary>
    public string? NotificationUrl { get; init; }

    /// <summary>Where the customer returns after paying.</summary>
    public string? CallbackUrl { get; init; }

    /// <summary>For example <c>CARD</c>. Null: the customer picks on dLocal's page.</summary>
    public string? PaymentMethodId { get; init; }

    public string? Description { get; init; }

    /// <summary>Makes creating this payment safe to send again: the same key gives the same payment for 7 days. 42 characters at most.</summary>
    public string? IdempotencyKey { get; init; }
}

/// <summary>What dLocal says about one payment. Compare the amount and order id with your own records.</summary>
public sealed record DLocalPayment(string Id, string? Status, decimal Amount, string? Currency, string? OrderId)
{
    public string? StatusDetail { get; init; }

    /// <summary>The hosted page, only on the answer to a new payment.</summary>
    public string? RedirectUrl { get; init; }

    public bool Paid => string.Equals(Status, "PAID", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A payment that dLocal created, or why not.</summary>
public sealed record DLocalPaymentResult(bool Success, DLocalPayment? Payment, System.Net.HttpStatusCode? StatusCode, string? Error)
{
    /// <summary>dLocal answered and said no. Without <see cref="Success"/> or this, the payment may exist: look it up.</summary>
    public bool Refused => StatusCode is { } code && (int)code is >= 400 and < 500;
}

/// <summary>
/// A refund. <c>Status</c> is <c>PENDING</c>, <c>SUCCESS</c> or <c>REJECTED</c>. Cash and bank transfer refunds are always
/// <c>PENDING</c> at first and confirmed later by notification.
/// </summary>
public sealed record DLocalRefundResult(string? RefundId, string? Status, System.Net.HttpStatusCode? StatusCode, string? Error)
{
    public bool Success => RefundId is not null && !string.Equals(Status, "REJECTED", StringComparison.OrdinalIgnoreCase);
    public bool Refused => string.Equals(Status, "REJECTED", StringComparison.OrdinalIgnoreCase) || StatusCode is { } code && (int)code is >= 400 and < 500;
}
