namespace RoyaPaymentServices.DLocal;

/// <summary>The three keys of a dLocal merchant, from its dashboard. Sandbox and production have different ones.</summary>
public sealed class DLocalOptions
{
    /// <summary>Sent as <c>X-Login</c>.</summary>
    public string Login { get; set; } = "";

    /// <summary>Sent as <c>X-Trans-Key</c>.</summary>
    public string TransKey { get; set; } = "";

    /// <summary>Signs every request and checks every notification. Never sent.</summary>
    public string SecretKey { get; set; } = "";

    public bool UseSandbox { get; set; } = true;

    /// <summary>Null: dLocal's own address for <see cref="UseSandbox"/>.</summary>
    public string? BaseUrlOverride { get; set; }

    public string BaseUrl => BaseUrlOverride?.TrimEnd('/') ?? (UseSandbox ? "https://sandbox.dlocal.com" : "https://api.dlocal.com");
}
