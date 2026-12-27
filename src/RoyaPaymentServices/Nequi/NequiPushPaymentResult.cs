namespace RoyaPaymentServices.Nequi;

public sealed record NequiPushPaymentResult(bool Success, string? TransactionId, string? ErrorCode, string? ErrorMessage);
