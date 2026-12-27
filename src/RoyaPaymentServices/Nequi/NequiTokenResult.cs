namespace RoyaPaymentServices.Nequi;

/// <summary>Result of a client-credentials token request against <c>POST /token</c>. Verified against Nequi's public developer portal.</summary>
public sealed class NequiTokenResult
{
    public required string AccessToken { get; init; }

    public string? TokenType { get; init; }

    public int ExpiresInSeconds { get; init; }

    public DateTimeOffset ObtainedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset ExpiresAtUtc => ObtainedAtUtc.AddSeconds(ExpiresInSeconds);
}
