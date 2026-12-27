using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RoyaPaymentServices.Nequi;

namespace RoyaPaymentServices.Configuration;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="PaymentClients"/> and binds <see cref="PaymentOptions"/> to the <c>Payments</c> section.</summary>
    public static IServiceCollection AddRoyaPaymentServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PaymentOptions>(configuration.GetSection(PaymentOptions.Section));
        services.AddHttpClient(PaymentClients.MercadoPagoHttpClient);
        services.AddHttpClient(PaymentClients.NequiHttpClient);
        services.AddHttpClient(PaymentClients.WompiHttpClient);
        services.AddHttpClient(PaymentClients.DLocalHttpClient);
        services.AddSingleton<NequiTokenCache>();
        services.AddSingleton<PaymentClients>();
        return services;
    }
}
