using RoyaPaymentServices.DLocal;
using RoyaPaymentServices.MercadoPago;
using RoyaPaymentServices.Nequi;
using RoyaPaymentServices.Wompi;

namespace RoyaPaymentServices.Configuration;

public enum PaymentEnvironment
{
    /// <summary>Test credentials and sandbox addresses: no real money moves.</summary>
    Qa,
    Production
}

/// <summary>
/// Every payment setting of an app. Both credential sets stay saved, and <see cref="Environment"/> alone picks the one
/// in use, so going live never means pasting keys over test keys. QA is the default: production must be asked for.
/// </summary>
public sealed class PaymentOptions
{
    public const string Section = "Payments";

    public PaymentEnvironment Environment { get; set; } = PaymentEnvironment.Qa;
    public MercadoPagoSettings MercadoPago { get; set; } = new();
    public NequiSettings Nequi { get; set; } = new();
    public WompiSettings Wompi { get; set; } = new();
    public DLocalSettings DLocal { get; set; } = new();

    public MercadoPagoCredentials ActiveMercadoPago => Environment == PaymentEnvironment.Production ? MercadoPago.Production : MercadoPago.Qa;
    public NequiCredentials ActiveNequi => Environment == PaymentEnvironment.Production ? Nequi.Production : Nequi.Qa;
    public WompiCredentials ActiveWompi => Environment == PaymentEnvironment.Production ? Wompi.Production : Wompi.Qa;
    public DLocalCredentials ActiveDLocal => Environment == PaymentEnvironment.Production ? DLocal.Production : DLocal.Qa;

    /// <summary>
    /// What is wrong with the credentials in use, naming settings and never their values. A provider with nothing filled
    /// in is simply off and is not reported.
    /// </summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        void Need(string provider, string name, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) problems.Add($"{Section}:{provider}:{Environment}:{name} is missing.");
        }

        var mp = ActiveMercadoPago;
        if (mp.Any)
        {
            Need("MercadoPago", nameof(mp.AccessToken), mp.AccessToken);
            // The id and secret are only for connecting sellers, but one without the other never works.
            if (!string.IsNullOrWhiteSpace(mp.ClientId)) Need("MercadoPago", nameof(mp.ClientSecret), mp.ClientSecret);
            if (!string.IsNullOrWhiteSpace(mp.ClientSecret)) Need("MercadoPago", nameof(mp.ClientId), mp.ClientId);
            if (Environment == PaymentEnvironment.Production && mp.AccessToken?.TrimStart().StartsWith("TEST-", StringComparison.OrdinalIgnoreCase) == true)
                problems.Add($"{Section}:MercadoPago:Production:AccessToken is a test token.");
        }

        var nequi = ActiveNequi;
        if (nequi.Any)
        {
            Need("Nequi", nameof(nequi.ClientId), nequi.ClientId);
            Need("Nequi", nameof(nequi.ClientSecret), nequi.ClientSecret);
            Need("Nequi", nameof(nequi.ApiKey), nequi.ApiKey);
            Need("Nequi", nameof(nequi.MerchantCode), nequi.MerchantCode);
            Need("Nequi", nameof(nequi.Channel), nequi.Channel);
            Need("Nequi", nameof(nequi.HeaderClientId), nequi.HeaderClientId);
            Need("Nequi", nameof(nequi.ServiceRegion), nequi.ServiceRegion);
            Need("Nequi", nameof(nequi.ServiceVersion), nequi.ServiceVersion);
        }

        var wompi = ActiveWompi;
        if (wompi.Any)
        {
            // Wompi's keys say what they are, so a test key in production, or two keys swapped, is found here
            var mode = Environment == PaymentEnvironment.Production ? "prod" : "test";
            foreach (var (name, value, start) in new[]
            {
                (nameof(wompi.PublicKey), wompi.PublicKey, $"pub_{mode}_"), (nameof(wompi.PrivateKey), wompi.PrivateKey, $"prv_{mode}_"),
                (nameof(wompi.EventsSecret), wompi.EventsSecret, $"{mode}_events_"), (nameof(wompi.IntegritySecret), wompi.IntegritySecret, $"{mode}_integrity_")
            })
            {
                Need("Wompi", name, value);
                if (!string.IsNullOrWhiteSpace(value) && !value.Trim().StartsWith(start, StringComparison.Ordinal)) problems.Add($"{Section}:Wompi:{Environment}:{name} must start with {start}");
            }
        }

        var dlocal = ActiveDLocal;
        if (dlocal.Any)
        {
            Need("DLocal", nameof(dlocal.Login), dlocal.Login);
            Need("DLocal", nameof(dlocal.TransKey), dlocal.TransKey);
            Need("DLocal", nameof(dlocal.SecretKey), dlocal.SecretKey);
        }

        return problems;
    }
}

