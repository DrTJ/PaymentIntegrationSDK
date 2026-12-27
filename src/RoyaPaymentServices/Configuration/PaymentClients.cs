using Microsoft.Extensions.Options;
using RoyaPaymentServices.DLocal;
using RoyaPaymentServices.MercadoPago;
using RoyaPaymentServices.Nequi;
using RoyaPaymentServices.Wompi;

namespace RoyaPaymentServices.Configuration;

/// <summary>
/// Builds provider clients. The parameterless methods use the credentials of the environment in <see cref="PaymentOptions"/>;
/// the others take credentials an app keeps elsewhere, such as an encrypted settings table.
/// </summary>
public sealed class PaymentClients
{
    public const string MercadoPagoHttpClient = "MercadoPago";
    public const string NequiHttpClient = "Nequi";
    public const string WompiHttpClient = "Wompi";
    public const string DLocalHttpClient = "DLocal";

    private readonly IHttpClientFactory _http;
    private readonly NequiTokenCache _tokens;
    private readonly IOptionsMonitor<PaymentOptions> _options;

    public PaymentClients(IHttpClientFactory http, NequiTokenCache tokens, IOptionsMonitor<PaymentOptions> options)
    {
        _http = http;
        _tokens = tokens;
        _options = options;
    }

    public PaymentOptions Options => _options.CurrentValue;

    public MercadoPagoClient MercadoPago() => MercadoPago(Options.ActiveMercadoPago.ToOptions(Options.MercadoPago.Currency));

    public MercadoPagoClient MercadoPago(MercadoPagoOptions options) => new(_http.CreateClient(MercadoPagoHttpClient), options);

    public NequiClient Nequi() => Nequi(Options.ActiveNequi.ToOptions(Options.Environment));

    public NequiClient Nequi(NequiOptions options) => new(_http.CreateClient(NequiHttpClient), options, _tokens);

    public WompiClient Wompi() => Wompi(Options.ActiveWompi.ToOptions(Options.Environment));

    public WompiClient Wompi(WompiOptions options) => new(_http.CreateClient(WompiHttpClient), options);

    public DLocalClient DLocal() => DLocal(Options.ActiveDLocal.ToOptions(Options.Environment));

    public DLocalClient DLocal(DLocalOptions options) => new(_http.CreateClient(DLocalHttpClient), options);
}
