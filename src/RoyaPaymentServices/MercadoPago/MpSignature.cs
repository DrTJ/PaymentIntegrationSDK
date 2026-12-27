using System.Security.Cryptography;
using System.Text;

namespace RoyaPaymentServices.MercadoPago;

/// <summary>
/// Checks that a webhook comes from Mercado Pago. It does not replace <see cref="MercadoPagoClient.GetPaymentAsync"/>:
/// a real notification can be old, or sent again.
/// </summary>
public static class MpSignature
{
    /// <param name="xSignature">The <c>x-signature</c> header.</param>
    /// <param name="xRequestId">The <c>x-request-id</c> header, if there is one.</param>
    /// <param name="queryDataId"><c>data.id</c> from the address, not from the body: that is the one Mercado Pago signs.</param>
    /// <param name="secret">The webhook secret of the panel. Test and production have different ones.</param>
    public static bool IsValid(string? xSignature, string? xRequestId, string? queryDataId, string? secret)
    {
        if (string.IsNullOrWhiteSpace(xSignature) || string.IsNullOrWhiteSpace(queryDataId) || string.IsNullOrWhiteSpace(secret)) return false;
        string? timestamp = null, hash = null;
        foreach (var part in xSignature.Split(','))
        {
            var pair = part.Split('=', 2);
            if (pair.Length != 2) continue;
            if (pair[0].Trim() == "ts") timestamp ??= pair[1].Trim();
            else if (pair[0].Trim() == "v1") hash ??= pair[1].Trim();
        }
        if (string.IsNullOrEmpty(timestamp) || string.IsNullOrEmpty(hash)) return false;
        var request = string.IsNullOrWhiteSpace(xRequestId) ? "" : $"request-id:{xRequestId.Trim()};";
        // Mercado Pago signs an id with letters in lower case
        var manifest = $"id:{queryDataId.Trim().ToLowerInvariant()};{request}ts:{timestamp};";
        return Hex.Same(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest)), hash);
    }
}
