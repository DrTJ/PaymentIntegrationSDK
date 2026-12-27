using System.Net;
using System.Text.Json;
using MercadoPago.Config;
using MercadoPago.Http;
using RoyaPaymentServices.MercadoPago;

namespace RoyaPaymentServices.Tests;

public class MercadoPagoTests
{
    private static MercadoPagoClient Client(FakeHttp http) =>
        new(http.Client(), new MercadoPagoOptions { OAuthClientId = "id", OAuthClientSecret = "secret", Currency = "COP" });

    [Fact]
    public async Task Sellers_charging_at_the_same_moment_each_use_their_own_token()
    {
        // The answer names the token that created the preference.
        var http = new FakeHttp(r => (HttpStatusCode.Created, JsonSerializer.Serialize(new { id = r.Authorization, init_point = "https://pay/" + JsonDocument.Parse(r.Body).RootElement.GetProperty("external_reference") })));
        MercadoPagoConfig.HttpClient = new DefaultHttpClient(http.Client());
        MercadoPagoConfig.AccessToken = "someone-else";
        var client = Client(http);

        var results = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(async () =>
            (i, Result: await client.CreateCheckoutAsync(new MpCheckoutRequest("Haircut", 25000, "ref-" + i, "https://ok", "https://no"), "seller-" + i)))));

        Assert.All(results, r =>
        {
            Assert.Equal("Bearer seller-" + r.i, r.Result.PreferenceId);
            Assert.Equal("https://pay/ref-" + r.i, r.Result.RedirectUrl);
        });
    }

    [Fact]
    public async Task A_checkout_without_a_token_is_never_sent()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.OK, "{}"));
        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            Client(http).CreateCheckoutAsync(new MpCheckoutRequest("x", 1, "r", "https://ok", "https://no"), " "));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("""{"id":123456789012,"status":"approved","transaction_amount":25000.50,"currency_id":"COP","external_reference":"appt-1"}""", true)]
    [InlineData("""{"id":"123456789012","status":"pending","transaction_amount":25000.50,"currency_id":"COP","external_reference":"appt-1"}""", false)]
    public async Task A_payment_is_read_with_its_amount(string json, bool approved)
    {
        var http = new FakeHttp(_ => (HttpStatusCode.OK, json));
        var (payment, _) = await Client(http).GetPaymentAsync("123456789012", "token");
        Assert.NotNull(payment);
        Assert.Equal((approved, 25000.50m, "COP", "appt-1", "123456789012"),
            (payment!.Approved, payment.Amount, payment.Currency, payment.ExternalReference, payment.PaymentId));
        Assert.Equal("Bearer token", http.Requests.Single().Authorization);
    }

    [Fact]
    public async Task A_payment_that_cannot_be_read_is_not_a_payment()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.NotFound, "{}"));
        Assert.Equal((null, HttpStatusCode.NotFound), await Client(http).GetPaymentAsync("1", "token"));
        Assert.Null(await Client(http).TryGetPaymentAsync("1", "token"));
    }

    [Fact]
    public async Task A_refund_reports_its_id_or_the_error()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.Created, """{"id":77}"""));
        Assert.Equal(("77", null), await Client(http).CreateRefundAsync("9", 1000, "token"));
        Assert.False(string.IsNullOrEmpty(http.Requests.Single().Headers["X-Idempotency-Key"]));

        var refused = await Client(new FakeHttp(_ => (HttpStatusCode.BadRequest, "no"))).CreateRefundAsync("9", 1000, "token");
        Assert.Null(refused.RefundId);
        Assert.StartsWith("mp_refund_failed", refused.Error);
    }

    [Fact]
    public async Task The_connection_test_tells_which_credential_fails()
    {
        var http = new FakeHttp(r => r.Url.EndsWith("/users/me")
            ? (HttpStatusCode.OK, """{"id":5,"nickname":"SHOP","site_id":"MLA"}""")
            : (HttpStatusCode.Unauthorized, "{}"));
        var result = await Client(http).TestConnectionAsync("token");
        Assert.Equal((MpCheck.Works, MpCheck.Refused, 401), (result.Token, result.Client, result.ClientStatus));
        Assert.True(result.CurrencyMismatch);
        Assert.Equal(MpCheck.NotSet, (await Client(http).TestConnectionAsync(null)).Token);
    }

    [Theory]
    [InlineData(null, null, """{"type":"payment","data":{"id":"55"},"user_id":9}""", "55", "9")]
    [InlineData("44", "payment", null, "44", null)]
    [InlineData("44", "payment", "{broken", "44", null)]
    [InlineData("44", "subscription", null, null, null)]
    [InlineData(null, null, """{"type":"plan","data":{"id":"55"}}""", null, null)]
    public void Notifications_are_read(string? id, string? topic, string? body, string? payment, string? user) =>
        Assert.Equal(new MpNotification(payment, user), MpNotification.Read(id, topic, body));
}
