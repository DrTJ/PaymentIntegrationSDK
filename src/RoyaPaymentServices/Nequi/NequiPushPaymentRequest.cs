namespace RoyaPaymentServices.Nequi;

/// <summary>
/// Request for <c>unregisteredpayment</c> (push a payment notification to the customer's Nequi app).
/// Field names verified against Nequi's public developer portal.
/// </summary>
/// <param name="PhoneNumber">The Nequi customer's phone number to charge.</param>
/// <param name="Value">Amount to charge (no thousands separator; '.' as decimal point).</param>
/// <param name="Reference1">Concept/description shown to the customer in their Nequi movements. Max 45 chars, no special characters.</param>
/// <param name="Reference2">Optional extra info for reporting. Max 45 chars, no special characters.</param>
/// <param name="Reference3">Optional extra info for reporting. Max 45 chars, no special characters.</param>
public sealed record NequiPushPaymentRequest(string PhoneNumber, decimal Value, string Reference1, string? Reference2 = null, string? Reference3 = null);
