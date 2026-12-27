using System.Security.Cryptography;
using System.Text;

namespace RoyaPaymentServices.DLocal;

/// <summary>
/// dLocal's V2-HMAC-SHA256 signature: HMAC-SHA256 with the secret key over <c>X-Login + X-Date + body</c>, in hex. The
/// same signature is on requests to dLocal and on its notifications.
/// </summary>
public static class DLocalSignature
{
    public const string Scheme = "V2-HMAC-SHA256";

    public static string Header(string login, string xDate, string body, string secretKey) =>
        $"{Scheme}, Signature: {Hex.Lower(Compute(login, xDate, body, secretKey))}";

    /// <summary>
    /// Says whether dLocal sent a notification. Use the body exactly as it came in, its <c>X-Date</c> header and its
    /// <c>Authorization</c> header. It does not replace looking the payment up.
    /// </summary>
    public static bool IsValid(string? authorization, string? login, string? xDate, string? body, string? secretKey)
    {
        if (string.IsNullOrWhiteSpace(authorization) || string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(xDate) || string.IsNullOrWhiteSpace(secretKey)) return false;
        var marker = authorization.IndexOf("Signature:", StringComparison.OrdinalIgnoreCase);
        if (marker < 0 || !authorization.TrimStart().StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)) return false;
        var theirs = authorization[(marker + "Signature:".Length)..].Trim();
        return Hex.Same(Compute(login, xDate, body ?? "", secretKey), theirs);
    }

    private static byte[] Compute(string login, string xDate, string body, string secretKey) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secretKey), Encoding.UTF8.GetBytes(login + xDate + body));
}
