namespace RoyaPaymentServices.Nequi;

public sealed record NequiResult(bool Success, string? ErrorCode, string? ErrorMessage);
