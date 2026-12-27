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

    [Fact]
    public async Task A_checkout_can_carry_a_pending_page_an_idempotency_key_metadata_and_its_own_currency()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.Created, """{"id":"p-1","init_point":"https://pay"}"""));
        await Client(http).CreateCheckoutAsync(new MpCheckoutRequest("Dues", 350000, "order-7", "https://ok", "https://no")
        {
            PendingUrl = "https://wait",
            IdempotencyKey = "key-7",
            Metadata = new Dictionary<string, string> { ["unit_id"] = "u-1" },
            Currency = "MXN"
        }, "token");
        var sent = http.Requests.Single();
        var body = JsonDocument.Parse(sent.Body).RootElement;
        Assert.Equal("https://wait", body.GetProperty("back_urls").GetProperty("pending").GetString());
        Assert.Equal("https://no", body.GetProperty("back_urls").GetProperty("failure").GetString());
        Assert.Equal("u-1", body.GetProperty("metadata").GetProperty("unit_id").GetString());
        var item = body.GetProperty("items")[0];
        Assert.Equal(("MXN", "order-7"), (item.GetProperty("currency_id").GetString(), item.GetProperty("id").GetString()));
        Assert.Equal("key-7", sent.Headers["X-Idempotency-Key"]);

        // Without them, the pending page is the failure page and the account's currency is used
        await Client(http).CreateCheckoutAsync(new MpCheckoutRequest("x", 1, "r", "https://ok", "https://no"), "token");
        var plain = JsonDocument.Parse(http.Requests.Last().Body).RootElement;
        Assert.Equal("https://no", plain.GetProperty("back_urls").GetProperty("pending").GetString());
        Assert.Equal("COP", plain.GetProperty("items")[0].GetProperty("currency_id").GetString());
    }

    [Fact]
    public async Task A_checkout_can_end_and_say_where_notifications_go()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.Created, """{"id":"p-1","init_point":"https://pay"}"""));
        var end = new DateTimeOffset(2030, 1, 2, 10, 30, 0, TimeSpan.FromHours(-5));
        await Client(http).CreateCheckoutAsync(new MpCheckoutRequest("Order 1", 25000, "ref", "https://ok", "https://no")
            { ExpiresAt = end, NotificationUrl = "https://api/webhook", ExcludedPaymentTypes = new[] { "ticket", "atm" } }, "token");
        var body = JsonDocument.Parse(http.Requests.Single().Body).RootElement;
        Assert.True(body.GetProperty("expires").GetBoolean());
        Assert.Equal(end, DateTimeOffset.Parse(body.GetProperty("expiration_date_to").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Matches(@"(Z|[+-]\d\d:\d\d)$", body.GetProperty("expiration_date_to").GetString());
        Assert.Equal("https://api/webhook", body.GetProperty("notification_url").GetString());
        Assert.Equal(new[] { "ticket", "atm" }, body.GetProperty("payment_methods").GetProperty("excluded_payment_types").EnumerateArray().Select(x => x.GetProperty("id").GetString()));

        // Without any of it, nothing changes for the apps that already use the library
        await Client(http).CreateCheckoutAsync(new MpCheckoutRequest("x", 1, "r", "https://ok", "https://no"), "token");
        var plain = http.Requests.Last().Body;
        Assert.DoesNotContain("expiration_date_to", plain);
        Assert.DoesNotContain("notification_url", plain);
        Assert.DoesNotContain("payment_methods", plain);
        Assert.Contains("\"auto_return\":\"approved\"", plain);
        await Client(http).CreateCheckoutAsync(new MpCheckoutRequest("x", 1, "r", "", ""), "token");
        Assert.DoesNotContain("auto_return", http.Requests.Last().Body);
    }

    [Fact]
    public async Task A_checkout_can_be_closed()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.OK, """{"id":"p-1"}"""));
        await Client(http).CloseCheckoutAsync("p-1", "token");
        var sent = http.Requests.Single();
        Assert.Equal((System.Net.Http.HttpMethod.Put, "https://api.mercadopago.com/checkout/preferences/p-1", "Bearer token"), (sent.Method, sent.Url, sent.Authorization));
        var body = JsonDocument.Parse(sent.Body).RootElement;
        Assert.True(body.GetProperty("expires").GetBoolean());
        Assert.True(DateTimeOffset.Parse(body.GetProperty("expiration_date_to").GetString()!, System.Globalization.CultureInfo.InvariantCulture) < DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Payments_are_found_by_reference()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.OK, """{"results":[{"id":2,"status":"approved","transaction_amount":100,"transaction_amount_refunded":40,"currency_id":"COP","external_reference":"a b","payment_method_id":"visa"},{"id":1,"status":"rejected"}]}"""));
        var (payments, _) = await Client(http).FindPaymentsAsync("a b", "token");
        Assert.Equal(new[] { "2", "1" }, payments!.Select(p => p.PaymentId));
        Assert.Equal((true, 40m, "visa"), (payments![0].Approved, payments[0].RefundedAmount, payments[0].Method));
        Assert.EndsWith("external_reference=a%20b", new Uri(http.Requests.Single().Url).AbsoluteUri);
        Assert.Null((await Client(new FakeHttp(_ => (HttpStatusCode.Unauthorized, "{}"))).FindPaymentsAsync("a", "token")).Payments);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created, true, false)]
    [InlineData(HttpStatusCode.BadRequest, false, true)]
    [InlineData(HttpStatusCode.BadGateway, false, false)]
    public async Task A_refund_keeps_its_key_and_says_whether_it_is_certain(HttpStatusCode status, bool success, bool refused)
    {
        var http = new FakeHttp(_ => (status, """{"id":77}"""));
        var result = await Client(http).RefundAsync("9", 10.5m, "token", "refund-1");
        Assert.Equal((success, refused), (result.Success, result.Refused));
        Assert.Equal(("refund-1", """{"amount":10.5}"""), (http.Requests.Single().Headers["X-Idempotency-Key"], http.Requests.Single().Body));
    }

    [Theory, InlineData("35000.00", "35000"), InlineData("35000.0", "35000"), InlineData("29.90", "29.9"), InlineData("10.05", "10.05"), InlineData("100", "100")]
    public async Task Whole_amounts_have_no_decimals(string amount, string sent)
    {
        var http = new FakeHttp(_ => (HttpStatusCode.Created, """{"id":"p-1","init_point":"https://pay"}"""));
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);
        await Client(http).CreateCheckoutAsync(new MpCheckoutRequest("a \"unit_price\":5.0,", value, "r", "https://ok", "https://no") { MarketplaceFee = value }, "token");
        await Client(http).RefundAsync("9", value, "token", "k");
        var bodies = http.Requests.Select(x => x.Body).ToList();
        var item = System.Text.Json.JsonDocument.Parse(bodies[0]!).RootElement.GetProperty("items")[0];
        Assert.Equal((sent, "a \"unit_price\":5.0,"), (item.GetProperty("unit_price").GetRawText(), item.GetProperty("title").GetString()));
        Assert.Equal(sent, System.Text.Json.JsonDocument.Parse(bodies[0]!).RootElement.GetProperty("marketplace_fee").GetRawText());
        Assert.Equal($$"""{"amount":{{sent}}}""", bodies[1]);
    }

    [Fact]
    public async Task A_refund_without_an_answer_is_neither_done_nor_refused()
    {
        var result = await Client(new FakeHttp(_ => throw new HttpRequestException("lost"))).RefundAsync("9", 1, "token", "k");
        Assert.False(result.Success || result.Refused);
    }

    [Fact]
    public void Only_notifications_signed_with_the_secret_are_valid()
    {
        // Made apart from this library: printf 'id:55;request-id:r-1;ts:1742505638683;' | openssl dgst -sha256 -hmac secret
        const string good = "ts=1742505638683,v1=59f7e02199c682e2f9e4b3d97e8af7fa24d48bdc3171523786bfd94d078d4d17", noRequest = "ts=1742505638683, v1=798f68c536f160c1a8b3f60ba1a471841487d23865b95bc5d7c930726ea9afb6";
        Assert.True(MpSignature.IsValid(good, "r-1", "55", "secret"));
        Assert.True(MpSignature.IsValid(noRequest, null, "55", "secret"));
        Assert.False(MpSignature.IsValid(good, "r-1", "56", "secret"));
        Assert.False(MpSignature.IsValid(good, "r-1", "55", "other"));
        Assert.False(MpSignature.IsValid(good, "r-1", "55", ""));
        Assert.False(MpSignature.IsValid("ts=1,v1=zz", "r-1", "55", "secret"));
        Assert.False(MpSignature.IsValid(null, "r-1", "55", "secret"));
    }

    [Fact]
    public void An_id_with_letters_is_signed_in_lower_case()
    {
        // Made apart from this library: printf 'id:abc12;ts:1742505638683;' | openssl dgst -sha256 -hmac secret
        Assert.True(MpSignature.IsValid("ts=1742505638683,v1=a6db0deb0ba1b1396aef347f01e41e805396b10800743a3e46c4fbe3125b0673", null, "ABC12", "secret"));
    }
}
