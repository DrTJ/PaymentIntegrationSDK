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
    public bool Refused => !Success && WompiAnswer.IsRefused(StatusCode);
}

/// <summary>
/// The two documents that a customer has to accept before a card is saved. Show a link to each and a box that the customer ticks,
/// and only then send the tokens with <see cref="WompiSaveCardRequest"/>. The tokens end after a while: get them each time.
/// </summary>
public sealed record WompiAgreements(string PolicyToken, string PolicyUrl, string PersonalDataToken, string PersonalDataUrl);

/// <summary><c>CardToken</c> comes from Wompi's own form (its widget with <c>data-widget-operation="tokenize"</c>) and works once.</summary>
public sealed record WompiSaveCardRequest(string CardToken, string CustomerEmail, string PolicyToken, string PersonalDataToken);

/// <summary>
/// A card that Wompi keeps. <c>Id</c> is its payment source: with it and the private key the card can be charged, so keep it on the
/// server. What Wompi does not say is null.
/// </summary>
public sealed record WompiSavedCard(string Id, string? Status, string? Brand, string? LastFour, string? ExpiryMonth, string? ExpiryYear)
{
    public bool Available => Status == "AVAILABLE";
}

/// <summary>When neither <c>Success</c> nor <c>Refused</c>, there was no clear answer: ask the customer to type the card again.</summary>
public sealed record WompiSaveCardResult(WompiSavedCard? Card, HttpStatusCode? StatusCode, string? Error)
{
    public bool Success => Card is not null;
    public bool Refused => !Success && WompiAnswer.IsRefused(StatusCode);
}

/// <summary>
/// One payment with a saved card. <c>Reference</c> must be new for every try. <c>Recurring</c> is for charges of the same amount on fixed
/// days; false when the customer is there and picks the card.
/// </summary>
public sealed record WompiCardCharge(string Reference, decimal Amount, string SavedCardId, string CustomerEmail, int Installments = 1, bool Recurring = false);

/// <summary>
/// <c>Transaction</c> usually starts as PENDING: read it again, or wait for the event. When it is null and not <c>Refused</c>, there was no
/// clear answer and the card may be charged: do not try again with another reference before the event or Wompi's panel tells.
/// </summary>
public sealed record WompiChargeResult(WompiTransaction? Transaction, HttpStatusCode? StatusCode, string? Error)
{
    public bool Refused => Transaction is null && WompiAnswer.IsRefused(StatusCode);
}

internal static class WompiAnswer
{
    internal static bool IsRefused(HttpStatusCode? status) => status is { } code && (int)code is >= 400 and < 500 && code is not (HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout);
}

public enum WompiCheck { NotSet, Works, Refused, Unreachable }

/// <summary>Outcome of <see cref="WompiClient.TestConnectionAsync"/>.</summary>
public sealed record WompiConnectionTest(WompiCheck PublicKey, string? MerchantName);
