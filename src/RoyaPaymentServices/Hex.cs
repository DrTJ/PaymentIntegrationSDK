using System.Security.Cryptography;

namespace RoyaPaymentServices;

internal static class Hex
{
    public static string Lower(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    /// <summary>Compares without giving away, by its time, how much of the text was right.</summary>
    public static bool Same(byte[] ours, string? theirs)
    {
        if (theirs?.Trim() is not { } text || text.Length != ours.Length * 2) return false;
        try { return CryptographicOperations.FixedTimeEquals(ours, Convert.FromHexString(text)); }
        catch (FormatException) { return false; }
    }
}