public sealed class MercadoPagoSettings
{
    /// <summary>ISO 4217 currency of the account's country: COP, ARS, BRL, MXN, CLP, PEN or UYU.</summary>
    public string Currency { get; set; } = "COP";
    public MercadoPagoCredentials Qa { get; set; } = new();
    public MercadoPagoCredentials Production { get; set; } = new();
}

public sealed class MercadoPagoCredentials
{
    /// <summary>The app's own account, for charges it keeps. Connected sellers have their own tokens.</summary>
    public string? AccessToken { get; set; }

    /// <summary>With <see cref="ClientSecret"/>, lets sellers connect their accounts.</summary>
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }

    public bool Any => new[] { AccessToken, ClientId, ClientSecret }.Any(v => !string.IsNullOrWhiteSpace(v));

    public MercadoPagoOptions ToOptions(string currency) => new() { OAuthClientId = ClientId, OAuthClientSecret = ClientSecret, Currency = currency };
}

public sealed class WompiSettings
{
    public WompiCredentials Qa { get; set; } = new();
    public WompiCredentials Production { get; set; } = new();
}

public sealed class WompiCredentials
{
    public string? PublicKey { get; set; }
    public string? PrivateKey { get; set; }
    public string? EventsSecret { get; set; }
    public string? IntegritySecret { get; set; }

    public bool Any => new[] { PublicKey, PrivateKey, EventsSecret, IntegritySecret }.Any(v => !string.IsNullOrWhiteSpace(v));

    public WompiOptions ToOptions(PaymentEnvironment environment) => new()
    {
        PublicKey = PublicKey?.Trim() ?? "", PrivateKey = PrivateKey?.Trim() ?? "", EventsSecret = EventsSecret?.Trim() ?? "", IntegritySecret = IntegritySecret?.Trim() ?? "",
        UseSandbox = environment != PaymentEnvironment.Production
    };
}

public sealed class DLocalSettings
{
    public DLocalCredentials Qa { get; set; } = new();
    public DLocalCredentials Production { get; set; } = new();
}

/// <summary>The keys of a dLocal merchant, from its dashboard. Sandbox and production have different ones.</summary>
public sealed class DLocalCredentials
{
    public string? Login { get; set; }
    public string? TransKey { get; set; }
    public string? SecretKey { get; set; }

    public bool Any => new[] { Login, TransKey, SecretKey }.Any(v => !string.IsNullOrWhiteSpace(v));

    public DLocalOptions ToOptions(PaymentEnvironment environment) => new()
    {
        Login = Login?.Trim() ?? "", TransKey = TransKey?.Trim() ?? "", SecretKey = SecretKey?.Trim() ?? "",
        UseSandbox = environment != PaymentEnvironment.Production
    };
}

public sealed class NequiSettings
{
    public NequiCredentials Qa { get; set; } = new();
    public NequiCredentials Production { get; set; } = new();
}

/// <summary>Everything Nequi Conecta hands a merchant. QA and production values are different.</summary>
public sealed class NequiCredentials
{
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? ApiKey { get; set; }
    public string? MerchantCode { get; set; }
    public string? Channel { get; set; }
    public string? HeaderClientId { get; set; }
    public string? ServiceRegion { get; set; }
    public string? ServiceVersion { get; set; }

    /// <summary>Only when Nequi gives an address other than the library's own.</summary>
    public string? OAuthBaseUrl { get; set; }
    public string? PaymentsBaseUrl { get; set; }

    public bool Any => new[] { ClientId, ClientSecret, ApiKey, MerchantCode }.Any(v => !string.IsNullOrWhiteSpace(v));

    public NequiOptions ToOptions(PaymentEnvironment environment)
    {
        static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        var options = new NequiOptions
        {
            OAuthClientId = Blank(ClientId),
            OAuthClientSecret = Blank(ClientSecret),
            ApiKey = Blank(ApiKey),
            MerchantCode = Blank(MerchantCode),
            UseSandbox = environment != PaymentEnvironment.Production,
            OAuthBaseUrlOverride = Blank(OAuthBaseUrl)?.TrimEnd('/'),
            PaymentsBaseUrlOverride = Blank(PaymentsBaseUrl)?.TrimEnd('/')
        };
        options.Channel = Blank(Channel) ?? options.Channel;
        options.HeaderClientId = Blank(HeaderClientId) ?? options.HeaderClientId;
        options.ServiceRegion = Blank(ServiceRegion) ?? options.ServiceRegion;
        options.ServiceVersion = Blank(ServiceVersion) ?? options.ServiceVersion;
        return options;
    }
}
