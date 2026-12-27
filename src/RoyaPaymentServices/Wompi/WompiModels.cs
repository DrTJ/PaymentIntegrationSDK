using System.Net;

namespace RoyaPaymentServices.Wompi;

/// <summary>
/// <c>Reference</c> must be new for every try: Wompi does not take the same one twice, not even after a rejection. The
/// page stops taking payments at <c>ExpiresAt</c>; null leaves it open. Wompi adds <c>id</c>, the transaction, to
/// <c>RedirectUrl</c>; null keeps the customer on Wompi.
/// </summary>
public sealed record WompiCheckoutRequest(string Reference, decimal Amount, DateTimeOffset? ExpiresAt = null, string? RedirectUrl = null);

/// <summary>
/// What Wompi says about one transaction. Compare the amount, currency and reference with your own records. <c>Status</c>
/// is PENDING, APPROVED, DECLINED, VOIDED or ERROR; <c>Method</c> is for example CARD, PSE or NEQUI.
/// </summary>
public sealed record WompiTransaction(string Id, string? Status, decimal Amount, string? Currency, string? Reference, string? Method)
{
    public bool Approved => Status == "APPROVED";

    /// <summary>It was approved and then given back.</summary>
    public bool Voided => Status == "VOIDED";
}

/// <summary>When neither <c>Success</c> nor <c>Refused</c>, there was no clear answer: read the transaction again.</summary>
public sealed record WompiVoidResult(bool Success, HttpStatusCode? StatusCode, string? Error)
{
    public bool Refused => !Success && StatusCode is { } code && (int)code is >= 400 and < 500 && code is not (HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout);
}

public enum WompiCheck { NotSet, Works, Refused, Unreachable }

/// <summary>Outcome of <see cref="WompiClient.TestConnectionAsync"/>.</summary>
public sealed record WompiConnectionTest(WompiCheck PublicKey, string? MerchantName);
