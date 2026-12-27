using System.Net;
using System.Text.Json;
using RoyaPaymentServices.DLocal;

namespace RoyaPaymentServices.Tests;

public class DLocalTests
{
    private static readonly DateTimeOffset At = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static DLocalClient Client(FakeHttp http, bool sandbox = true) =>
        new(http.Client(), new DLocalOptions { Login = "merchant-1", TransKey = "trans-2", SecretKey = "shhh", UseSandbox = sandbox }, () => At);

    [Fact]
    public async Task A_payment_is_signed_and_gives_the_hosted_page()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.OK, """{"id":"D-4-1","status":"PENDING","amount":350000,"currency":"COP","order_id":"order-7","redirect_url":"https://pay.dlocal/abc"}"""));
        var result = await Client(http).CreatePaymentAsync(new DLocalPaymentRequest(350000, "COP", "CO", "order-7", "Ana", "ana@example.com")
            { NotificationUrl = "https://api/hook", CallbackUrl = "https://app/back", IdempotencyKey = "key-7", PayerDocument = "123" });

        Assert.True(result.Success);
        Assert.Equal(("D-4-1", "https://pay.dlocal/abc", "order-7"), (result.Payment!.Id, result.Payment.RedirectUrl, result.Payment.OrderId));
        var sent = http.Requests.Single();
        Assert.Equal("https://sandbox.dlocal.com/payments", sent.Url);
        Assert.Equal(("2026-01-02T03:04:05.000Z", "merchant-1", "trans-2", "2.1", "key-7"),
            (sent.Headers["X-Date"], sent.Headers["X-Login"], sent.Headers["X-Trans-Key"], sent.Headers["X-Version"], sent.Headers["X-Idempotency-Key"]));
        Assert.Equal(DLocalSignature.Header("merchant-1", "2026-01-02T03:04:05.000Z", sent.Body, "shhh"), sent.Headers["Authorization"]);
        var body = JsonDocument.Parse(sent.Body).RootElement;
        Assert.Equal(("REDIRECT", "CO", "order-7", "123"), (body.GetProperty("payment_method_flow").GetString(), body.GetProperty("country").GetString(),
            body.GetProperty("order_id").GetString(), body.GetProperty("payer").GetProperty("document").GetString()));
        Assert.Equal(350000m, body.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task A_refused_payment_is_not_a_success()
    {
        var refused = await Client(new FakeHttp(_ => (HttpStatusCode.BadRequest, "{}"))).CreatePaymentAsync(new DLocalPaymentRequest(1, "COP", "CO", "o", "a", "a@b.c"));
        Assert.True(refused.Refused);
        var lost = await Client(new FakeHttp(_ => throw new HttpRequestException("lost"))).CreatePaymentAsync(new DLocalPaymentRequest(1, "COP", "CO", "o", "a", "a@b.c"));
        Assert.False(lost.Success || lost.Refused);
        var rejected = await Client(new FakeHttp(_ => (HttpStatusCode.OK, """{"id":"x","status":"REJECTED"}"""))).CreatePaymentAsync(new DLocalPaymentRequest(1, "COP", "CO", "o", "a", "a@b.c"));
        Assert.False(rejected.Success);
    }

    [Fact]
    public async Task A_payment_is_looked_up_in_production()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.OK, """{"id":"D-4-1","status":"PAID","amount":350000.00,"currency":"COP","order_id":"order-7"}"""));
        var (payment, _) = await Client(http, sandbox: false).GetPaymentAsync("D-4-1");
        Assert.True(payment!.Paid);
        Assert.Equal((350000m, "order-7"), (payment.Amount, payment.OrderId));
        Assert.Equal("https://api.dlocal.com/payments/D-4-1", http.Requests.Single().Url);
        Assert.Equal((null, HttpStatusCode.NotFound), await Client(new FakeHttp(_ => (HttpStatusCode.NotFound, "{}"))).GetPaymentAsync("x"));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "SUCCESS", true, false)]
    [InlineData(HttpStatusCode.OK, "PENDING", true, false)]
    [InlineData(HttpStatusCode.OK, "REJECTED", false, true)]
    [InlineData(HttpStatusCode.BadRequest, null, false, true)]
    public async Task A_refund_says_what_happened(HttpStatusCode code, string? status, bool success, bool refused)
    {
        var json = status is null ? "{}" : "{\"id\":\"R-1\",\"status\":\"" + status + "\"}";
        var http = new FakeHttp(_ => (code, json));
        var result = await Client(http).RefundAsync("D-4-1", 1000, "COP", "refund-key");
        Assert.Equal((success, refused), (result.Success, result.Refused));
        Assert.Equal("refund-key", http.Requests.Single().Headers["X-Idempotency-Key"]);
        Assert.Equal("https://sandbox.dlocal.com/refunds", http.Requests.Single().Url);
    }

    [Fact]
    public void Only_notifications_signed_with_the_secret_are_valid()
    {
        // Made apart from this library: printf 'merchant-12026-01-02T03:04:05.000Z{"id":"D-4-1"}' | openssl dgst -sha256 -hmac shhh
        const string body = """{"id":"D-4-1"}""", date = "2026-01-02T03:04:05.000Z", good = "V2-HMAC-SHA256, Signature: 11d0dc65d43aaf4a6f3e246527517af541c5692ff76b1cd7a1460184a7233102";
        Assert.True(DLocalSignature.IsValid(good, "merchant-1", date, body, "shhh"));
        Assert.True(Client(new FakeHttp(_ => throw new InvalidOperationException())).IsValidNotification(good, date, body));
        Assert.False(DLocalSignature.IsValid(good, "merchant-1", date, body + " ", "shhh"));
        Assert.False(DLocalSignature.IsValid(good, "merchant-1", date, body, "other"));
        Assert.False(DLocalSignature.IsValid("Signature: 11d0dc65d43aaf4a6f3e246527517af541c5692ff76b1cd7a1460184a7233102", "merchant-1", date, body, "shhh"));
        Assert.False(DLocalSignature.IsValid(null, "merchant-1", date, body, "shhh"));
    }
}
