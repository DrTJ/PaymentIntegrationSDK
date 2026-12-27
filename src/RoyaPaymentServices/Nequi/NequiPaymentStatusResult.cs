namespace RoyaPaymentServices.Nequi;

public sealed record NequiPaymentStatusResult(bool Success, NequiPaymentState State, string? RawStatus, string? ErrorCode, string? ErrorMessage);
