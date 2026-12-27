using System.Net;

namespace RoyaPaymentServices.MercadoPago;

/// <summary>
/// Outcome of a refund. When neither <c>Success</c> nor <c>Refused</c>, there was no clear answer and the money may have
/// moved: send it again with the same key.
/// </summary>
public sealed record MpRefundResult(string? RefundId, HttpStatusCode? StatusCode, string? Error)
{
    public bool Success => RefundId is not null;

    /// <summary>Mercado Pago said no: nothing was given back.</summary>
    public bool Refused => !Success && StatusCode is { } code && (int)code is >= 400 and < 500 && code is not (HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout or HttpStatusCode.Conflict);
}
