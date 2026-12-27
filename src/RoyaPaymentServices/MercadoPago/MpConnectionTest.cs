namespace RoyaPaymentServices.MercadoPago;

public enum MpCheck { NotSet, Works, Refused, Unreachable }

/// <summary>Outcome of <see cref="MercadoPagoClient.TestConnectionAsync"/>.</summary>
public sealed class MpConnectionTest
{
    /// <summary>For the caller to record which credential set was tested.</summary>
    public bool Production { get; set; }
    public string Currency { get; set; } = "";
    public MpCheck Token { get; set; }
    public int? TokenStatus { get; set; }
    public string? AccountId { get; set; }
    public string? Nickname { get; set; }
    public string? SiteId { get; set; }
    public MpCheck Client { get; set; }
    public int? ClientStatus { get; set; }
    public string? ExpectedCurrency { get; set; }
    public string? Detail { get; set; }

    public bool CurrencyMismatch =>
        ExpectedCurrency is not null && !string.Equals(ExpectedCurrency, Currency, StringComparison.OrdinalIgnoreCase);
}
