namespace RoyaPaymentServices.Wompi;

/// <summary>The four keys of a Wompi merchant, from its panel. Test and production have different ones.</summary>
public sealed class WompiOptions
{
    /// <summary><c>pub_test_</c> or <c>pub_prod_</c>.</summary>
    public string PublicKey { get; set; } = "";

    /// <summary><c>prv_test_</c> or <c>prv_prod_</c>. Reads and voids transactions, and saves and charges cards.</summary>
    public string PrivateKey { get; set; } = "";

    /// <summary><c>test_events_</c> or <c>prod_events_</c>. Checks webhooks.</summary>
    public string EventsSecret { get; set; } = "";

    /// <summary><c>test_integrity_</c> or <c>prod_integrity_</c>. Signs the payment page and charges of saved cards.</summary>
    public string IntegritySecret { get; set; } = "";

    public bool UseSandbox { get; set; } = true;

    /// <summary>Wompi Colombia charges in pesos only.</summary>
    public string Currency { get; set; } = "COP";

    public string BaseUrl => UseSandbox ? "https://sandbox.wompi.co/v1" : "https://production.wompi.co/v1";
}
