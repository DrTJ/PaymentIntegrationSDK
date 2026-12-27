using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RoyaPaymentServices.Configuration;

namespace RoyaPaymentServices.Tests;

public class ConfigurationTests
{
    private static PaymentClients Build(params (string Key, string Value)[] values)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => "Payments:" + v.Key, v => (string?)v.Value)).Build();
        return new ServiceCollection().AddRoyaPaymentServices(config).BuildServiceProvider().GetRequiredService<PaymentClients>();
    }

    [Fact]
    public void Qa_is_the_default_and_both_sets_stay_apart()
    {
        var qa = Build(("MercadoPago:Qa:AccessToken", "qa"), ("MercadoPago:Production:AccessToken", "live"), ("Nequi:Qa:ClientId", "n-qa"), ("Nequi:Production:ClientId", "n-live"));
        Assert.Equal(PaymentEnvironment.Qa, qa.Options.Environment);
        Assert.Equal(("qa", "n-qa"), (qa.Options.ActiveMercadoPago.AccessToken, qa.Options.ActiveNequi.ClientId));
        Assert.True(qa.Options.ActiveNequi.ToOptions(qa.Options.Environment).UseSandbox);

        var live = Build(("Environment", "Production"), ("MercadoPago:Qa:AccessToken", "qa"), ("MercadoPago:Production:AccessToken", "live"));
        Assert.Equal("live", live.Options.ActiveMercadoPago.AccessToken);
        Assert.False(live.Options.ActiveNequi.ToOptions(live.Options.Environment).UseSandbox);
    }

    [Fact]
    public void Problems_name_the_setting_and_never_its_value()
    {
        Assert.Empty(Build().Options.Problems());
        var problems = Build(("Environment", "Production"), ("MercadoPago:Production:AccessToken", "TEST-123"), ("MercadoPago:Production:ClientId", "app"), ("Nequi:Production:ApiKey", "nequi-key")).Options.Problems();
        Assert.Contains("Payments:MercadoPago:Production:AccessToken is a test token.", problems);
        Assert.Contains("Payments:MercadoPago:Production:ClientSecret is missing.", problems);
        Assert.Contains("Payments:Nequi:Production:MerchantCode is missing.", problems);
        Assert.DoesNotContain(problems, p => p.Contains("TEST-123") || p.Contains("nequi-key"));
    }

    [Fact]
    public void A_wompi_key_of_the_other_environment_is_a_problem()
    {
        var problems = Build(("Environment", "Production"), ("Wompi:Production:PublicKey", "pub_prod_1"), ("Wompi:Production:PrivateKey", "prv_test_2"), ("Wompi:Production:EventsSecret", "prod_events_3")).Options.Problems();
        Assert.Equal(new[] { "Payments:Wompi:Production:PrivateKey must start with prv_prod_", "Payments:Wompi:Production:IntegritySecret is missing." }, problems);
    }

    [Fact]
    public void The_example_file_matches_the_options()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "../../../../../appsettings.example.json");
        var config = new ConfigurationBuilder().AddJsonFile(Path.GetFullPath(path)).Build();
        var options = config.GetSection(PaymentOptions.Section).Get<PaymentOptions>(o => o.ErrorOnUnknownConfiguration = true)!;
        Assert.Equal(PaymentEnvironment.Qa, options.Environment);
        // The example must stay empty of credentials.
        Assert.False(options.MercadoPago.Qa.Any || options.MercadoPago.Production.Any || options.Nequi.Qa.Any || options.Nequi.Production.Any || options.Wompi.Qa.Any || options.Wompi.Production.Any);
    }

    [Fact]
    public void DLocal_needs_all_three_keys_once_one_is_set()
    {
        var options = new PaymentOptions();
        Assert.Empty(options.Problems());
        options.DLocal.Qa.Login = "merchant-1";
        Assert.Equal(new[] { "Payments:DLocal:Qa:TransKey is missing.", "Payments:DLocal:Qa:SecretKey is missing." }, options.Problems());
        options.DLocal.Qa.TransKey = "t";
        options.DLocal.Qa.SecretKey = "s";
        Assert.Empty(options.Problems());
        Assert.True(options.ActiveDLocal.ToOptions(options.Environment).UseSandbox);
        options.Environment = PaymentEnvironment.Production;
        Assert.False(options.DLocal.Production.ToOptions(options.Environment).UseSandbox);
    }
}
